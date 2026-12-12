// 指定フォルダより下のプレハブへ、EchoTargetを付ける処理と、専用タグをまとめて付ける処理。
// 画面はEchoPrefabFolderSetupWindowが持ち、ここはテストできるよう処理だけを置く。
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Aura.Echolocation.Editor
{
    /// <summary>フォルダ内のプレハブへEchoTargetと専用タグを一括で付ける。</summary>
    public static class EchoPrefabFolderSetup
    {
        /// <summary>フォルダより下のプレハブを、元になるプレハブが先に来る順で返す。</summary>
        // 派生プレハブや、中に入れ子で置かれたプレハブは元の変更を受け継ぐ。
        // 元から先に変えておけば、受け継いだ側は同じ値になるので、上書きの設定が増えない。
        public static List<string> FindPrefabs(string folder)
        {
            var found = new List<string>();
            if (!AssetDatabase.IsValidFolder(folder)) return found;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                // FBXなどのモデルは中身を保存し直せないため外す。
                if (root && PrefabUtility.GetPrefabAssetType(root) != PrefabAssetType.Model && !found.Contains(path)) found.Add(path);
            }
            found.Sort(string.CompareOrdinal);
            var inFolder = new HashSet<string>(found);
            var ordered = new List<string>();
            var visited = new HashSet<string>();
            foreach (var path in found) AddDependenciesFirst(path, inFolder, visited, ordered);
            return ordered;
        }

        static void AddDependenciesFirst(string path, HashSet<string> inFolder, HashSet<string> visited, List<string> ordered)
        {
            if (!visited.Add(path)) return;
            var dependencies = AssetDatabase.GetDependencies(path, false);
            System.Array.Sort(dependencies, string.CompareOrdinal);
            foreach (var dependency in dependencies)
                if (dependency != path && inFolder.Contains(dependency)) AddDependenciesFirst(dependency, inFolder, visited, ordered);
            ordered.Add(path);
        }

        /// <summary>EchoTargetを付けることになるプレハブ。一番上のオブジェクトにまだ無い物だけ。</summary>
        public static List<string> FindTargetlessPrefabs(IReadOnlyList<string> prefabs)
        {
            var candidates = new List<string>();
            var candidateSet = new HashSet<string>();
            foreach (var path in prefabs)
            {
                var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                // 元のプレハブに付ければ、派生プレハブは受け継ぐので数えない。
                if (!root || root.GetComponent<EchoTarget>() || HasBaseIn(root, candidateSet)) continue;
                candidates.Add(path);
                candidateSet.Add(path);
            }
            return candidates;
        }

        static bool HasBaseIn(GameObject root, HashSet<string> paths)
        {
            for (var current = PrefabUtility.GetCorrespondingObjectFromSource(root); current; current = PrefabUtility.GetCorrespondingObjectFromSource(current))
                if (paths.Contains(AssetDatabase.GetAssetPath(current))) return true;
            return false;
        }

        /// <summary>一番上のオブジェクトにEchoTargetを付ける。付けたプレハブの数を返す。</summary>
        public static int AddEchoTargets(IReadOnlyList<string> prefabs, bool isEnabled)
        {
            int count = 0;
            foreach (var path in prefabs)
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    // 元のプレハブに付けた結果、すでに受け継いでいる場合は何もしない。
                    if (root.GetComponent<EchoTarget>()) continue;
                    var target = root.AddComponent<EchoTarget>();
                    target.enabled = isEnabled;
                    if (Save(root, path)) count++;
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            return count;
        }

        /// <summary>専用タグを付けることになるプレハブ。EchoTargetがあり、そのタグが変わる物だけ。</summary>
        public static List<string> FindTagCandidates(IReadOnlyList<string> prefabs, EchoTagDefinition definition, bool canReplace)
        {
            var candidates = new List<string>();
            var candidateSet = new HashSet<string>();
            foreach (var path in prefabs)
            {
                var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!root) continue;
                foreach (var target in root.GetComponentsInChildren<EchoTarget>(true))
                {
                    if (!NeedsTag(target, definition, canReplace) || WillInherit(target, candidateSet)) continue;
                    candidates.Add(path);
                    candidateSet.Add(path);
                    break;
                }
            }
            return candidates;
        }

        static bool NeedsTag(EchoTarget target, EchoTagDefinition definition, bool canReplace) =>
            target.OwnDefinition != definition && (canReplace || !target.OwnDefinition);

        // 元のプレハブの値をそのまま受け継いでいて、その元も今回変えるなら、元を変えるだけで済む。
        static bool WillInherit(EchoTarget target, HashSet<string> candidates)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromSource(target);
            return source && source.OwnDefinition == target.OwnDefinition && candidates.Contains(AssetDatabase.GetAssetPath(source));
        }

        /// <summary>プレハブ内のEchoTargetすべてに専用タグを付ける。変えたプレハブの数を返す。</summary>
        public static int AssignTag(IReadOnlyList<string> prefabs, EchoTagDefinition definition, bool canReplace)
        {
            int count = 0;
            foreach (var path in prefabs)
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    bool isChanged = false;
                    foreach (var target in root.GetComponentsInChildren<EchoTarget>(true))
                    {
                        // 元のプレハブを先に変えたので、受け継いだ物はここで同じ値になっていて飛ばされる。
                        if (!NeedsTag(target, definition, canReplace)) continue;
                        var serialized = new SerializedObject(target);
                        serialized.FindProperty("_definition").objectReferenceValue = definition;
                        serialized.ApplyModifiedPropertiesWithoutUndo();
                        isChanged = true;
                    }
                    if (isChanged && Save(root, path)) count++;
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            return count;
        }

        // 保存できなくても例外にはならず、ログが出るだけなので、成否を見て数える。
        static bool Save(GameObject root, string path)
        {
            PrefabUtility.SaveAsPrefabAsset(root, path, out bool isSaved);
            if (!isSaved) Debug.LogWarning($"[EchoPrefabFolderSetup] プレハブを保存できませんでした: {path}");
            return isSaved;
        }
    }
}
