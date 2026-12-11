using MiraiSozo.Options;
using UnityEngine;

namespace Aura.Cameras
{
    /// <summary>
    /// メインカメラの OptionCameraShake を安全に呼び出すユーティリティ。
    /// オプション画面の「カメラ揺れ軽減」を自動反映し、外部カメラ制御（シネマ演出）中は揺れを抑止する。
    /// </summary>
    public static class CameraShakeUtility
    {
        private static Camera _cachedCamera;
        private static OptionCameraShake _cachedShake;
        private static CameraBehavior _cachedCameraBehavior;

        /// <summary>
        /// メインカメラに揺れ演出を再生する。
        /// </summary>
        /// <param name="strength">揺れの強さ（ワールド距離の目安）</param>
        /// <param name="duration">揺れの継続時間（秒）</param>
        public static void Play(float strength, float duration)
        {
            if (strength <= 0f || duration <= 0f) return;

            if (!TryResolveCamera()) return;

            // シネマカメラ演出など外部制御中はカメラ位置の干渉を避けるため揺らさない
            if (_cachedCameraBehavior != null && _cachedCameraBehavior.IsExternalControl) return;

            if (_cachedShake == null)
            {
                if (!_cachedCamera.TryGetComponent(out _cachedShake))
                {
                    _cachedShake = _cachedCamera.gameObject.AddComponent<OptionCameraShake>();
                }
            }

            if (!_cachedShake.isActiveAndEnabled) return;

            _cachedShake.Play(strength, duration);
        }

        private static bool TryResolveCamera()
        {
            if (_cachedCamera != null && _cachedCamera.isActiveAndEnabled)
            {
                return true;
            }

            Camera mainCamera = Camera.main;
            if (mainCamera == null || !mainCamera.isActiveAndEnabled)
            {
                ClearCache();
                return false;
            }

            _cachedCamera = mainCamera;
            _cachedCamera.TryGetComponent(out _cachedCameraBehavior);
            _cachedCamera.TryGetComponent(out _cachedShake);
            return true;
        }

        private static void ClearCache()
        {
            _cachedCamera = null;
            _cachedShake = null;
            _cachedCameraBehavior = null;
        }

        // Domain Reload オフ時に前回の再生参照が残らないよう初期化する
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ClearCache();
        }
    }
}
