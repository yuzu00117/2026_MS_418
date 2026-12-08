// EchoTargetの専用タグ欄から開く検索付きの一覧。Unity標準の選択画面には項目を足せないため、自前で用意する。
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace Aura.Echolocation.Editor
{
    /// <summary>専用タグを検索して選ぶ。検索欄の文字を名前にして、新しい専用タグも作れる。</summary>
    public sealed class EchoTagPickerPopup : PopupWindowContent
    {
        private const float MinimumWidth = 260;
        private const float Height = 320;
        private const string NoneLabel = "（なし）";
        // 今の専用タグの行を目立たせる色。選択中の行と同じ青系にする。
        private static readonly Color _currentHighlight = new Color(.24f, .48f, .9f, .35f);

        private readonly EchoTagDefinition _current;
        private readonly Action<EchoTagDefinition> _onSelected;
        private readonly Action<string> _onCreateRequested;
        private readonly float _width;
        private readonly List<EchoTagDefinition> _tags;
        private readonly List<EchoTagDefinition> _matches = new List<EchoTagDefinition>();
        private SearchField _searchField;
        private string _searchText = string.Empty;
        private Vector2 _scroll;

        /// <param name="onSelected">タグ（「なし」はnull）を選んだとき。</param>
        /// <param name="onCreateRequested">新しく作るを押したとき。検索欄の文字を渡す。</param>
        public EchoTagPickerPopup(EchoTagDefinition current, float width, Action<EchoTagDefinition> onSelected, Action<string> onCreateRequested)
        {
            _current = current;
            _width = Mathf.Max(MinimumWidth, width);
            _onSelected = onSelected;
            _onCreateRequested = onCreateRequested;
            _tags = EchoTagAssetUtility.FindAllTags();
            UpdateMatches();
        }

        public override Vector2 GetWindowSize() => new Vector2(_width, Height);

        public override void OnOpen()
        {
            _searchField = new SearchField();
            _searchField.SetFocus();
        }

        public override void OnGUI(Rect rect)
        {
            HandleKeyboard();
            string searchText = _searchField.OnGUI(EditorGUILayout.GetControlRect(), _searchText);
            if (searchText != _searchText)
            {
                _searchText = searchText;
                UpdateMatches();
            }

            string trimmed = _searchText.Trim();
            string createLabel = trimmed.Length == 0 ? "＋ 新しい専用タグを作る…" : $"＋「{trimmed}」で新しい専用タグを作る…";
            if (GUILayout.Button(createLabel)) RequestCreate();
            EditorGUILayout.Space(2);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            if (trimmed.Length == 0 && DrawItem(NoneLabel, string.Empty, _current == null)) Select(null);
            foreach (var tag in _matches)
                if (DrawItem(GetLabel(tag), tag.Description, tag == _current)) Select(tag);
            if (_matches.Count == 0) EditorGUILayout.LabelField("一致する専用タグはありません。", EditorStyles.miniLabel);
            EditorGUILayout.EndScrollView();
        }

        // Enterで、一致したものが1つ以上あれば先頭を選び、無ければ検索欄の名前で新しく作る。
        void HandleKeyboard()
        {
            var current = Event.current;
            if (current.type != EventType.KeyDown) return;
            if (current.keyCode != KeyCode.Return && current.keyCode != KeyCode.KeypadEnter) return;
            current.Use();
            if (_matches.Count > 0) Select(_matches[0]);
            else RequestCreate();
        }

        static bool DrawItem(string label, string tooltip, bool isCurrent)
        {
            var style = isCurrent ? EditorStyles.boldLabel : EditorStyles.label;
            var rect = EditorGUILayout.GetControlRect();
            if (isCurrent) EditorGUI.DrawRect(rect, _currentHighlight);
            return GUI.Button(rect, new GUIContent(label, tooltip), style);
        }

        // 表示名とアセット名が違うときは、両方で見分けられるように並べる。
        static string GetLabel(EchoTagDefinition tag) =>
            tag.DisplayName == tag.name ? tag.name : $"{tag.DisplayName}（{tag.name}）";

        void UpdateMatches()
        {
            _matches.Clear();
            string text = _searchText.Trim();
            foreach (var tag in _tags)
                if (text.Length == 0 ||
                    tag.DisplayName.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                    tag.name.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0)
                    _matches.Add(tag);
        }

        // 呼び出し先がダイアログを出したり値を書き換えたりできるよう、この画面の描画が終わってから呼ぶ。
        void Select(EchoTagDefinition tag)
        {
            editorWindow.Close();
            EditorApplication.delayCall += () => _onSelected(tag);
        }

        // 保存先を選ぶ画面を出す前に閉じ、選択画面が裏に残らないようにする。
        void RequestCreate()
        {
            string name = _searchText.Trim();
            editorWindow.Close();
            EditorApplication.delayCall += () => _onCreateRequested(name);
        }
    }
}
