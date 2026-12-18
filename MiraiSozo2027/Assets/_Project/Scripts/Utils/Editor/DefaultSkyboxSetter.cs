using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Aura.Editor
{
    /// <summary>
    /// Unity エディタで新規シーンを作成した際、デフォルトの Skybox マテリアルに
    /// プロジェクト共通の M_SkyBox01 を自動設定するエディタ拡張。
    /// </summary>
    [InitializeOnLoad]
    public static class DefaultSkyboxSetter
    {
        private const string DefaultSkyboxGuid = "526355d0b849fa84686511cf453f8c31";
        private const string FallbackSkyboxAssetPath = "Assets/_Project/Materials/M_SkyBox01.mat";

        static DefaultSkyboxSetter()
        {
            EditorSceneManager.newSceneCreated -= HandleNewSceneCreated;
            EditorSceneManager.newSceneCreated += HandleNewSceneCreated;
        }

        private static void HandleNewSceneCreated(Scene scene, NewSceneSetup setup, NewSceneMode mode)
        {
            if (Application.isPlaying || !scene.IsValid() || !scene.isLoaded)
            {
                return;
            }

            Material skyboxMaterial = LoadDefaultSkyboxMaterial();
            if (skyboxMaterial == null)
            {
                Debug.LogWarning(
                    $"[{nameof(DefaultSkyboxSetter)}] デフォルト Skybox マテリアルが見つかりません: {FallbackSkyboxAssetPath} (GUID: {DefaultSkyboxGuid})");
                return;
            }

            Scene previousActiveScene = SceneManager.GetActiveScene();
            bool isActiveSceneChanged = false;
            if (previousActiveScene != scene)
            {
                isActiveSceneChanged = SceneManager.SetActiveScene(scene);
                if (!isActiveSceneChanged)
                {
                    return;
                }
            }

            try
            {
                if (RenderSettings.skybox != skyboxMaterial)
                {
                    RenderSettings.skybox = skyboxMaterial;
                    DynamicGI.UpdateEnvironment();
                }
            }
            finally
            {
                if (isActiveSceneChanged && previousActiveScene.IsValid() && previousActiveScene.isLoaded)
                {
                    SceneManager.SetActiveScene(previousActiveScene);
                }
            }
        }

        private static Material LoadDefaultSkyboxMaterial()
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(DefaultSkyboxGuid);
            if (string.IsNullOrEmpty(assetPath))
            {
                assetPath = FallbackSkyboxAssetPath;
            }

            return AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        }
    }
}
