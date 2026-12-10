// ステージのプレハブ全部に、プレハブごとの専用タグとEchoTargetをまとめて付ける。
// 要らない物まで動かないよう、EchoTargetはオフ（エコーの対象にしない）で付け、使う物だけ後からオンにしてもらう。
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Aura.Echolocation.Editor
{
    /// <summary>ステージのプレハブへ、専用タグとオフのEchoTargetを一括で付ける。</summary>
    public static class EchoStagePrefabSetup
    {
        private const string PrefabFolder = "Assets/_Project/Prefabs/Stage";
        private const string TagFolder = "Assets/_Project/ScriptableObjects/EchoTags/Stage";
        // 調整済みの専用タグ。プレハブごとのタグは、まずこれと同じ設定から始める。
        private const string TemplateTagPath = "Assets/_Sandbox/Omata_N/Settings/EchoTags/SO_ET_ClearFloor.asset";
        private const string PrefabPrefix = "PF_";
        private const string DialogTitle = "ステージのプレハブに EchoTarget を付ける";

        [MenuItem("Tools/エコーロケーション/05 ステージのプレハブに EchoTarget を付ける", false, 105)]
        static void Run()
        {
            var template = AssetDatabase.LoadAssetAtPath<EchoTagDefinition>(TemplateTagPath);
            if (!template)
            {
                EditorUtility.DisplayDialog(DialogTitle, $"もとにする専用タグ「{TemplateTagPath}」が見つかりません。", "OK");
                return;
            }
            var paths = FindPrefabsBaseFirst();
            string message = $"「{PrefabFolder}」の下のプレハブ {paths.Count} 個に、プレハブごとの専用タグ（「{template.name}」のコピー）と、オフにした EchoTarget を付けます。\n\n" +
                             $"専用タグは「{TagFolder}」に作ります。すでに付いている EchoTarget は変えません。";
            if (!EditorUtility.DisplayDialog(DialogTitle, message, "付ける", "やめる")) return;

            var report = new StringBuilder();
            int addedCount = 0;
            try
            {
                EnsureFolder(TagFolder);
                for (int i = 0; i < paths.Count; i++)
                {
                    EditorUtility.DisplayProgressBar(DialogTitle, paths[i], (float)i / paths.Count);
                    if (SetUp(paths[i], template, report)) addedCount++;
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            AssetDatabase.SaveAssets();
            Debug.Log($"[{DialogTitle}] {addedCount} 個のプレハブに付けました。\n{report}");
            EditorUtility.DisplayDialog(DialogTitle, $"{addedCount} 個のプレハブに付けました。くわしくは Console を見てください。", "OK");
        }

        // 派生（バリアント）のプレハブは元のプレハブの変更を受け継ぐため、元から先に付ける。
        static List<string> FindPrefabsBaseFirst()
        {
            var paths = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabFolder })) paths.Add(AssetDatabase.GUIDToAssetPath(guid));
            var depths = new Dictionary<string, int>();
            foreach (var path in paths) depths[path] = GetVariantDepth(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            paths.Sort((left, right) => depths[left] != depths[right] ? depths[left].CompareTo(depths[right]) : string.CompareOrdinal(left, right));
            return paths;
        }

        static int GetVariantDepth(GameObject root)
        {
            int depth = 0;
            for (var current = root; current && PrefabUtility.GetPrefabAssetType(current) == PrefabAssetType.Variant; depth++)
                current = PrefabUtility.GetCorrespondingObjectFromSource(current);
            return depth;
        }

        // 付けたらtrue。すでに手で設定したEchoTargetがあるプレハブは触らない。
        // 注意：手で EchoTarget を付けた派生プレハブの元に付けると、派生側で受け継いだものを外す設定が要る
        // （PF_HiddenBeamTurret_Electromagnetic は m_RemovedComponents で外してある）。
        static bool SetUp(string path, EchoTagDefinition template, StringBuilder report)
        {
            string prefabName = Path.GetFileNameWithoutExtension(path);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var echoTarget = root.GetComponent<EchoTarget>();
                // 元のプレハブで、このメニューが付けたものを受け継いでいる場合だけ、このプレハブ用のタグに替える。
                bool isInheritedFromSetup = echoTarget && echoTarget.OwnDefinition && IsGeneratedTag(echoTarget.OwnDefinition) && echoTarget.OwnDefinition.name != GetTagName(prefabName);
                if (echoTarget && !isInheritedFromSetup)
                {
                    report.AppendLine($"・{prefabName}：EchoTarget がすでにあるので変えません。");
                    return false;
                }

                var tag = GetOrCreateTag(prefabName, template);
                if (!echoTarget) echoTarget = root.AddComponent<EchoTarget>();
                var serialized = new SerializedObject(echoTarget);
                serialized.FindProperty("_definition").objectReferenceValue = tag;
                serialized.FindProperty("m_Enabled").boolValue = false;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                report.AppendLine($"・{prefabName}：{tag.name} を付けました（オフ）。");
                return true;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static bool IsGeneratedTag(EchoTagDefinition tag) =>
            AssetDatabase.GetAssetPath(tag).StartsWith(TagFolder + "/", System.StringComparison.Ordinal);

        static string GetTagName(string prefabName) =>
            EchoTagAssetUtility.AssetPrefix + (prefabName.StartsWith(PrefabPrefix, System.StringComparison.Ordinal) ? prefabName.Substring(PrefabPrefix.Length) : prefabName);

        // 2回目以降に実行したときは、前に作ったタグ（調整済みかもしれない）をそのまま使う。
        static EchoTagDefinition GetOrCreateTag(string prefabName, EchoTagDefinition template)
        {
            string path = $"{TagFolder}/{GetTagName(prefabName)}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<EchoTagDefinition>(path);
            if (existing) return existing;
            var tag = ScriptableObject.CreateInstance<EchoTagDefinition>();
            EchoTagAssetUtility.CopySettings(template, tag);
            var serialized = new SerializedObject(tag);
            // 写した表示名が残ると、一覧でほかのタグと見分けられなくなるため、アセット名を使わせる。
            serialized.FindProperty("_displayName").stringValue = string.Empty;
            serialized.FindProperty("_description").stringValue = $"{prefabName} 用の専用タグ（{template.name} をもとに作成）";
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(tag, path);
            return tag;
        }

        static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}
