// 念力（Phononkinesis）を使っている間、掴める物を状態ごとの色で強調表示する。
// 描き方はエコーの輪郭線と同じ（画面上でマスクを作り、フチを輪郭線、内側を薄い塗りつぶしにする）。
// Renderer の設定（Universal Renderer Data）には何も足さなくてよい。カメラが描く直前にパスを差し込む。
using System.Collections.Generic;
using Aura.Echolocation;
using Aura.Inspector;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Serialization;

namespace Aura.Kinesis
{
    [DisallowMultipleComponent]
    public class PhononkinesisHighlighter : MonoBehaviour
    {
        // 状態の番号。シェーダーの色の並びと同じ（0 は「何も無い」に使うので 1 から）。
        private const int NearbyState = 1;
        private const int AimedState = 2;
        private const int HeldState = 3;
        // Resources に置いたシェーダーの名前。
        private const string ShaderResourceName = "PhononkinesisHighlight";
        // マスクに書ける対象の番号は 1～255。
        private const int MaxObjectId = 255;

        [Header("色（状態ごと）")]
        [InspectorLabel("① ビームが当たっていない物の色")]
        [Tooltip("ビームを出している間、周りにある掴める物に付ける色。アルファで全体の濃さが決まる。")]
        [SerializeField] private Color _nearbyColor = new Color(0.3f, 0.85f, 1f, 0.5f);
        [InspectorLabel("② ビームが当たっている物の色")]
        [Tooltip("ビームが当たっていて、今ボタンを押せば掴める物に付ける色。")]
        [SerializeField] private Color _aimedColor = new Color(0.6f, 1f, 1f, 1f);
        [InspectorLabel("③ 掴んでいる物の色")]
        [Tooltip("掴んで運んでいる物に付ける色。")]
        [SerializeField] private Color _heldColor = new Color(1f, 0.6f, 0f, 1f);

        [Header("① の範囲")]
        [InspectorLabel("周りを強調する範囲（メートル）")]
        [Tooltip("プレイヤーからこの距離以内にある掴める物に①の色を付ける。0 にすると①は出さない。")]
        [SerializeField, Min(0)] private float _nearbyRadius = 15f;
        [InspectorLabel("掴んでいる間も①を出す")]
        [Tooltip("オンにすると、物を掴んでいる間も周りの掴める物に①の色を付ける。")]
        [SerializeField, FormerlySerializedAs("_showNearbyWhileHolding")]
        private bool _canShowNearbyWhileHolding;

        [Header("見た目")]
        [InspectorLabel("輪郭の太さ（中心までの割合）")]
        [Tooltip("輪郭線の太さを、物のフチから中心までの距離に対する割合で決める。0.1 なら中心までの 1 割の太さ。物の内側に描く。物が画面に大きく映るほど太くなる。")]
        [SerializeField, Range(0, 1)] private float _outlineRatio = 0.08f;
        [InspectorLabel("輪郭の最小の太さ（ピクセル）")]
        [Tooltip("遠くの物が小さく映っても、輪郭線がこれより細くならないようにする。")]
        [SerializeField, Range(0, 8)] private float _minOutlineWidth = 1.5f;
        [InspectorLabel("塗りつぶしの濃さ")]
        [Tooltip("輪郭線の濃さを 1 としたときの、物全体の塗りつぶしの濃さ。0 にすると輪郭線だけになる。")]
        [SerializeField, Range(0, 1)] private float _fillOpacity = 0.25f;
        [InspectorLabel("内側へのグラデーションの幅（中心までの割合）")]
        [Tooltip("輪郭線から内側へ向かって、輪郭線の濃さから塗りつぶしの濃さまでだんだん薄くしていく幅を、フチから中心までの距離に対する割合で決める。1 なら中心でちょうど塗りつぶしの濃さになる。0 にするとグラデーション無し。")]
        [SerializeField, Range(0, 1)] private float _gradientRatio = 0.6f;

