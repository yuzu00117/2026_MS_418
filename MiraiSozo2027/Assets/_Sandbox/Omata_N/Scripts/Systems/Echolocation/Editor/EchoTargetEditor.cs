// 親タグでまとめる対象の設定画面。手動所有範囲を検証する。
// 専用タグの検索・新規作成と、付いている専用タグの設定の編集（保存の確認付き）もここで行う。
using UnityEditor;
using UnityEngine;

namespace Aura.Echolocation.Editor
{
    [CustomEditor(typeof(EchoTarget)), CanEditMultipleObjects]
    public sealed class EchoTargetEditor : UnityEditor.Editor
    {
        private const string EnabledPath = "m_Enabled";
        private const string DefinitionPath = "_definition";
        private const string PickerButtonLabel = "検索・作成";
        private const float PickerButtonWidth = 72;
        // 検索の一覧はInspectorの幅に合わせ、長いタグ名でも読める広さにする。
        private const float PickerWidthRatio = .6f;
        private const string SaveDialogTitle = "専用タグの設定を保存";
        private const string DiscardDialogTitle = "専用タグの変更を破棄";
        // 選び直すたびに閉じないよう、開閉の状態はエディタを閉じるまで覚えておく。
        private const string ExpandedStateKey = "Aura.Echolocation.EchoTargetEditor.IsTagSettingsExpanded";

        private readonly EchoTagEditSession _session = new EchoTagEditSession();
        // スクリプトの再読み込みでInspectorが閉じるときは、保存の確認を出さない。再読み込み後はfalseに戻る。
        private static bool _isReloading;

        [InitializeOnLoadMethod]
        static void WatchReload() => AssemblyReloadEvents.beforeAssemblyReload += () => _isReloading = true;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawEnabledToggle();
            EditorGUILayout.HelpBox("エコー対象にはこのコンポーネントだけを付けます。表示と遮断の設定は専用タグアセットで編集します。子に別のEchoTargetがある場合は子側が優先されます。", MessageType.Info);
            DrawDefinitionField();
            foreach (var selected in targets)
            {
                var echoTarget = (EchoTarget)selected;
                if (!echoTarget.LegacyTag) continue;
                string inherited = echoTarget.OwnDefinition ? "" : "専用タグが未設定のため、旧EchoTagの指定を使用しています。";
                EchoComponentMigration.DrawLegacyNotice($"{echoTarget.name} に旧EchoTagが残っています。{inherited}");
                break;
            }
            var manual = serializedObject.FindProperty("_isManualRendererSelectionEnabled");
            EditorGUILayout.PropertyField(manual, new GUIContent("Rendererを手動指定"));
            if (manual.boolValue)
            {
                var list = serializedObject.FindProperty("_renderers");
                EditorGUILayout.PropertyField(list, new GUIContent("対象Renderer"), true);
                var seenItems = new System.Collections.Generic.HashSet<Renderer>();
                for (int i = 0; i < list.arraySize; i++)
                {
                    var renderer = list.GetArrayElementAtIndex(i).objectReferenceValue as Renderer;
                    if (!renderer || !seenItems.Add(renderer) || renderer.GetComponentInParent<EchoTarget>(true) != (EchoTarget)target)
                        EditorGUILayout.HelpBox($"行{i + 1}：自身または子のRendererを重複なく指定してください。子EchoTargetの所有物は指定できません。", MessageType.Error);
                }
            }

            serializedObject.ApplyModifiedProperties();
            if (GUILayout.Button("子Rendererの登録を更新"))
                foreach (var selected in targets)
                    ((EchoTarget)selected).RefreshRenderers();
            DrawTagSettings();
            DrawRuntimeState();
        }

        // コンポーネント名の横のチェックと同じ値。プレハブにまとめて付けた後、要らない物だけ外せるよう目立つ場所に出す。
        private void DrawEnabledToggle()
        {
            var enabled = serializedObject.FindProperty(EnabledPath);
            EditorGUILayout.PropertyField(enabled, new GUIContent("エコーの対象にする", "オフにすると、EchoTarget が付いていないのと同じ扱いになります。コンポーネント名の横のチェックと同じものです。"));
            if (!enabled.hasMultipleDifferentValues && !enabled.boolValue)
                EditorGUILayout.HelpBox("オフの間は EchoTarget が付いていないのと同じ扱いです。エコーで表示されず、波を遮断する普通の物体になります。", MessageType.Warning);
        }

