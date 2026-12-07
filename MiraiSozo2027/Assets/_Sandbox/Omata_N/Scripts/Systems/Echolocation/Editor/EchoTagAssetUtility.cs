// 専用タグアセットの作成と、タグを使っている場所の検索をまとめる。EchoTargetのInspectorから使う。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Aura.Echolocation.Editor
{
    /// <summary>専用タグアセットを作る・探すための補助。</summary>
    public static class EchoTagAssetUtility
    {
        /// <summary>新しい専用タグの保存先の初期値。既存のタグと同じ場所にまとめる。</summary>
        public const string DefaultFolder = "Assets/_Sandbox/Omata_N/Settings/EchoTags";
        /// <summary>専用タグアセットの名前の頭。既存のタグに合わせる。</summary>
        public const string AssetPrefix = "SO_ET_";
        // 確認ダイアログが長くなりすぎないよう、場所の名前はこの数までにする。
        private const int MaximumListedNames = 5;
        // 設定の中にある所属タグへの参照（JsonUtilityでは {"instanceID":…} の形になる）。
        private static readonly Regex _ownerReferencePattern = new Regex("\"_definition\":\\{[^}]*\\}");

        /// <summary>プロジェクト内の専用タグを名前順で返す。</summary>
        public static List<EchoTagDefinition> FindAllTags()
        {
            var tags = new List<EchoTagDefinition>();
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(EchoTagDefinition)))
            {
                var tag = AssetDatabase.LoadAssetAtPath<EchoTagDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (tag) tags.Add(tag);
            }
            tags.Sort((left, right) => string.Compare(left.DisplayName, right.DisplayName, StringComparison.CurrentCultureIgnoreCase));
            return tags;
        }

        /// <summary>保存先を選んでもらい、新しい専用タグを作る。sourceがあればその設定を写す。キャンセルならnull。</summary>
        public static EchoTagDefinition CreateTagWithDialog(string suggestedName, EchoTagDefinition source)
        {
            string folder = source ? Path.GetDirectoryName(AssetDatabase.GetAssetPath(source))?.Replace('\\', '/') : DefaultFolder;
            if (string.IsNullOrEmpty(folder) || !AssetDatabase.IsValidFolder(folder)) folder = AssetDatabase.IsValidFolder(DefaultFolder) ? DefaultFolder : "Assets";
            string fileName = string.IsNullOrWhiteSpace(suggestedName) ? AssetPrefix + "New" : suggestedName.Trim();
            if (!fileName.StartsWith(AssetPrefix, StringComparison.Ordinal)) fileName = AssetPrefix + fileName;
            string path = EditorUtility.SaveFilePanelInProject("新しい専用タグを作る", fileName, "asset", "新しい専用タグの保存先を選んでください。", folder);
            if (string.IsNullOrEmpty(path)) return null;
            if (AssetDatabase.LoadMainAssetAtPath(path))
            {
                EditorUtility.DisplayDialog("新しい専用タグを作る", $"「{path}」はすでにあります。別の名前で作ってください。", "OK");
                return null;
            }

            var tag = ScriptableObject.CreateInstance<EchoTagDefinition>();
            if (source) CopySettings(source, tag);
            else tag.Configure(new EchoTagColorRule(), true);
            // 写した表示名が残ると、一覧で元のタグと見分けられなくなるため、アセット名を使わせる。
            var serialized = new SerializedObject(tag);
            serialized.FindProperty("_displayName").stringValue = string.Empty;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(tag, path);
            AssetDatabase.SaveAssetIfDirty(tag);
            return tag;
        }

        /// <summary>表示・遮断・実体化などの設定をすべて写す。名前とアセットとしての情報は写さない。</summary>
        public static void CopySettings(EchoTagDefinition source, EchoTagDefinition destination)
        {
            // JsonUtilityはスクリプトで定義した項目だけを扱うため、名前やHideFlagsを写さずに済む。
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(source), destination);
            // 設定の中にある所属タグへの参照は写し元を指したままなので、写し先に付け直す。
            _ = destination.Settings;
        }

        /// <summary>2つの専用タグの設定が同じか。所属タグへの参照の違いは無視する。</summary>
        public static bool HasSameSettings(EchoTagDefinition left, EchoTagDefinition right) =>
            ToComparableJson(left) == ToComparableJson(right);

        // 設定の中の所属タグへの参照は、作業用の写しでは写し自身を指すため、比べる前に消す。
        static string ToComparableJson(EchoTagDefinition tag) =>
            _ownerReferencePattern.Replace(JsonUtility.ToJson(tag), "\"_definition\":null");

        /// <summary>excludedを除いて、tagを使っている場所を数え、確認ダイアログ用の文を作る。</summary>
        public static string DescribeOtherUsers(EchoTagDefinition tag, ICollection<Object> excluded, out int count)
        {
            var liveObjects = new List<string>();
            foreach (var target in StageUtility.GetCurrentStageHandle().FindComponentsOfType<EchoTarget>())
                // 実行時と同じく、専用タグが未設定なら旧EchoTagの指定を使う物体も、このタグを使っているものとして数える。
                if (target.Definition == tag && !excluded.Contains(target)) liveObjects.Add(target.name);

            // 今開いているシーン・プレハブは保存前の状態を上で数えたため、ファイルの検索からは外す。
            var skippedPaths = new HashSet<string>();
            for (int i = 0; i < SceneManager.sceneCount; i++) skippedPaths.Add(SceneManager.GetSceneAt(i).path);
            var prefabStage = PrefabStageUtility.GetCurrentPrefabStage();
            if (prefabStage) skippedPaths.Add(prefabStage.assetPath);

            string tagPath = AssetDatabase.GetAssetPath(tag);
            var prefabs = FindReferencingAssets("t:Prefab", tagPath, skippedPaths);
            var scenes = FindReferencingAssets("t:Scene", tagPath, skippedPaths);
            count = liveObjects.Count + prefabs.Count + scenes.Count;

            var text = new StringBuilder();
            AppendUsers(text, "今開いているシーン（またはプレハブ）のほかの物体", liveObjects);
            AppendUsers(text, "このタグを使っているプレハブ", prefabs);
            AppendUsers(text, "このタグを使っている、開いていないシーン", scenes);
            return text.ToString();
        }

        // 直接参照しているファイルだけを数える。入れ子のプレハブは、使っているプレハブ自身が数えられる。
        static List<string> FindReferencingAssets(string filter, string tagPath, HashSet<string> skippedPaths)
        {
            var result = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets(filter, new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (skippedPaths.Contains(path)) continue;
                if (Array.IndexOf(AssetDatabase.GetDependencies(path, false), tagPath) >= 0) result.Add(Path.GetFileNameWithoutExtension(path));
            }
            return result;
        }

        static void AppendUsers(StringBuilder text, string label, List<string> names)
        {
            text.Append($"・{label}：{names.Count} 個");
            if (names.Count > 0)
            {
                int shown = Mathf.Min(names.Count, MaximumListedNames);
                text.Append("（").Append(string.Join("、", names.GetRange(0, shown)));
                if (names.Count > shown) text.Append(" ほか");
                text.Append("）");
            }
            text.AppendLine();
        }
    }
}