        [Header("うねうねした模様")]
        [InspectorLabel("模様を出す")]
        [Tooltip("オンにすると、強調している物の表面に、ゆっくり動くうねうねした線の模様を出す。")]
        [SerializeField] private bool _hasPattern = true;
        [InspectorLabel("模様の濃さ")]
        [Tooltip("模様の線を、塗りつぶしにどれだけ足すか。")]
        [SerializeField, Range(0, 1)] private float _patternOpacity = 0.5f;
        [InspectorLabel("模様の細かさ")]
        [Tooltip("1 メートルあたりの模様のうねりの数。大きいほど細かい模様になる。")]
        [SerializeField, Range(0.1f, 10f)] private float _patternScale = 1.5f;
        [InspectorLabel("模様の線の太さ（ピクセル）")]
        [Tooltip("画面上での模様の線の太さ。距離によらずほぼ同じ太さになる。")]
        [SerializeField, Range(0.5f, 8f)] private float _patternThickness = 1.5f;
        [InspectorLabel("模様の動く速さ")]
        [Tooltip("模様がうねって動く速さ。0 にすると止まる。")]
        [SerializeField, Range(0, 2)] private float _patternSpeed = 0.3f;
        [InspectorLabel("線の太さのばらつき")]
        [Tooltip("場所ごとに線の太さをどれだけ変えるか。0 で全部同じ太さ、1 で細くかすれる所から倍の太さまで混ざる。")]
        [SerializeField, Range(0, 1)] private float _patternThicknessVariation = 0.8f;
        [InspectorLabel("線の濃さのばらつき")]
        [Tooltip("場所ごとに線の濃さをどれだけ変えるか。0 で全部同じ濃さ、1 でほとんど消える所も混ざる。")]
        [SerializeField, Range(0, 1)] private float _patternOpacityVariation = 0.7f;
        [InspectorLabel("波っぽさ")]
        [Tooltip("線を横に長く伸ばし、上下にうねらせて横へ流す強さ。0 で向きの決まっていないうねうね、1 で水面の波のような模様になる。")]
        [SerializeField, Range(0, 1)] private float _patternWave = 0.7f;
        [InspectorLabel("線のぼかし幅（ピクセル）")]
        [Tooltip("模様の線から外側へ向かって、だんだん薄くしていく幅。0 にするとぼかし無し（線だけがくっきり出る）。")]
        [SerializeField, Range(0, 16)] private float _patternGlowWidth = 5f;

        [Header("隠れた部分")]
        [InspectorLabel("壁越しに見せる")]
        [Tooltip("オンにすると、壁などの後ろに隠れている部分にも強調表示を出す。")]
        [SerializeField] private bool _isThroughWalls;

        private Phononkinesis _kinesis;
        private NewPhononkinesis _newKinesis;
        private Material _material;
        private PhononkinesisHighlightPass _pass;
        private readonly List<PhononkinesisHighlightItem> _items = new List<PhononkinesisHighlightItem>();
        // 対象ごとの、形を持つ Renderer とそのサブメッシュ数。毎フレーム GetComponent しないよう、最初に一度だけ集めて覚えておく。
        // （Id と範囲は使わず、Renderer と SubMeshCount だけを入れておく）
        private readonly Dictionary<PhononkinesisTarget, PhononkinesisHighlightItem[]> _renderers = new Dictionary<PhononkinesisTarget, PhononkinesisHighlightItem[]>();
        // 対象ごとのエコーの EchoTarget（無ければ null）。毎フレーム探し直さないよう覚えておく。
        private readonly Dictionary<PhononkinesisTarget, EchoTarget> _echoTargets = new Dictionary<PhononkinesisTarget, EchoTarget>();
        private readonly List<PhononkinesisTarget> _staleTargets = new List<PhononkinesisTarget>();
        private readonly Vector4[] _colors = new Vector4[4];
        private int _nextObjectId;

        public Color NearbyColor { get => _nearbyColor; set => _nearbyColor = value; }
        public Color AimedColor { get => _aimedColor; set => _aimedColor = value; }
        public Color HeldColor { get => _heldColor; set => _heldColor = value; }
        public float NearbyRadius { get => _nearbyRadius; set => _nearbyRadius = Mathf.Max(0, value); }
        public bool IsThroughWalls { get => _isThroughWalls; set => _isThroughWalls = value; }
        public bool HasPattern { get => _hasPattern; set => _hasPattern = value; }

