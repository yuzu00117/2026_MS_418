using System;
using System.Collections.Generic;
using Aura.Entities;
using Aura.ObjectInfo;
using Aura.PlayerControl;
using Aura.Wave;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace Aura.UI.Hud
{
    /// <summary>
    /// ビーム用の丸いカーソル。今選んでいるビームの種類の色（と画像）で出す。
    /// 出す位置（画面の中央／ビームの当たる位置）と大きさ（決まった大きさ／ビームの当たり判定の太さに合わせる）は Inspector で選べる。
    /// この部品はカーソルの画像そのもの（RectTransform）に付け、Canvas は Screen Space - Overlay を前提にする
    /// </summary>
    [RequireComponent(typeof(RectTransform), typeof(CanvasGroup))]
    [DefaultExecutionOrder(1000)] // カメラが動き終わった後（LateUpdate の後の方）で位置を合わせる
    public class BeamReticleUI : PlayerHudElement
    {
        /// <summary>カーソルを出す位置</summary>
        public enum PositionMode
        {
            [InspectorName("画面の中央に固定")]
            ScreenCenter,
            [InspectorName("ビームの当たる位置")]
            AimPoint,
        }

        /// <summary>カーソルの大きさの決め方</summary>
        public enum SizeMode
        {
            [InspectorName("決まった大きさ（置いたときの大きさ）")]
            Fixed,
            [InspectorName("ビームの判定の半径に合わせる")]
            BeamHitRadius,
            [InspectorName("指定した半径（m）に合わせる")]
            CustomWorldRadius,
        }

        /// <summary>カーソルをいつ出すか</summary>
        public enum VisibilityMode
        {
            [InspectorName("いつも出す")]
            Always,
            [InspectorName("ビームを撃っている間だけ")]
            WhileFiring,
        }

        [Serializable]
        private class KindLook
        {
            [SerializeField, FormerlySerializedAs("Kind")] private WaveKind _kind = WaveKind.Electromagnetic;
            [Tooltip("この種類のときのカーソルの画像。空なら置いた画像のまま")]
            [SerializeField, FormerlySerializedAs("Sprite")] private Sprite _sprite;
            [Tooltip("この種類のときのカーソルの色")]
            [SerializeField, FormerlySerializedAs("Color")] private Color _color = Color.white;

            public WaveKind Kind => _kind;
            public Sprite Sprite => _sprite;
            public Color Color => _color;

            // Inspector の「+」で足すとき用
            public KindLook()
            {
            }

            public KindLook(WaveKind kind, Color color)
            {
                _kind = kind;
                _color = color;
            }
        }

        [Header("見た目（デザイナー差し替え用）")]
        [Tooltip("色と画像を変えるカーソルの画像。空ならこの GameObject の Image")]
        [SerializeField] private Image _image;

        [Tooltip("種類ごとの画像と色")]
        [SerializeField] private List<KindLook> _kindLooks = new List<KindLook>
        {
            new KindLook(WaveKind.Electromagnetic, new Color(1f, 0.85f, 0.2f, 1f)),
            new KindLook(WaveKind.Ultrasound, new Color(0.35f, 0.95f, 0.5f, 1f)),
        };

        [Tooltip("オンにすると、色は「種類ごとの画像と色」ではなく、波の種類のアセット（WaveType）の色を使う（ビームの見た目と必ず同じ色になる）")]
        [SerializeField, FormerlySerializedAs("_useWaveTypeColor")] private bool _isUsingWaveTypeColor = false;

        [Header("位置")]
        [Tooltip("カーソルを出す位置")]
        [SerializeField] private PositionMode _positionMode = PositionMode.AimPoint;

        [Tooltip("位置を追いかける速さ。大きいほどすぐ付いてくる。0 ならすぐ合わせる")]
        [SerializeField, Min(0f)] private float _followSharpness = 25f;

        [Header("大きさ")]
        [Tooltip("カーソルの大きさの決め方。「ビームの判定の半径に合わせる」なら、カーソルの丸の内側に入っている物にビームが当たる")]
        [SerializeField] private SizeMode _sizeMode = SizeMode.Fixed;

        [Tooltip("「指定した半径（m）に合わせる」のときの半径（m）")]
        [SerializeField, Min(0f)] private float _customWorldRadius = 0.5f;

        [Tooltip("画像の大きさに対する、丸の部分の大きさの割合。画像の端に余白があるときに合わせる（1 なら画像の端が丸の端）")]
        [SerializeField, Range(0.1f, 1f)] private float _circleFillRatio = 1f;

        [Tooltip("大きさの下限と上限（Canvas の単位）。近すぎ・遠すぎで極端な大きさにならないようにする")]
        [SerializeField] private Vector2 _sizeLimits = new Vector2(16f, 400f);

        [Header("出し方")]
        [Tooltip("カーソルをいつ出すか")]
        [SerializeField] private VisibilityMode _visibilityMode = VisibilityMode.WhileFiring;

        [Tooltip("オンにすると、届く距離の中で何にも当たらないときは薄くする")]
        [SerializeField, FormerlySerializedAs("_fadeWhenNoHit")] private bool _isFadingWhenNoHit = true;

        [Tooltip("何にも当たらないときの濃さ")]
        [SerializeField, Range(0f, 1f)] private float _noHitAlpha = 0.4f;

        [Tooltip("出る・消えるときの速さ。大きいほど速い。0 ならすぐ切り替える")]
        [SerializeField, Min(0f)] private float _fadeSharpness = 18f;

        [Tooltip("位置と大きさの計算に使うカメラ。空なら MainCamera")]
        [SerializeField] private Camera _camera;

        private Camera _activeCamera;

        private RectTransform _rect;
        private CanvasGroup _canvasGroup;
        private Canvas _rootCanvas;
        private RectTransform _parentRect;
        private Vector2 _fixedSize;
        private Sprite _defaultSprite;
        private WaveEmitter _emitter;
        private PlayerAbilityLock _abilityLock;
        private WaveKind _appliedKind;
        private bool _hasAppliedKind;
        private bool _isFirstPlacement = true;

        private void Awake()
        {
            _rect = (RectTransform)transform;
            _canvasGroup = GetComponent<CanvasGroup>();
            // 当たり判定のない飾りなので、クリックなどを受け取らせない
            _canvasGroup.blocksRaycasts = false;
            _canvasGroup.interactable = false;
            if (_image == null)
            {
                _image = GetComponent<Image>();
            }
            _defaultSprite = _image != null ? _image.sprite : null;
            _fixedSize = _rect.sizeDelta;
            _parentRect = _rect.parent as RectTransform;
            Canvas canvas = GetComponentInParent<Canvas>();
            _rootCanvas = canvas != null ? canvas.rootCanvas : null;
            _canvasGroup.alpha = _visibilityMode == VisibilityMode.Always ? 1f : 0f;
            ResolveCamera();
        }

        protected override void BindPlayer(Player player)
        {
            _emitter = player.GetComponentInChildren<WaveEmitter>();
            _abilityLock = player.GetComponentInChildren<PlayerAbilityLock>();
            // プレイヤーが出直すとカメラも作り直されることがあるので、ここで探し直す
            ResolveCamera();
            _hasAppliedKind = false;
            _isFirstPlacement = true;
        }

        protected override void UnbindPlayer(Player player)
        {
            _emitter = null;
            _abilityLock = null;
        }

        private void LateUpdate()
        {
            if (_emitter == null)
            {
                _canvasGroup.alpha = 0f;
                return;
            }

            ApplyKindLook();

            bool hasHit = _emitter.TryGetAimPoint(out Vector3 aimPoint);
            bool isOnScreen = _activeCamera != null && UpdatePlacement(_activeCamera, aimPoint);

            float targetAlpha = IsShown() && isOnScreen ? 1f : 0f;
            if (_isFadingWhenNoHit && !hasHit)
            {
                targetAlpha *= _noHitAlpha;
            }
            float rate = _fadeSharpness <= 0f ? 1f : 1f - Mathf.Exp(-_fadeSharpness * Time.unscaledDeltaTime);
            _canvasGroup.alpha = Mathf.Lerp(_canvasGroup.alpha, targetAlpha, rate);
        }

        // Camera.main は毎フレーム呼ぶと探す分の負担がかかるので、Awake とプレイヤーが決まったときにだけ探して覚えておく
        private void ResolveCamera()
        {
            _activeCamera = _camera != null ? _camera : Camera.main;
        }

        private bool IsShown()
        {
            if (_visibilityMode == VisibilityMode.Always)
            {
                return true;
            }
            // 撃っている判定は能力の重なりの判定（PlayerAbilityLock）と揃える。無ければ WaveEmitter に直接聞く
            return _abilityLock != null ? _abilityLock.IsInUse(PlayerAbility.Wave) : _emitter.IsFiring;
        }

        // 今のビームの種類に合わせて、画像と色を変える
        private void ApplyKindLook()
        {
            if (_image == null)
            {
                return;
            }
            BeamSourceInfo source = _emitter.CurrentSource;
            if (source == null)
            {
                return;
            }
            WaveKind kind = source.WaveKind;
            if (_hasAppliedKind && kind == _appliedKind && !_isUsingWaveTypeColor)
            {
                return;
            }
            _appliedKind = kind;
            _hasAppliedKind = true;

            KindLook look = FindLook(kind);
            _image.sprite = look != null && look.Sprite != null ? look.Sprite : _defaultSprite;
            Color color = look != null ? look.Color : Color.white;
            if (_isUsingWaveTypeColor && source.WaveType != null)
            {
                color = source.WaveType.Color;
            }
            _image.color = color;
        }

        private KindLook FindLook(WaveKind kind)
        {
            foreach (KindLook look in _kindLooks)
            {
                if (look.Kind == kind)
                {
                    return look;
                }
            }
            return null;
        }

        // 位置と大きさを合わせる。狙う先がカメラの後ろなどで画面に出せないときは false
        private bool UpdatePlacement(Camera cam, Vector3 aimPoint)
        {
            Vector3 screenPoint = cam.WorldToScreenPoint(aimPoint);
            if (screenPoint.z <= 0f)
            {
                return false;
            }

            Vector2 targetScreen = _positionMode == PositionMode.ScreenCenter
                ? new Vector2(Screen.width * 0.5f, Screen.height * 0.5f)
                : new Vector2(screenPoint.x, screenPoint.y);

            if (_parentRect != null
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(_parentRect, targetScreen, GetUiCamera(), out Vector2 localPoint))
            {
                // anchoredPosition はアンカー基準なので、親の中の位置（localPosition）で合わせる
                Vector3 current = _rect.localPosition;
                Vector3 target = new Vector3(localPoint.x, localPoint.y, current.z);
                float rate = _followSharpness <= 0f || _isFirstPlacement ? 1f : 1f - Mathf.Exp(-_followSharpness * Time.unscaledDeltaTime);
                _rect.localPosition = Vector3.Lerp(current, target, rate);
                _isFirstPlacement = false;
            }

            _rect.sizeDelta = GetSize(cam, screenPoint.z);
            return true;
        }

        private Vector2 GetSize(Camera cam, float depth)
        {
            float worldRadius;
            switch (_sizeMode)
            {
                case SizeMode.BeamHitRadius:
                    worldRadius = _emitter.BeamHitRadius;
                    break;
                case SizeMode.CustomWorldRadius:
                    worldRadius = _customWorldRadius;
                    break;
                default:
                    return _fixedSize;
            }

            // 狙う先の奥行きで、半径が画面の何ピクセルになるかを求め、Canvas の単位に直す
            float pixelDiameter;
            if (cam.orthographic)
            {
                pixelDiameter = worldRadius * 2f / (cam.orthographicSize * 2f) * Screen.height;
            }
            else
            {
                float viewHeight = 2f * Mathf.Max(depth, 0.01f) * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                pixelDiameter = worldRadius * 2f / viewHeight * Screen.height;
            }
            float scaleFactor = _rootCanvas != null && _rootCanvas.scaleFactor > 0f ? _rootCanvas.scaleFactor : 1f;
            float size = pixelDiameter / scaleFactor / _circleFillRatio;
            size = Mathf.Clamp(size, _sizeLimits.x, Mathf.Max(_sizeLimits.x, _sizeLimits.y));
            return new Vector2(size, size);
        }

        // Overlay の Canvas ならカメラは要らない。Screen Space - Camera などならその Canvas のカメラを使う
        private Camera GetUiCamera()
        {
            if (_rootCanvas == null || _rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                return null;
            }
            return _rootCanvas.worldCamera;
        }
    }
}