        private void DrawDefinitionField()
        {
            var definition = serializedObject.FindProperty(DefinitionPath);
            // 変更の途中で別のタグに替えると、どのタグへの変更なのか分からなくなるため、先に保存か破棄をしてもらう。
            using (new EditorGUI.DisabledScope(_session.HasChanges))
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(definition, new GUIContent("専用タグ"));
                var buttonRect = GUILayoutUtility.GetRect(new GUIContent(PickerButtonLabel), EditorStyles.miniButton, GUILayout.Width(PickerButtonWidth));
                if (GUI.Button(buttonRect, new GUIContent(PickerButtonLabel, "専用タグを名前で探して選びます。見つからなければ、その名前で新しく作れます。"), EditorStyles.miniButton))
                {
                    var current = definition.hasMultipleDifferentValues ? null : definition.objectReferenceValue as EchoTagDefinition;
                    PopupWindow.Show(buttonRect, new EchoTagPickerPopup(current, EditorGUIUtility.currentViewWidth * PickerWidthRatio, AssignDefinition, CreateAndAssign));
                }
            }
            if (_session.HasChanges)
                EditorGUILayout.HelpBox("専用タグの設定に保存していない変更があります。保存するか破棄してから、専用タグを変えられます。", MessageType.Warning);
        }

        private void AssignDefinition(EchoTagDefinition tag)
        {
            // 一覧を閉じてから呼ばれるため、その間に選択が変わってこの画面が無くなっていることがある。
            if (!this || !serializedObject.targetObject) return;
            serializedObject.Update();
            serializedObject.FindProperty(DefinitionPath).objectReferenceValue = tag;
            serializedObject.ApplyModifiedProperties();
        }

        private void CreateAndAssign(string name)
        {
            var tag = EchoTagAssetUtility.CreateTagWithDialog(name, null);
            if (!tag) return;
            AssignDefinition(tag);
            EditorGUIUtility.PingObject(tag);
        }

        private void DrawTagSettings()
        {
            var definition = serializedObject.FindProperty(DefinitionPath);
            EditorGUILayout.Space();
            if (definition.hasMultipleDifferentValues && !_session.HasChanges)
            {
                _session.Bind(null);
                EditorGUILayout.HelpBox("選んでいる物体の専用タグがそろっていないため、ここでは専用タグの設定を編集できません。", MessageType.None);
                return;
            }
            // 変更中は専用タグ欄を触れないため、変わるのはUndoのときだけ。そのときも変更中のタグの編集を続ける。
            if (!_session.HasChanges) _session.Bind(definition.objectReferenceValue as EchoTagDefinition);
            if (!_session.Source) return;

            bool isExpanded = SessionState.GetBool(ExpandedStateKey, false);
            string title = _session.HasChanges ? "専用タグの設定（保存していない変更あり）" : "専用タグの設定";
            isExpanded = EditorGUILayout.BeginFoldoutHeaderGroup(isExpanded, title);
            EditorGUILayout.EndFoldoutHeaderGroup();
            SessionState.SetBool(ExpandedStateKey, isExpanded);
            if (isExpanded)
            {
                EditorGUILayout.HelpBox($"専用タグ「{_session.Source.DisplayName}」の設定です。ここでの変更は「保存」を押すまで専用タグに反映されません。保存すると、同じ専用タグを使っている物体すべてに反映されます。", MessageType.Info);
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                _session.Draw();
                EditorGUILayout.EndVertical();
            }
            if (!_session.HasChanges) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("保存…")) ConfirmSave(false);
                if (GUILayout.Button("変更を破棄…")) ConfirmDiscard();
            }
        }

        // 選ぶ物体を変えたときなど、変更を残したまま画面が閉じるときは、保存か破棄が決まるまで確認を続ける。
        private void ConfirmSave(bool isClosing)
        {
            while (_session.HasChanges)
            {
                var source = _session.Source;
                string others = EchoTagAssetUtility.DescribeOtherUsers(source, targets, out _);
                string opening = isClosing ? "専用タグの設定に保存していない変更があります。\n\n" : "";
                string message = $"{opening}専用タグ「{source.DisplayName}」を使っている、ほかの場所：\n{others}\n" +
                                 "保存すると、同じ専用タグを使っている物体はすべて同じ動きになります。よろしいですか？";
                // Escで閉じたときは2番目のボタンの扱いになるため、破棄（さらに確認あり）を2番目にする。
                int choice = EditorUtility.DisplayDialogComplex(SaveDialogTitle, message, "はい", "変更をすべて破棄する", "今作った設定で新しくタグを作る");
                if (choice == 0) _session.Save();
                else if (choice == 2) SaveAsNewTag();
                else ConfirmDiscard();
                if (!isClosing) return;
            }
        }

        private void SaveAsNewTag()
        {
            var tag = _session.SaveAsNewTag();
            if (!tag) return;
            // 新しいタグは今の設定で作ったので、元のタグは変えずに戻し、この物体だけ新しいタグへ付け替える。
            _session.Revert();
            AssignDefinition(tag);
            EditorGUIUtility.PingObject(tag);
        }

        private void ConfirmDiscard()
        {
            string message = $"専用タグ「{_session.Source.DisplayName}」に加えた変更をすべて破棄します。\n破棄した変更は元に戻せません。よろしいですか？";
            if (EditorUtility.DisplayDialog(DiscardDialogTitle, message, "破棄する", "やめる")) _session.Revert();
        }

        private void OnDisable()
        {
            // 再生の開始・終了のときは画面が作り直されるだけなので、確認を出さない。
            bool isChangingPlayMode = EditorApplication.isPlayingOrWillChangePlaymode != EditorApplication.isPlaying;
            if (_session.HasChanges && !_isReloading && !isChangingPlayMode) ConfirmSave(true);
            _session.Dispose();
        }

        // 実体化の進み具合は実行中にしか変わらないため、再生中だけ毎フレーム描き直す。
        public override bool RequiresConstantRepaint() => Application.isPlaying;

        private void DrawRuntimeState()
        {
            if (!Application.isPlaying || targets.Length != 1) return;
            var echoTarget = (EchoTarget)target;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("実行中の状態", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.EnumPopup("状態", echoTarget.State);
            var rect = EditorGUILayout.GetControlRect();
            EditorGUI.ProgressBar(rect, echoTarget.MaterializationProgress, $"実体化 {echoTarget.MaterializationProgress:P0}（照射 {echoTarget.IrradiationSeconds:F2}秒）");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("実体化させる")) echoTarget.Materialize();
                if (GUILayout.Button("透明に戻す")) echoTarget.ResetToTransparent();
            }
        }
    }
}