        private void Awake()
        {
            _kinesis = GetComponent<Phononkinesis>();
            _newKinesis = GetComponent<NewPhononkinesis>();
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            _items.Clear();
        }

        private void OnDestroy()
        {
            CoreUtils.Destroy(_material);
            _material = null;
            _pass = null;
        }

        // 物の移動（念力の物理追従）が終わった後の位置で範囲を判定する。
        private void LateUpdate()
        {
            CollectItems();
        }

        private void CollectItems()
        {
            _items.Clear();
            _nextObjectId = 0;

            PhononkinesisTarget held;
            PhononkinesisTarget aimed;
            if (_newKinesis != null)
            {
                held = _newKinesis.HeldTarget;
                aimed = _newKinesis.Candidate;
                if (held == null && aimed == null) return;
            }
            else
            {
                if (_kinesis == null || !_kinesis.IsActive) return;
                held = _kinesis.CurrentState == Phononkinesis.State.Holding ? _kinesis.HeldTarget : null;
                aimed = _kinesis.CurrentState == Phononkinesis.State.Searching ? _kinesis.CurrentTarget : null;
            }

            if (held != null) AddTarget(held, HeldState);
            if (aimed != null) AddTarget(aimed, AimedState);

            // 新版は候補を常に探しているので、周囲の物まで光り続けないよう掴んでいる間だけ見せる
            bool canShowNearby = _nearbyRadius > 0
                && (held != null ? _canShowNearbyWhileHolding : _newKinesis == null);
            if (canShowNearby)
            {
                Vector3 center = transform.position;
                float radiusSq = _nearbyRadius * _nearbyRadius;
                foreach (var target in PhononkinesisTarget.ActiveTargets)
                {
                    if (target == held || target == aimed || !target.CanBeGrabbed) continue;
                    PhononkinesisHighlightItem[] renderers = GetRenderers(target);
                    if (!TryGetBounds(renderers, out Bounds bounds)) continue;
                    // 大きな物でも端が範囲に入れば出すよう、中心ではなく一番近い面までの距離で比べる。
                    if (bounds.SqrDistance(center) > radiusSq) continue;
                    AddTarget(target, NearbyState);
                }
            }
            PruneRendererCache();
        }

        private void AddTarget(PhononkinesisTarget target, int state)
        {
            // エコーで透明になっている物を光らせると、隠れている場所が分かってしまうため出さない。
            if (IsHiddenByEcho(target)) return;
            if (_nextObjectId >= MaxObjectId) return;
            _nextObjectId++;
            var id = new Vector4(_nextObjectId / 255f, state / 255f, 0, 0);
            PhononkinesisHighlightItem[] renderers = GetRenderers(target);
            // 輪郭の太さを物の大きさで決めるため、物全体の範囲を一緒に渡す。
            if (!TryGetBounds(renderers, out Bounds bounds)) return;
            foreach (var cached in renderers)
            {
                if (!IsDrawable(cached.Renderer)) continue;
                var item = cached;
                item.Id = id;
                item.TargetBounds = bounds;
                _items.Add(item);
            }
        }

        // エコーの専用タグで「通常の描画を隠す」物は、実体化するまで（透明・照射中の間）隠れているとみなす。
        // 隠さないタグの物や、EchoTarget の無い物・止めてある物は、いつも見えている（EchoTarget の State は常に実体化になる）。
        private bool IsHiddenByEcho(PhononkinesisTarget target)
        {
            if (!_echoTargets.TryGetValue(target, out var echoTarget))
            {
                echoTarget = target.GetComponentInParent<EchoTarget>(true);
                _echoTargets[target] = echoTarget;
            }
            return echoTarget && echoTarget.isActiveAndEnabled && echoTarget.State != EchoMaterializationState.Materialized;
        }

