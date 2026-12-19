using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Aura.HudFx.Editor
{
    /// <summary>
    /// 試しの HUD 演出（開始の演出・グリッチ）を、今開いているシーンに置くメニュー。
    /// 置くのは「HudFx」という空の GameObject 1 つだけで、HUD の部品はプレイ中に名前で探すので、プレハブは書き換えない
    /// </summary>
    public static class HudFxSetupMenu
    {
        private const string ObjectName = "HudFx";
        private const string ShaderFolder = "Assets/_Sandbox/Omata_N/Art/Shaders/HudFx";

        [MenuItem("Tools/Omata/HUD の演出を今のシーンに置く")]
        private static void PlaceInScene()
        {
            GameObject target = GameObject.Find(ObjectName);
            if (target == null)
            {
                target = new GameObject(ObjectName);
                Undo.RegisterCreatedObjectUndo(target, "HUD の演出を置く");
            }

            HudBootSequence boot = target.GetComponent<HudBootSequence>();
            if (boot == null)
            {
                boot = Undo.AddComponent<HudBootSequence>(target);
            }
            var bootSo = new SerializedObject(boot);
            bootSo.FindProperty("_revealShader").objectReferenceValue = LoadShader("UI_BootReveal.shader");
            bootSo.FindProperty("_waveShader").objectReferenceValue = LoadShader("UI_HexWave.shader");
            bootSo.ApplyModifiedProperties();

            HudGlitchController glitch = target.GetComponent<HudGlitchController>();
            if (glitch == null)
            {
                glitch = Undo.AddComponent<HudGlitchController>(target);
            }
            var glitchSo = new SerializedObject(glitch);
            glitchSo.FindProperty("_uiGlitchShader").objectReferenceValue = LoadShader("UI_HudGlitch.shader");
            glitchSo.FindProperty("_screenGlitchShader").objectReferenceValue = LoadShader("ScreenGlitch.shader");
            glitchSo.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(target.scene);
            Selection.activeGameObject = target;
            Debug.Log("[HudFxSetupMenu] 今のシーンに「HudFx」を置きました。プレイすると開始の演出が流れます");
        }

        private static Shader LoadShader(string fileName)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>($"{ShaderFolder}/{fileName}");
            if (shader == null)
            {
                Debug.LogError($"[HudFxSetupMenu] シェーダーが見つかりません: {ShaderFolder}/{fileName}");
            }
            return shader;
        }
    }
}
