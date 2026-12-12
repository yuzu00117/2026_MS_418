// フォルダを選び、その下のプレハブへEchoTargetを付ける・専用タグを付ける画面。
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Aura.Echolocation.Editor
{
    /// <summary>指定フォルダより下のプレハブへ、EchoTargetと専用タグを一括で付ける画面。</summary>
    public sealed class EchoPrefabFolderSetupWindow : EditorWindow
    {
        private const string WindowTitle = "フォルダのプレハブへの一括設定";
        private DefaultAsset _folder;
        private bool _isTargetEnabled = true;
        private EchoTagDefinition _definition;
        private bool _canReplace;
        private readonly List<string> _targetCandidates = new List<string>();
        private readonly List<string> _tagCandidates = new List<string>();
        private bool _hasTargetPreview;
        private bool _hasTagPreview;
        private Vector2 _scroll;

        [MenuItem("Tools/エコーロケーション/06 フォルダのプレハブに EchoTarget とタグを付ける", false, 106)]
        public static void Open() => GetWindow<EchoPrefabFolderSetupWindow>(WindowTitle);

        private string FolderPath => _folder ? AssetDatabase.GetAssetPath(_folder) : null;

        private void OnGUI()
        {
            EditorGUILayout.HelpBox("選んだフォルダより下（中のフォルダも含む）のプレハブを書き換えます。プレハブのファイルを直接保存するため、Undo では戻せません。先に「対象を見る」で確かめてから実行してください。", MessageType.Info);
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                DrawFolder();
                EditorGUILayout.Space();
                _scroll = EditorGUILayout.BeginScrollView(_scroll);
                DrawAddTarget();
                EditorGUILayout.Space();
                DrawAssignTag();
                EditorGUILayout.EndScrollView();
            }
        }

        private void DrawFolder()
        {
            EditorGUI.BeginChangeCheck();
            var picked = (DefaultAsset)EditorGUILayout.ObjectField("対象のフォルダ", _folder, typeof(DefaultAsset), false);
            if (EditorGUI.EndChangeCheck())
            {
                // フォルダ以外のファイルを入れられた時は受け付けない。
                _folder = picked && AssetDatabase.IsValidFolder(AssetDatabase.GetAssetPath(picked)) ? picked : null;
                ClearPreviews();
            }
            if (GUILayout.Button("Project で選んでいるフォルダを使う"))
            {
                var selected = Selection.activeObject as DefaultAsset;
                if (selected && AssetDatabase.IsValidFolder(AssetDatabase.GetAssetPath(selected))) { _folder = selected; ClearPreviews(); }
                else ShowNotification(new GUIContent("Project ウィンドウでフォルダを選んでください"));
            }
        }

        private void DrawAddTarget()
        {
            EditorGUILayout.LabelField("① EchoTarget を付ける", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("プレハブの一番上のオブジェクトに EchoTarget を付けます。すでに付いているプレハブは変えません。", MessageType.None);
            EditorGUI.BeginChangeCheck();
            _isTargetEnabled = EditorGUILayout.Toggle(new GUIContent("オンで付ける", "オフで付けると、エコーの対象になりません。使う物だけ後からオンにできます。"), _isTargetEnabled);
            if (EditorGUI.EndChangeCheck()) _hasTargetPreview = false;
            using (new EditorGUI.DisabledScope(!_folder))
            {
                if (GUILayout.Button("付けるプレハブを見る"))
                {
                    _targetCandidates.Clear();
                    _targetCandidates.AddRange(EchoPrefabFolderSetup.FindTargetlessPrefabs(EchoPrefabFolderSetup.FindPrefabs(FolderPath)));
                    _hasTargetPreview = true;
                }
            }
            if (!_hasTargetPreview) return;
            DrawCandidates(_targetCandidates);
            using (new EditorGUI.DisabledScope(_targetCandidates.Count == 0))
            {
                if (!GUILayout.Button($"{_targetCandidates.Count} 個のプレハブに EchoTarget を付ける")) return;
                string state = _isTargetEnabled ? "オン" : "オフ";
                if (!EditorUtility.DisplayDialog(WindowTitle, $"{_targetCandidates.Count} 個のプレハブに、{state}にした EchoTarget を付けます。Undo では戻せません。", "付ける", "やめる")) return;
                int count = Run(() => EchoPrefabFolderSetup.AddEchoTargets(_targetCandidates, _isTargetEnabled));
                Finish($"{count} 個のプレハブに EchoTarget を付けました。");
            }
        }

        private void DrawAssignTag()
        {
            EditorGUILayout.LabelField("② 専用タグを付ける", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("EchoTarget の付いているプレハブで、プレハブの中のすべての EchoTarget に専用タグを付けます。EchoTarget の無いプレハブは変えません。", MessageType.None);
            EditorGUI.BeginChangeCheck();
            _definition = (EchoTagDefinition)EditorGUILayout.ObjectField("付ける専用タグ", _definition, typeof(EchoTagDefinition), false);
            _canReplace = EditorGUILayout.Toggle(new GUIContent("付いているタグも置き換える", "オフのときは、まだタグが付いていない EchoTarget だけに付けます。"), _canReplace);
            if (EditorGUI.EndChangeCheck()) _hasTagPreview = false;
            using (new EditorGUI.DisabledScope(!_folder || !_definition))
            {
                if (GUILayout.Button("付けるプレハブを見る"))
                {
                    _tagCandidates.Clear();
                    _tagCandidates.AddRange(EchoPrefabFolderSetup.FindTagCandidates(EchoPrefabFolderSetup.FindPrefabs(FolderPath), _definition, _canReplace));
                    _hasTagPreview = true;
                }
            }
            if (!_hasTagPreview) return;
            DrawCandidates(_tagCandidates);
            using (new EditorGUI.DisabledScope(_tagCandidates.Count == 0 || !_definition))
            {
                if (!GUILayout.Button($"{_tagCandidates.Count} 個のプレハブに「{(_definition ? _definition.name : string.Empty)}」を付ける")) return;
                if (!EditorUtility.DisplayDialog(WindowTitle, $"{_tagCandidates.Count} 個のプレハブの EchoTarget に「{_definition.name}」を付けます。Undo では戻せません。", "付ける", "やめる")) return;
                var definition = _definition;
                int count = Run(() => EchoPrefabFolderSetup.AssignTag(_tagCandidates, definition, _canReplace));
                Finish($"{count} 個のプレハブに「{definition.name}」を付けました。");
            }
        }

        private static void DrawCandidates(List<string> candidates)
        {
            EditorGUILayout.LabelField("対象", $"{candidates.Count} 個");
            foreach (var path in candidates)
                EditorGUILayout.ObjectField(AssetDatabase.LoadAssetAtPath<GameObject>(path), typeof(GameObject), false);
        }

        private static int Run(System.Func<int> action)
        {
            try
            {
                EditorUtility.DisplayProgressBar(WindowTitle, "プレハブを書き換えています", 0);
                return action();
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        private void Finish(string message)
        {
            AssetDatabase.SaveAssets();
            Debug.Log($"[{WindowTitle}] {message}");
            ClearPreviews();
            ShowNotification(new GUIContent(message));
            GUIUtility.ExitGUI();
        }

        private void ClearPreviews()
        {
            _hasTargetPreview = false;
            _hasTagPreview = false;
            _targetCandidates.Clear();
            _tagCandidates.Clear();
        }
    }
}
