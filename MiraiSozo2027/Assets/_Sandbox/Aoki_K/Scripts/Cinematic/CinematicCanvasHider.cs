using UnityEngine;

namespace Aura.Cinematic
{
    /// <summary>
    /// 演出カメラ再生中（HideHud が有効な演出中）に、アタッチされた Canvas を自動で一時非表示にするコンポーネント。
    /// プレイ中HUD（PF_UICanvas）は CinematicCameraManager 側でも自動非表示されるが、
    /// 追加のHUDキャンバスを演出中だけ隠したい場合にもこのコンポーネントを付与して利用できる。
    /// </summary>
    [RequireComponent(typeof(Canvas))]
    public class CinematicCanvasHider : MonoBehaviour
    {
        private Canvas _canvas;
        private bool _isHiddenByCinematic;
        private bool _isCanvasEnabledBeforeHide = true;

        private void Awake()
        {
            _canvas = GetComponent<Canvas>();
        }

        private void OnEnable()
        {
            CinematicCameraManager.OnCinematicStarted += HandleCinematicStarted;
            CinematicCameraManager.OnCinematicEnded += HandleCinematicEnded;

            // 生成時点で既にHUD非表示の演出が再生中だった場合にも追従する
            if (CinematicCameraManager.IsAnyCinematicPlaying && CinematicCameraManager.IsHudHiddenByCinematic)
            {
                HideCanvas();
            }
        }

        private void OnDisable()
        {
            CinematicCameraManager.OnCinematicStarted -= HandleCinematicStarted;
            CinematicCameraManager.OnCinematicEnded -= HandleCinematicEnded;
            RestoreCanvas();
        }

        private void HandleCinematicStarted(bool isHudHidden)
        {
            if (isHudHidden)
            {
                HideCanvas();
            }
        }

        private void HandleCinematicEnded()
        {
            RestoreCanvas();
        }

        private void HideCanvas()
        {
            if (_canvas == null || _isHiddenByCinematic) return;

            _isCanvasEnabledBeforeHide = _canvas.enabled;
            _canvas.enabled = false;
            _isHiddenByCinematic = true;
        }

        private void RestoreCanvas()
        {
            if (_canvas == null || !_isHiddenByCinematic) return;

            _canvas.enabled = _isCanvasEnabledBeforeHide;
            _isHiddenByCinematic = false;
        }
    }
}
