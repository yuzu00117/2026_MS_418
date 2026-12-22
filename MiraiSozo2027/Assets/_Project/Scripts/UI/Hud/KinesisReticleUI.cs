using Aura.Entities;
using Aura.Kinesis;
using UnityEngine;
using UnityEngine.UI;

namespace Aura.UI.Hud
{
    /// <summary>
    /// 念力用の丸いカーソル。念力を使っている間（対象を探している間と、掴んでいる間）だけ出す。
    /// 出す位置（画面の中央／念力が狙っている位置）は Inspector で選べる。
    /// この部品はカーソルの画像そのもの（RectTransform）に付け、Canvas は Screen Space - Overlay を前提にする
    /// </summary>
    [RequireComponent(typeof(RectTransform), typeof(CanvasGroup))]
    [DefaultExecutionOrder(1000)] // カメラが動き終わった後（LateUpdate の後の方）で位置を合わせる
    public class KinesisReticleUI : PlayerHudElement
    {
        /// <summary>カーソルを出す位置</summary>
        public enum PositionMode
        {
            [InspectorName("画面の中央に固定")]
            ScreenCenter,
            [InspectorName("念力の狙っている位置")]
            AimPoint,
        }

        /// <summary>掴んでいる間のカーソルの見せ方（デザイナーのエフェクトに重ならないようにする）</summary>
        public enum HoldingLook
        {
            [InspectorName("① 消す")]
            Hide,
            [InspectorName("② 小さくする")]
            Shrink,
            [InspectorName("③ 薄くする")]
            Fade,
            [InspectorName("④ 小さくして薄くする（②と③）")]
            ShrinkAndFade,
        }

        /// <summary>念力のカーソルの色（紫）。HUD を作るエディターのメニューもこの色を使う</summary>
        public static readonly Color DefaultColor = new Color(0.7f, 0.4f, 1f, 1f);

        [Header("見た目（デザイナー差し替え用）")]
        [Tooltip("色を変えるカーソルの画像。空ならこの GameObject の Image")]
        [SerializeField] private Image _image;

        [Tooltip("掴める物を狙っていないときの色")]
        [SerializeField] private Color _searchingColor = DefaultColor;

        [Tooltip("掴める物を狙っているとき・掴んでいるときの色")]
        [SerializeField] private Color _targetingColor = DefaultColor;

        [Header("位置")]
        [Tooltip("カーソルを出す位置。「念力の狙っている位置」なら、掴んでいる間は掴んでいる物に付いていく")]
        [SerializeField] private PositionMode _positionMode = PositionMode.AimPoint;

        [Tooltip("位置を追いかける速さ。大きいほどすぐ付いてくる。0 ならすぐ合わせる")]
        [SerializeField, Min(0f)] private float _followSharpness = 25f;

        [Header("出し方")]
        [Tooltip("オンにすると、掴める物を狙っていないときは薄くする")]
        [SerializeField] private bool _isFadingWhenNoTarget = true;

        [Tooltip("掴める物を狙っていないときの濃さ")]
        [SerializeField, Range(0f, 1f)] private float _noTargetAlpha = 0.4f;

        [Tooltip("出る・消えるときの速さ。大きいほど速い。0 ならすぐ切り替える")]
        [SerializeField, Min(0f)] private float _fadeSharpness = 18f;

        [Header("掴んでいる間")]
        [Tooltip("掴んでいる間のカーソルの見せ方")]
        [SerializeField] private HoldingLook _holdingLook = HoldingLook.Hide;

        [Tooltip("「小さくする」ときの大きさ（いつもの大きさに対する割合。0.5 なら半径が半分）")]
        [SerializeField, Range(0.05f, 1f)] private float _holdingScale = 0.5f;

        [Tooltip("「薄くする」ときの濃さ")]
        [SerializeField, Range(0f, 1f)] private float _holdingAlpha = 0.3f;

        [Tooltip("大きさが変わるときの速さ。大きいほど速い。0 ならすぐ切り替える")]
        [SerializeField, Min(0f)] private float _scaleSharpness = 18f;

        [Tooltip("位置の計算に使うカメラ。空なら MainCamera")]
        [SerializeField] private Camera _camera;

        private Camera _activeCamera;

        private RectTransform _rect;
        private CanvasGroup _canvasGroup;
        private Canvas _rootCanvas;
        private RectTransform _parentRect;
        private Phononkinesis _kinesis;
        private NewPhononkinesis _newKinesis;
        private bool _isFirstPlacement = true;
        private Vector3 _baseScale = Vector3.one;

