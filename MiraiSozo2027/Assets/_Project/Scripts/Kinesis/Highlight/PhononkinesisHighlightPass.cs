// 念力の強調表示を描く Render Graph のパス。エコーの輪郭線と同じく、マスクを作ってからフチと内側を塗る。
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Aura.Kinesis
{
    /// <summary>強調表示する 1 つの Renderer。</summary>
    internal struct PhononkinesisHighlightItem
    {
        public Renderer Renderer;
        public int SubMeshCount;
        /// <summary>x: 対象の番号、y: 状態の番号（どちらもシェーダーに渡すため /255 済み）。</summary>
        public Vector4 Id;
        /// <summary>対象全体（この Renderer を含む物すべて）のワールドでの範囲。</summary>
        public Bounds TargetBounds;
        /// <summary>対象全体が画面に映る大きさ（ビューポート単位の幅と高さ）。カメラごとに求める。</summary>
        public Vector2 ViewportSize;
    }

    /// <summary>強調表示の描き方の設定。</summary>
    internal struct PhononkinesisHighlightStyle
    {
        /// <summary>状態の番号ごとの色。0 は使わない。</summary>
        public Vector4[] Colors;
        /// <summary>輪郭線の太さ（フチから物の中心までの距離に対する割合）。</summary>
        public float OutlineRatio;
        /// <summary>輪郭線の最小の太さ（ピクセル）。遠くの小さな物でも輪郭が消えないようにする。</summary>
        public float MinOutlineWidth;
        public float FillOpacity;
        public bool IsThroughWalls;
        /// <summary>輪郭線から内側へ、だんだん薄くしていく幅（フチから物の中心までの距離に対する割合）。0 で無し。</summary>
        public float GradientRatio;
        public bool HasPattern;
        public float PatternScale;
        public float PatternSpeed;
        public float PatternThickness;
        public float PatternOpacity;
        /// <summary>模様の線の太さのばらつき（0～1）。</summary>
        public float PatternThicknessVariation;
        /// <summary>模様の線の濃さのばらつき（0～1）。</summary>
        public float PatternOpacityVariation;
        /// <summary>模様の波っぽさ（0～1）。</summary>
        public float PatternWave;
        /// <summary>模様の線から外側へ薄くしていく幅（ピクセル）。0 でぼかし無し。</summary>
        public float PatternGlowWidth;
    }

    internal sealed class PhononkinesisHighlightPass : ScriptableRenderPass
    {
        private const int MaskPass = 0;
        private const int CompositePass = 1;
        private static readonly int IdId = Shader.PropertyToID("_KinesisHighlightId");
        private static readonly int OcclusionId = Shader.PropertyToID("_KinesisHighlightOcclusion");
        private static readonly int ColorsId = Shader.PropertyToID("_KinesisHighlightColors");
        private static readonly int ParamsId = Shader.PropertyToID("_KinesisHighlightParams");
        private static readonly int Params2Id = Shader.PropertyToID("_KinesisHighlightParams2");
        private static readonly int PatternId = Shader.PropertyToID("_KinesisHighlightPattern");
        private static readonly int Pattern2Id = Shader.PropertyToID("_KinesisHighlightPattern2");
        private static readonly Vector4 IdentityScaleBias = new Vector4(1, 1, 0, 0);

        private readonly Material _material;
        private readonly List<PhononkinesisHighlightItem> _items = new List<PhononkinesisHighlightItem>();
        private readonly Vector4[] _colors = new Vector4[4];
        private PhononkinesisHighlightStyle _style;

        sealed class MaskData
        {
            public List<PhononkinesisHighlightItem> Items;
            public Material Material;
            public bool IsThroughWalls;
            public Vector4 Pattern;
            public Vector4 Pattern2;
            public Vector2 TargetSize;
        }

        sealed class CompositeData
        {
            public TextureHandle Mask;
            public Material Material;
            public Vector4[] Colors;
            public Vector4 Params;
            public Vector4 Params2;
        }

        public PhononkinesisHighlightPass(Material material)
        {
            _material = material;
            // エコーの表示と同じく、ポストエフェクトの前に描く（ブルームで輪郭がほのかに光る）。
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
        }

        /// <summary>このフレームに描く対象と設定を受け取る。</summary>
        public void Setup(Camera camera, IReadOnlyList<PhononkinesisHighlightItem> items, PhononkinesisHighlightStyle style)
        {
            _items.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                item.ViewportSize = GetViewportSize(camera, item.TargetBounds);
                _items.Add(item);
            }
            _style = style;
            bool isLinear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            for (int i = 0; i < _colors.Length; i++)
            {
                Color color = i < style.Colors.Length ? (Color)style.Colors[i] : Color.clear;
                // 事前乗算で重ねるため、リニア空間では色をリニアに直して渡す（アルファはそのまま）。
                _colors[i] = isLinear ? (Vector4)color.linear : (Vector4)color;
            }
            // 壁越しにしないときは、カメラの深度画像で隠れているかを調べる。
            ConfigureInput(style.IsThroughWalls ? ScriptableRenderPassInput.None : ScriptableRenderPassInput.Depth);
        }

        // 範囲の 8 つの角を画面に写し、画面上での幅と高さを求める。
        // カメラの後ろに回り込む角があるときは、画面いっぱいに映っているとみなす。
        private static Vector2 GetViewportSize(Camera camera, Bounds bounds)
        {
            Vector3 min = bounds.min, max = bounds.max;
            Vector2 low = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 high = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
                Vector3 viewport = camera.WorldToViewportPoint(corner);
                if (viewport.z <= camera.nearClipPlane) return Vector2.one;
                low = Vector2.Min(low, viewport);
                high = Vector2.Max(high, viewport);
            }
            // 画面の外にはみ出した分は、見えている大きさに含めない。
            low = Vector2.Max(low, Vector2.zero);
            high = Vector2.Min(high, Vector2.one);
            return Vector2.Max(high - low, Vector2.zero);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            if (_items.Count == 0 || !_material) return;
            var resources = frameData.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer) return;

            var desc = graph.GetTextureDesc(resources.activeColorTexture);
            desc.name = "Phononkinesis highlight mask";
            // R: 対象の番号、G: 状態の番号、B: 模様の濃さ、A: 物のフチから中心までの距離（ピクセル）。
            desc.colorFormat = GraphicsFormat.R16G16B16A16_SFloat;
            desc.depthBufferBits = DepthBits.None;
            desc.msaaSamples = MSAASamples.None;
            desc.filterMode = FilterMode.Point;
            desc.clearBuffer = true;
            desc.clearColor = Color.clear;
            var mask = graph.CreateTexture(desc);

            var depthDesc = desc;
            depthDesc.name = "Phononkinesis highlight mask depth";
            depthDesc.colorFormat = GraphicsFormat.None;
            depthDesc.depthBufferBits = DepthBits.Depth32;
            var maskDepth = graph.CreateTexture(depthDesc);

            using (var builder = graph.AddRasterRenderPass<MaskData>("Phononkinesis.HighlightMask", out var data))
            {
                data.Items = _items;
                data.Material = _material;
                data.IsThroughWalls = _style.IsThroughWalls;
                data.Pattern = new Vector4(_style.HasPattern ? 1 : 0, _style.PatternScale, _style.PatternSpeed, _style.PatternThickness);
                data.Pattern2 = new Vector4(_style.PatternThicknessVariation, _style.PatternOpacityVariation, _style.PatternWave, _style.PatternGlowWidth);
                data.TargetSize = new Vector2(desc.width, desc.height);
                if (!_style.IsThroughWalls && resources.cameraDepthTexture.IsValid())
                    builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);
                builder.SetRenderAttachment(mask, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(maskDepth, AccessFlags.Write);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc((MaskData passData, RasterGraphContext ctx) =>
                {
                    ctx.cmd.SetGlobalFloat(OcclusionId, passData.IsThroughWalls ? 0 : 1);
                    ctx.cmd.SetGlobalVector(PatternId, passData.Pattern);
                    ctx.cmd.SetGlobalVector(Pattern2Id, passData.Pattern2);
                    foreach (var item in passData.Items)
                    {
                        if (!item.Renderer) continue;
                        // 画面に映る幅と高さの短い方の半分を、フチから中心までの距離とする。
                        var id = item.Id;
                        id.z = 0.5f * Mathf.Min(item.ViewportSize.x * passData.TargetSize.x, item.ViewportSize.y * passData.TargetSize.y);
                        ctx.cmd.SetGlobalVector(IdId, id);
                        for (int subMesh = 0; subMesh < item.SubMeshCount; subMesh++)
                            ctx.cmd.DrawRenderer(item.Renderer, passData.Material, subMesh, MaskPass);
                    }
                });
            }

            using (var builder = graph.AddRasterRenderPass<CompositeData>("Phononkinesis.HighlightComposite", out var data))
            {
                data.Mask = mask;
                data.Material = _material;
                data.Colors = _colors;
                data.Params = new Vector4(_style.OutlineRatio, _style.FillOpacity, 1f / desc.width, 1f / desc.height);
                data.Params2 = new Vector4(_style.GradientRatio, _style.HasPattern ? _style.PatternOpacity : 0, _style.MinOutlineWidth, 0);
                builder.UseTexture(mask, AccessFlags.Read);
                builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc((CompositeData passData, RasterGraphContext ctx) =>
                {
                    ctx.cmd.SetGlobalVectorArray(ColorsId, passData.Colors);
                    ctx.cmd.SetGlobalVector(ParamsId, passData.Params);
                    ctx.cmd.SetGlobalVector(Params2Id, passData.Params2);
                    Blitter.BlitTexture(ctx.cmd, passData.Mask, IdentityScaleBias, passData.Material, CompositePass);
                });
            }
        }
    }
}
