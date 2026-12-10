// 透明な時の見え方を確かめるための、四角いプレハブと専用タグを作る。
// 見え方はタグで切り替えるため、プレハブは1つだけにして、タグをいじって確かめてもらう。
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Aura.Echolocation.Editor
{
    /// <summary>透明な時の見え方の確認用に、四角いプレハブと専用タグを作る。</summary>
    public static class EchoHiddenHintTestSetup
    {
        private const string PrefabPath = "Assets/_Sandbox/Omata_N/Prefabs/PF_HiddenHintTestCube.prefab";
        private const string TagPath = "Assets/_Sandbox/Omata_N/Settings/EchoTags/SO_ET_HiddenHintTest.asset";
        // 透明から実体化までの設定は、調整済みのタグと同じところから始める。
        private const string TemplateTagPath = "Assets/_Sandbox/Omata_N/Settings/EchoTags/SO_ET_ClearFloor.asset";
        private const string DialogTitle = "透明な時の見え方の確認用キューブを作る";

        [MenuItem("Tools/エコーロケーション/確認用/透明な時の見え方の確認用キューブを作る")]
        static void Run()
        {
            if (Exists())
            {
                EditorUtility.DisplayDialog(DialogTitle, $"すでにあります。作り直すときは、先に消してください。\n\n{PrefabPath}\n{TagPath}", "OK");
                return;
            }
            var template = AssetDatabase.LoadAssetAtPath<EchoTagDefinition>(TemplateTagPath);
            if (!template)
            {
                EditorUtility.DisplayDialog(DialogTitle, $"もとにする専用タグ「{TemplateTagPath}」が見つかりません。", "OK");
                return;
            }

            var tag = Create(template);
            Selection.activeObject = tag;
            EditorGUIUtility.PingObject(tag);
            EditorUtility.DisplayDialog(DialogTitle, $"作りました。プレハブをシーンに置いて、タグの「透明な時の見え方」を変えて確かめてください。\n\n{PrefabPath}\n{TagPath}", "OK");
        }

        /// <summary>ダイアログを出さずに作る。コマンドラインから -executeMethod でも使う。</summary>
        public static EchoTagDefinition Create() => Create(AssetDatabase.LoadAssetAtPath<EchoTagDefinition>(TemplateTagPath));

        // 調整したタグやプレハブを上書きして消さないよう、どの入り口から呼んでも、すでにあれば作らない。
        static bool Exists() => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) || AssetDatabase.LoadAssetAtPath<EchoTagDefinition>(TagPath);

        static EchoTagDefinition Create(EchoTagDefinition template)
        {
            if (Exists()) throw new System.InvalidOperationException($"すでにあります。作り直すときは、先に消してください。{PrefabPath} / {TagPath}");
            if (!template) throw new System.InvalidOperationException($"もとにする専用タグ「{TemplateTagPath}」が見つかりません。");
            var tag = CreateTag(template);
            CreatePrefab(tag);
            AssetDatabase.SaveAssets();
            return tag;
        }

        static EchoTagDefinition CreateTag(EchoTagDefinition template)
        {
            var tag = ScriptableObject.CreateInstance<EchoTagDefinition>();
            EchoTagAssetUtility.CopySettings(template, tag);
            var settings = tag.Settings;
            // 透明な時の見え方を見るためのタグなので、必ず透明から始める。
            settings.IsNormalRenderingHidden = true;
            // 作ってすぐ違いが分かるよう、完全な透明以外を選んでおく。
            settings.HiddenHint.Mode = EchoHiddenHintMode.HeatHaze;
            var serialized = new SerializedObject(tag);
            serialized.FindProperty("_displayName").stringValue = string.Empty;
            serialized.FindProperty("_description").stringValue = "透明な時の見え方の確認用（PF_HiddenHintTestCube 専用）";
            serialized.FindProperty("_hasAssetSettings").boolValue = true;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EnsureFolder(Path.GetDirectoryName(TagPath)?.Replace('\\', '/'));
            AssetDatabase.CreateAsset(tag, TagPath);
            return tag;
        }

        static void CreatePrefab(EchoTagDefinition tag)
        {
            // 見た目とColliderが最初からそろっているので、Unity標準のキューブを使う。
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                cube.name = Path.GetFileNameWithoutExtension(PrefabPath);
                cube.AddComponent<EchoTarget>().Definition = tag;
                EnsureFolder(Path.GetDirectoryName(PrefabPath)?.Replace('\\', '/'));
                PrefabUtility.SaveAsPrefabAsset(cube, PrefabPath);
            }
            finally { Object.DestroyImmediate(cube); }
        }

        static void EnsureFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}
