using UnityEngine;

namespace Aura.StageSelect
{
    /// <summary>
    /// ステージセレクト画面のカメラ制御。
    /// 俯瞰視点（Overview）と、選択したステージノードへの寄り視点（Focused）を滑らかに補間する。
    /// </summary>
    public class StageSelectCamera : MonoBehaviour
    {
        [Header("Camera Anchors")]
        [Tooltip("俯瞰視点のカメラ位置・回転（未指定時は起動時の自身の位置・回転を使用）")]
        [SerializeField] private Transform _overviewAnchor;

        [Header("Default Focus Offset (ノードに個別アンカーが無い場合に使用)")]
        [Tooltip("ノード中心からカメラまでのデフォルト相対オフセット")]
        [SerializeField] private Vector3 _defaultFocusOffset = new Vector3(0f, 3.5f, -5.5f);

        [Tooltip("カメラが注視するノード中心からのオフセット")]
        [SerializeField] private Vector3 _defaultLookAtOffset = new Vector3(0f, 0.5f, 0f);

        [Header("Smoothing")]
        [Tooltip("位置補間の到達おおよそ時間（秒）")]
        [SerializeField, Min(0.01f)] private float _positionSmoothTime = 0.28f;

        [Tooltip("回転補間の追従スピード")]
        [SerializeField, Min(0.1f)] private float _rotationSpeed = 8.0f;

        private Vector3 _overviewPosition;
        private Quaternion _overviewRotation;
        private Vector3 _targetPosition;
        private Quaternion _targetRotation;
        private Vector3 _currentVelocity;

        private void Awake()
        {
            if (_overviewAnchor != null)
            {
                _overviewPosition = _overviewAnchor.position;
                _overviewRotation = _overviewAnchor.rotation;
            }
            else
            {
                _overviewPosition = transform.position;
                _overviewRotation = transform.rotation;
            }

            _targetPosition = _overviewPosition;
            _targetRotation = _overviewRotation;
            transform.SetPositionAndRotation(_targetPosition, _targetRotation);
        }

        private void LateUpdate()
        {
            transform.position = Vector3.SmoothDamp(
                transform.position,
                _targetPosition,
                ref _currentVelocity,
                _positionSmoothTime,
                Mathf.Infinity,
                Time.unscaledDeltaTime
            );

            float rotT = 1f - Mathf.Exp(-_rotationSpeed * Time.unscaledDeltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, _targetRotation, rotT);
        }

        /// <summary>俯瞰視点へ戻す</summary>
        public void MoveToOverview()
        {
            if (_overviewAnchor != null)
            {
                _overviewPosition = _overviewAnchor.position;
                _overviewRotation = _overviewAnchor.rotation;
            }
            _targetPosition = _overviewPosition;
            _targetRotation = _overviewRotation;
        }

        /// <summary>指定ステージノードへ寄る</summary>
        public void MoveToNode(StageNode node)
        {
            if (node == null)
            {
                MoveToOverview();
                return;
            }

            if (node.FocusCameraAnchor != null)
            {
                _targetPosition = node.FocusCameraAnchor.position;
                _targetRotation = node.FocusCameraAnchor.rotation;
            }
            else
            {
                Vector3 focusPoint = node.transform.position + _defaultLookAtOffset;
                _targetPosition = node.transform.position + _defaultFocusOffset;
                Vector3 lookDir = focusPoint - _targetPosition;
                if (lookDir.sqrMagnitude > 0.0001f)
                {
                    _targetRotation = Quaternion.LookRotation(lookDir, Vector3.up);
                }
            }
        }
    }
}