        private void Awake()
        {
            _rect = (RectTransform)transform;
            _canvasGroup = GetComponent<CanvasGroup>();
            // 当たり判定のない飾りなので、クリックなどを受け取らせない
            _canvasGroup.blocksRaycasts = false;
            _canvasGroup.interactable = false;
            _canvasGroup.alpha = 0f;
            if (_image == null)
            {
                _image = GetComponent<Image>();
            }
            _parentRect = _rect.parent as RectTransform;
            // 置いたときの大きさを「いつもの大きさ」にする
            _baseScale = _rect.localScale;
            Canvas canvas = GetComponentInParent<Canvas>();
            _rootCanvas = canvas != null ? canvas.rootCanvas : null;
            ResolveCamera();
        }

        protected override void BindPlayer(Player player)
        {
            _kinesis = player.GetComponentInChildren<Phononkinesis>();
            _newKinesis = player.GetComponentInChildren<NewPhononkinesis>();
            // プレイヤーが出直すとカメラも作り直されることがあるので、ここで探し直す
            ResolveCamera();
            _isFirstPlacement = true;
        }

        protected override void UnbindPlayer(Player player)
        {
            _kinesis = null;
            _newKinesis = null;
        }

        private void LateUpdate()
        {
            bool isUsingNew = _newKinesis != null;
            if (!isUsingNew && _kinesis == null)
            {
                _canvasGroup.alpha = 0f;
                return;
            }

            // 新版には構えている状態が無いので、掴んでいる間だけ「使用中」とする
            bool isActive = isUsingNew ? _newKinesis.IsHolding : _kinesis.IsActive;
            // 使い始めた瞬間は、前に消えた場所から動いてこないようにすぐ合わせる
            if (!isActive)
            {
                _isFirstPlacement = true;
            }

            bool isHolding = isUsingNew ? isActive : _kinesis.CurrentState == Phononkinesis.State.Holding;
            bool hasTarget = isHolding || (!isUsingNew && _kinesis.HasTarget);
            if (_image != null)
            {
                _image.color = hasTarget ? _targetingColor : _searchingColor;
            }

            bool isOnScreen = isActive && _activeCamera != null
                && UpdatePlacement(_activeCamera, isUsingNew ? _newKinesis.AimPoint : _kinesis.AimPoint);

            float targetAlpha = isOnScreen ? 1f : 0f;
            if (_isFadingWhenNoTarget && !hasTarget)
            {
                targetAlpha *= _noTargetAlpha;
            }
            if (isHolding)
            {
                targetAlpha *= GetHoldingAlpha();
            }
            float rate = _fadeSharpness <= 0f ? 1f : 1f - Mathf.Exp(-_fadeSharpness * Time.unscaledDeltaTime);
            _canvasGroup.alpha = Mathf.Lerp(_canvasGroup.alpha, targetAlpha, rate);

            // 使い始めた瞬間は、前の大きさから変わっていかないようにすぐ合わせる
            float targetScale = isActive && isHolding ? GetHoldingScale() : 1f;
            Vector3 scale = _baseScale * targetScale;
            float scaleRate = _scaleSharpness <= 0f || _isFirstPlacement || !isActive
                ? 1f
                : 1f - Mathf.Exp(-_scaleSharpness * Time.unscaledDeltaTime);
            _rect.localScale = Vector3.Lerp(_rect.localScale, scale, scaleRate);
        }

        // 掴んでいる間の濃さ（いつもの濃さに掛ける）
        private float GetHoldingAlpha()
        {
            switch (_holdingLook)
            {
                case HoldingLook.Hide:
                    return 0f;
                case HoldingLook.Fade:
                case HoldingLook.ShrinkAndFade:
                    return _holdingAlpha;
                default:
                    return 1f;
            }
        }

        // 掴んでいる間の大きさ（いつもの大きさに対する割合）
        private float GetHoldingScale()
        {
            return _holdingLook == HoldingLook.Shrink || _holdingLook == HoldingLook.ShrinkAndFade ? _holdingScale : 1f;
        }

        // Camera.main は毎フレーム呼ぶと探す分の負担がかかるので、Awake とプレイヤーが決まったときにだけ探して覚えておく
        private void ResolveCamera()
        {
            _activeCamera = _camera != null ? _camera : Camera.main;
        }

        // 位置を合わせる。狙う先がカメラの後ろなどで画面に出せないときは false
        private bool UpdatePlacement(Camera cam, Vector3 aimPoint)
        {
            Vector2 targetScreen;
            if (_positionMode == PositionMode.ScreenCenter)
            {
                targetScreen = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            }
            else
            {
                Vector3 screenPoint = cam.WorldToScreenPoint(aimPoint);
                if (screenPoint.z <= 0f)
                {
                    return false;
                }
                targetScreen = new Vector2(screenPoint.x, screenPoint.y);
            }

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
            return true;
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
