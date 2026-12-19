using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Aura.HudFx
{
    /// <summary>
    /// ゲーム画面（カメラの映像）にグリッチをかける Render Graph のパス。
    /// URP の設定アセットに足さなくても使えるよう、HudGlitchController がカメラの描画の直前に積む
    /// </summary>
    internal sealed class ScreenGlitchPass : ScriptableRenderPass
    {
        private static readonly int StrengthId = Shader.PropertyToID("_ScreenGlitchStrength");
        private static readonly int SeedId = Shader.PropertyToID("_ScreenGlitchSeed");
        private const int GlitchShaderPass = 0;

        private readonly Material _material;
        private float _strength;
        private float _seed;
        private bool _hasWarned;

        public ScreenGlitchPass(Material material)
        {
            _material = material;
            // ポストエフェクトの後だと、URP が画面へ直接書き込んでいて映像を読めないことがある。
            // ポストエフェクトの前なら必ず途中の映像があるので、ここで乱す（ブルームなどは乱れた映像にかかる）
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            requiresIntermediateTexture = true;
        }

        /// <summary>このフレームの強さとノイズの模様を受け取る</summary>
        public void Setup(float strength, float seed)
        {
            _strength = strength;
            _seed = seed;
        }

        // 毎フレーム同じ警告が並ばないよう、1 回だけ出す
        private void WarnOnce(string message)
        {
            if (!_hasWarned)
            {
                Debug.LogWarning(message);
                _hasWarned = true;
            }
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (_material == null)
            {
                return;
            }
            UniversalResourceData resources = frameData.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer)
            {
                WarnOnce("[ScreenGlitchPass] カメラの映像を読めないので、ゲーム画面のグリッチをかけられません");
                return;
            }

            _material.SetFloat(StrengthId, _strength);
            _material.SetFloat(SeedId, _seed);

            TextureHandle source = resources.activeColorTexture;
            TextureDesc desc = renderGraph.GetTextureDesc(source);
            desc.name = "Screen Glitch";
            desc.clearBuffer = false;
            TextureHandle destination = renderGraph.CreateTexture(desc);

            renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, destination, _material, GlitchShaderPass), "Screen Glitch");
            // 乱した映像を、この後の描画（UI など）の土台にする
            resources.cameraColor = destination;
        }
    }
}