        private PhononkinesisHighlightItem[] GetRenderers(PhononkinesisTarget target)
        {
            if (_renderers.TryGetValue(target, out var cached)) return cached;
            var found = new List<PhononkinesisHighlightItem>();
            foreach (var renderer in target.GetComponentsInChildren<Renderer>(true))
            {
                // 形の無い線・パーティクルなどは輪郭にならないので、メッシュを持つものだけを使う。
                int subMeshCount = GetSubMeshCount(renderer);
                if (subMeshCount > 0) found.Add(new PhononkinesisHighlightItem { Renderer = renderer, SubMeshCount = subMeshCount });
            }
            var result = found.ToArray();
            _renderers[target] = result;
            return result;
        }

        private static bool IsDrawable(Renderer renderer)
        {
            return renderer && renderer.enabled && renderer.gameObject.activeInHierarchy;
        }

        private static int GetSubMeshCount(Renderer renderer)
        {
            switch (renderer)
            {
                case SkinnedMeshRenderer skinned:
                    return skinned.sharedMesh ? skinned.sharedMesh.subMeshCount : 0;
                case MeshRenderer:
                    var filter = renderer.GetComponent<MeshFilter>();
                    return filter && filter.sharedMesh ? filter.sharedMesh.subMeshCount : 0;
                default:
                    return 0;
            }
        }

        private static bool TryGetBounds(PhononkinesisHighlightItem[] renderers, out Bounds bounds)
        {
            bounds = default;
            bool hasBounds = false;
            foreach (var cached in renderers)
            {
                var renderer = cached.Renderer;
                if (!IsDrawable(renderer)) continue;
                if (hasBounds) bounds.Encapsulate(renderer.bounds);
                else { bounds = renderer.bounds; hasBounds = true; }
            }
            return hasBounds;
        }

        // 消えた対象の分を捨てる。
        private void PruneRendererCache()
        {
            _staleTargets.Clear();
            foreach (var target in _renderers.Keys)
                if (!target || !target.isActiveAndEnabled) _staleTargets.Add(target);
            foreach (var target in _staleTargets) _renderers.Remove(target);
            _staleTargets.Clear();
            foreach (var target in _echoTargets.Keys)
                if (!target || !target.isActiveAndEnabled) _staleTargets.Add(target);
            foreach (var target in _staleTargets) _echoTargets.Remove(target);
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (_items.Count == 0) return;
            // ゲームの画面にだけ出す（Scene ビューや反射用のカメラには出さない）。
            if (camera.cameraType != CameraType.Game) return;
            if (!camera.TryGetComponent(out UniversalAdditionalCameraData cameraData)) return;
            if (cameraData.renderType != CameraRenderType.Base) return;
            var renderer = cameraData.scriptableRenderer;
            if (renderer == null || !EnsurePass()) return;

            _colors[NearbyState] = _nearbyColor;
            _colors[AimedState] = _aimedColor;
            _colors[HeldState] = _heldColor;
            _pass.Setup(camera, _items, new PhononkinesisHighlightStyle
            {
                Colors = _colors,
                OutlineRatio = _outlineRatio,
                MinOutlineWidth = _minOutlineWidth,
                FillOpacity = _fillOpacity,
                IsThroughWalls = _isThroughWalls,
                GradientRatio = _gradientRatio,
                HasPattern = _hasPattern,
                PatternScale = _patternScale,
                PatternSpeed = _patternSpeed,
                PatternThickness = _patternThickness,
                PatternOpacity = _patternOpacity,
                PatternThicknessVariation = _patternThicknessVariation,
                PatternOpacityVariation = _patternOpacityVariation,
                PatternWave = _patternWave,
                PatternGlowWidth = _patternGlowWidth,
            });
            renderer.EnqueuePass(_pass);
        }

        private bool EnsurePass()
        {
            if (_pass != null) return true;
            var shader = Resources.Load<Shader>(ShaderResourceName);
            if (!shader)
            {
                Debug.LogError($"[PhononkinesisHighlighter] Resources/{ShaderResourceName} のシェーダーが見つかりません。", this);
                enabled = false;
                return false;
            }
            _material = CoreUtils.CreateEngineMaterial(shader);
            _pass = new PhononkinesisHighlightPass(_material);
            return true;
        }
    }
}
