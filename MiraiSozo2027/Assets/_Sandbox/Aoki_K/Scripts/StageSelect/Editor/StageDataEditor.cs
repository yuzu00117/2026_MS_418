using UnityEditor;
using UnityEngine;

namespace Aura.StageSelect.Editor
{
    /// <summary>
    /// StageData のカスタム Inspector（IMGUI 描画）。
    /// Unity 6 の UI Toolkit Inspector における複数行 TextArea の日本語 IME 確定不具合を回避する。
    /// </summary>
    [CustomEditor(typeof(StageData))]
    public class StageDataEditor : UnityEditor.Editor
    {
        private const float DescriptionMinHeight = 68f;
        private const float DescriptionTopSpace = 2f;
        private static readonly GUIContent DescriptionLabel =
            new GUIContent("Description", "ステージ選択時に詳細パネルへ表示する説明文");

        private SerializedProperty _stageIdProp;
        private SerializedProperty _displayNameProp;
        private SerializedProperty _descriptionProp;
        private SerializedProperty _targetSceneProp;
        private SerializedProperty _thumbnailProp;
        private SerializedProperty _totalCollectibleCountProp;
        private SerializedProperty _prerequisiteStageIdsProp;

        private GUIStyle _wrappedTextAreaStyle;

        private void OnEnable()
        {
            _stageIdProp = serializedObject.FindProperty("_stageId");
            _displayNameProp = serializedObject.FindProperty("_displayName");
            _descriptionProp = serializedObject.FindProperty("_description");
            _targetSceneProp = serializedObject.FindProperty("_targetScene");
            _thumbnailProp = serializedObject.FindProperty("_thumbnail");
            _totalCollectibleCountProp = serializedObject.FindProperty("_totalCollectibleCount");
            _prerequisiteStageIdsProp = serializedObject.FindProperty("_prerequisiteStageIds");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            EnsureTextAreaStyle();

            // Script 欄（読み取り専用）
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.ObjectField("Script", MonoScript.FromScriptableObject((StageData)target), typeof(StageData), false);
            }

            EditorGUILayout.PropertyField(_stageIdProp);
            EditorGUILayout.PropertyField(_displayNameProp);

            // Description 欄：IME 確定ズレ防止のため IMGUI の TextArea で描画し、変更時のみ反映する
            EditorGUILayout.Space(DescriptionTopSpace);
            EditorGUILayout.LabelField(DescriptionLabel);
            EditorGUI.BeginChangeCheck();
            string newDescription = EditorGUILayout.TextArea(
                _descriptionProp.stringValue,
                _wrappedTextAreaStyle,
                GUILayout.MinHeight(DescriptionMinHeight)
            );
            if (EditorGUI.EndChangeCheck())
            {
                _descriptionProp.stringValue = newDescription;
            }

            EditorGUILayout.PropertyField(_targetSceneProp);
            EditorGUILayout.PropertyField(_thumbnailProp);
            EditorGUILayout.PropertyField(_totalCollectibleCountProp);
            EditorGUILayout.PropertyField(_prerequisiteStageIdsProp, true);

            serializedObject.ApplyModifiedProperties();
        }

        private void EnsureTextAreaStyle()
        {
            if (_wrappedTextAreaStyle != null) return;

            _wrappedTextAreaStyle = new GUIStyle(EditorStyles.textArea)
            {
                wordWrap = true
            };
        }
    }
}
