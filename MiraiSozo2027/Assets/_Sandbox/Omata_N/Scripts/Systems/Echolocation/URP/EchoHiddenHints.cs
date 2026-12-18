// 透明な対象（指定があれば照射中の対象も）に、「そこに何かある」と分かるヒントを描く。対象のマテリアルには触れない。
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Aura.Echolocation
{
    /// <summary>透明な間（指定があれば照射中も）に出すヒントの描画。</summary>
    internal sealed class EchoHiddenHints : IDisposable
    {
        // Resourcesに置き、Rendererの設定を変えなくてもビルドに含まれるようにする。
        private const string ShaderResourceName = "EchoHiddenHint";
        private static readonly int ColorId = Shader.PropertyToID("_EchoHintColor");
        private static readonly int ParamsId = Shader.PropertyToID("_EchoHintParams");
        private static readonly int SceneColorId = Shader.PropertyToID("_EchoHintSceneColor");
        private static readonly Vector4 IdentityScaleBias = new Vector4(1, 1, 0, 0);
        private readonly List<EchoRenderItem> _items = new List<EchoRenderItem>();
        // _itemsと同じ順番で、プレイヤーとの距離に合わせて混ぜた見た目を持つ。
        private readonly List<EchoHiddenHintLook> _looks = new List<EchoHiddenHintLook>();
        private Material _material;

        sealed class Data
        {
            public List<EchoRenderItem> Items;
            public List<EchoHiddenHintLook> Looks;
            public Material Material;
            public TextureHandle SceneColor;
        }

        sealed class CopyData
        {
            public TextureHandle Source;
        }

        // 実体化中は通常の描画に任せるため出さない。照射中は、タグで指定した時だけ出す。
        // 戻り値は濃さの倍率（0なら出さない）。
        private static float GetMaterializationWeight(EchoRenderItem item)
        {
            var rule = item.Rule;
            if (rule == null || !rule.IsNormalRenderingHidden || !rule.HiddenHint.IsVisible) return 0;
            if (!item.Renderer || !item.Renderer.enabled || !item.Renderer.gameObject.activeInHierarchy) return 0;
            var target = item.EffectGroup as EchoTarget;
            return target ? rule.HiddenHint.GetMaterializationWeight(target.State, item.MaterializationProgress) : 0;
        }

        public void Record(RenderGraph graph, UniversalResourceData resources, EchoController controller)
        {
            _items.Clear();
            _looks.Clear();
            bool needsSceneColor = false;
            var player = GetPlayerPosition(controller);
            foreach (var item in controller.RenderItems)
            {
                float weight = GetMaterializationWeight(item);
                if (weight <= 0) continue;
                var hint = item.Rule.HiddenHint;
                // 大きな床などでも、近い所に立てば近いと分かるよう、中心ではなく一番近い所までの距離で比べる。
                var look = hint.GetLook(EchoHiddenHintDistance.FromRenderer(item.Renderer, player)).ScaleIntensity(weight);
                if (look.Intensity <= 0) continue;
                _items.Add(item);
                _looks.Add(look);
                needsSceneColor |= hint.Mode == EchoHiddenHintMode.HeatHaze;
            }
            if (_items.Count == 0 || !EnsureMaterial()) return;
            // 陽炎の後ろに水などの透明な物があっても映るよう、URPの不透明物だけのコピーではなく、
            // 透明な物まで描き終えた今の画面をコピーして使う。
            var sceneColor = needsSceneColor ? CopySceneColor(graph, resources) : TextureHandle.nullHandle;

            using var builder = graph.AddRasterRenderPass<Data>("Echo.HiddenHint", out var data);
            data.Items = _items;
            data.Looks = _looks;
            data.Material = _material;
            data.SceneColor = sceneColor;
            if (sceneColor.IsValid()) builder.UseTexture(sceneColor, AccessFlags.Read);
            builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
            // 手前の壁に隠れた部分には出さないよう、深度で比べる（書き込みはしない）。
            builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Read);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc((Data passData, RasterGraphContext ctx) =>
            {
                if (passData.SceneColor.IsValid()) ctx.cmd.SetGlobalTexture(SceneColorId, passData.SceneColor);
                for (int i = 0; i < passData.Items.Count; i++)
                {
                    var item = passData.Items[i];
                    if (!item.Renderer) continue;
                    var look = passData.Looks[i];
                    // 設定した色はsRGBのため、ほかのエコー表示と同じくLinearの時は変換する。
                    // SetGlobalColorは変換の扱いが分かりにくいため、変換済みの値をVectorで渡す。
                    var color = QualitySettings.activeColorSpace == ColorSpace.Linear ? look.Color.linear : look.Color;
                    ctx.cmd.SetGlobalVector(ColorId, color);
                    ctx.cmd.SetGlobalVector(ParamsId, new Vector4(look.Intensity, look.Scale, look.Speed, look.Rainbow));
                    // パスの順番は、完全な透明を除いたEchoHiddenHintModeの並びと同じ。
                    int pass = (int)item.Rule.HiddenHint.Mode - 1;
                    for (int subMesh = 0; subMesh < item.SubMeshCount; subMesh++)
                        ctx.cmd.DrawRenderer(item.Renderer, passData.Material, subMesh, pass);
                }
            });
        }

        // 表示対象から外すルートはプレイヤー本体（プレイヤーのプレハブではルートを指定している）なので、その位置をプレイヤーの位置とする。
        // 未設定のときはControllerを付けた物（プレイヤーに付ける）の位置を使う。
        private static Vector3 GetPlayerPosition(EchoController controller) =>
            (controller.ExcludedRoot ? controller.ExcludedRoot : controller.transform).position;

        private static TextureHandle CopySceneColor(RenderGraph graph, UniversalResourceData resources)
        {
            var desc = graph.GetTextureDesc(resources.activeColorTexture);
            desc.name = "Echo hidden hint scene color";
            desc.depthBufferBits = DepthBits.None;
            desc.msaaSamples = MSAASamples.None;
            desc.clearBuffer = false;
            var copy = graph.CreateTexture(desc);
            using var builder = graph.AddRasterRenderPass<CopyData>("Echo.HiddenHintSceneColor", out var data);
            data.Source = resources.activeColorTexture;
            builder.UseTexture(data.Source, AccessFlags.Read);
            builder.SetRenderAttachment(copy, 0, AccessFlags.Write);
            builder.SetRenderFunc((CopyData passData, RasterGraphContext ctx) => Blitter.BlitTexture(ctx.cmd, passData.Source, IdentityScaleBias, 0, false));
            return copy;
        }

        private bool EnsureMaterial()
        {
            if (_material) return true;
            var shader = Resources.Load<Shader>(ShaderResourceName);
            if (!shader) return false;
            _material = CoreUtils.CreateEngineMaterial(shader);
            return _material;
        }

        public void Dispose()
        {
            CoreUtils.Destroy(_material);
            _material = null;
        }
    }
}
