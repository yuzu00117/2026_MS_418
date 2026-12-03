using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MiraiSozo.Options.Editor
{
    /// <summary>OptionSceneReferenceをSceneファイルの欄として表示し、指定したシーンをBuild Settingsへ自動で追加する。</summary>
    [CustomPropertyDrawer(typeof(OptionSceneReference))]
    public sealed class OptionSceneReferenceDrawer : PropertyDrawer
    {
        private const string AssetField = "_sceneAsset";
        private const string PathField = "_scenePath";
        private const float ButtonWidth = 150f;

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float line = EditorGUIUtility.singleLineHeight;
            return IsMissingFromBuild(GetScene(property)) ? line * 2f + EditorGUIUtility.standardVerticalSpacing : line;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var assetProperty = property.FindPropertyRelative(AssetField);
            var line = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            EditorGUI.BeginProperty(position, label, property);
            EditorGUI.BeginChangeCheck();
            var scene = (SceneAsset)EditorGUI.ObjectField(line, label, GetScene(property), typeof(SceneAsset), false);
            if (EditorGUI.EndChangeCheck())
            {
                assetProperty.objectReferenceValue = scene;
                property.FindPropertyRelative(PathField).stringValue = scene != null ? AssetDatabase.GetAssetPath(scene) : string.Empty;
                // 指定したシーンを読み込めるよう、Build Settingsにも追加する。
                AddToBuild(scene);
            }
            EditorGUI.EndProperty();
            if (!IsMissingFromBuild(scene)) return;
            // 後からBuild Settingsで外された場合に気付けるよう、警告と追加ボタンを出す。
            line.y += EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;
            var message = new Rect(line.x, line.y, line.width - ButtonWidth, line.height);
            EditorGUI.HelpBox(message, "Build Settingsに含まれていません", MessageType.Warning);
            if (GUI.Button(new Rect(message.xMax, line.y, ButtonWidth, line.height), "Build Settingsに追加")) AddToBuild(scene);
        }

        private static SceneAsset GetScene(SerializedProperty property)
            => property.FindPropertyRelative(AssetField).objectReferenceValue as SceneAsset;

        private static bool IsMissingFromBuild(SceneAsset scene)
        {
            if (scene == null) return false;
            string path = AssetDatabase.GetAssetPath(scene);
            return !EditorBuildSettings.scenes.Any(entry => entry.enabled && entry.path == path);
        }

        private static void AddToBuild(SceneAsset scene)
        {
            if (!IsMissingFromBuild(scene)) return;
            string path = AssetDatabase.GetAssetPath(scene);
            var scenes = EditorBuildSettings.scenes.ToList();
            int index = scenes.FindIndex(entry => entry.path == path);
            // 一覧にあって無効になっている場合は有効にし、ない場合は末尾に追加する。
            if (index >= 0) scenes[index] = new EditorBuildSettingsScene(path, true);
            else scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log("Build Settingsにシーンを追加しました: " + path);
        }
    }
}
