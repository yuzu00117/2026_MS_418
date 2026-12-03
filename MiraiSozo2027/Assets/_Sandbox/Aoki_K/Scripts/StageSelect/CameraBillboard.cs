using UnityEngine;

namespace Aura.StageSelect
{
    /// <summary>
    /// ビルボード表現用の補助コンポーネント。指定カメラ（未設定時はメインカメラ）の方向を向く。
    /// </summary>
    public class CameraBillboard : MonoBehaviour
    {
        [Tooltip("正対対象のカメラ（未指定時は Camera.main を Start でキャッシュ）")]
        [SerializeField] private Camera _targetCamera;

        [Tooltip("true の場合はY軸回転のみ行い、垂直に立った状態を保つ")]
        [SerializeField] private bool _lockYAxisOnly = false;

        private Transform _cameraTransform;

        private void Start()
        {
            Camera cam = _targetCamera != null ? _targetCamera : Camera.main;
            if (cam != null)
            {
                _cameraTransform = cam.transform;
            }
        }

        private void LateUpdate()
        {
            if (_cameraTransform == null) return;

            if (_lockYAxisOnly)
            {
                Vector3 forward = _cameraTransform.forward;
                forward.y = 0f;
                if (forward.sqrMagnitude > 0.0001f)
                {
                    transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
                }
            }
            else
            {
                transform.rotation = _cameraTransform.rotation;
            }
        }
    }
}
