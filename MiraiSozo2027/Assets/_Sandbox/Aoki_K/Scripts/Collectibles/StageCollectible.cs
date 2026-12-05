using System;
using Aura.Entities;
using Aura.Inspector;
using UnityEngine;
using UnityEngine.Events;

namespace Aura.Collectibles
{
    /// <summary>
    /// ステージ上に配置する収集アイテム本体（マリオのスターコイン的なスロット識別アイテム）。
    /// SlotIndex（0, 1, 2...）によってステージ内の何番目のアイテムかを識別する。
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class StageCollectible : MonoBehaviour
    {
        [Header("Identity")]
        [Tooltip("ステージ内でのスロット番号（0始まり。同じステージ内で重複しない番号を設定）")]
        [SerializeField, Min(0)] private int _slotIndex = 0;

        [Header("Visuals")]
        [Tooltip("未取得時に表示する通常モデル（未指定時は自身の見た目を使用）")]
        [SerializeField] private GameObject _normalVisual;

        [Tooltip("過去クリアで獲得済みの際に再訪時表示するゴースト見た目（半透明モデル等・任意）")]
        [SerializeField] private GameObject _alreadySavedVisual;

        [Tooltip("回転・浮遊アニメーションを適用するルート（未指定時は自身のTransform）")]
        [SerializeField] private Transform _motionRoot;

        [Header("Idle Motion")]
        [Tooltip("Y軸の回転速度（度/秒）")]
        [SerializeField] private float _rotateSpeed = 90f;

        [Tooltip("上下の浮遊幅（メートル）")]
        [SerializeField, Min(0f)] private float _bobAmplitude = 0.15f;

        [Tooltip("上下の浮遊速度")]
        [SerializeField, Min(0f)] private float _bobSpeed = 2.5f;

        [Header("Events")]
        [Tooltip("プレイヤーが取得した瞬間に呼ばれるイベント（SE・パーティクル再生など）")]
        [SerializeField, FilteredEventMenu] private UnityEvent _onCollected = new UnityEvent();

        private Collider _collider;
        private Vector3 _baseLocalPosition;
        private CollectibleState _currentState = CollectibleState.Uncollected;
        private bool _isCollectedInScene;

        public int SlotIndex => _slotIndex;
        public CollectibleState CurrentState => _currentState;

        /// <summary>このアイテムがプレイヤーに取得されたときに発火（StageManager 向け）</summary>
        public event Action<StageCollectible> OnCollected;

        private void Awake()
        {
            _collider = GetComponent<Collider>();
            if (_collider != null)
            {
                _collider.isTrigger = true;
            }

            if (_motionRoot == null)
            {
                _motionRoot = transform;
            }

            _baseLocalPosition = _motionRoot.localPosition;
        }

        private void Update()
        {
            if (_isCollectedInScene || _motionRoot == null) return;

            if (Mathf.Abs(_rotateSpeed) > 0.001f)
            {
                _motionRoot.Rotate(Vector3.up, _rotateSpeed * Time.deltaTime, Space.Self);
            }

            if (_bobAmplitude > 0f && _bobSpeed > 0f)
            {
                Vector3 pos = _baseLocalPosition;
                pos.y += Mathf.Sin(Time.time * _bobSpeed) * _bobAmplitude;
                _motionRoot.localPosition = pos;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_isCollectedInScene || other == null) return;

            // Player コンポーネントまたは Player タグを持つ対象のみ取得可能
            if (other.GetComponentInParent<Player>() == null && !other.CompareTag("Player"))
            {
                return;
            }

            Collect();
        }

        /// <summary>
        /// StageManager から現在のスロット状態を反映する（初期配置・死亡時リセット等）
        /// </summary>
        public void ApplyState(CollectibleState state)
        {
            _currentState = state;

            switch (state)
            {
                case CollectibleState.Uncollected:
                    _isCollectedInScene = false;
                    SetColliderEnabled(true);
                    SetVisuals(showNormal: true, showSavedGhost: false);
                    break;

                case CollectibleState.CollectedThisRun:
                    _isCollectedInScene = true;
                    SetColliderEnabled(false);
                    SetVisuals(showNormal: false, showSavedGhost: false);
                    break;

                case CollectibleState.AlreadySaved:
                    // 再訪時はゴースト見た目があれば表示し、触れると取得演出だけ再生できるようにする
                    bool hasGhost = _alreadySavedVisual != null;
                    _isCollectedInScene = !hasGhost;
                    SetColliderEnabled(hasGhost);
                    SetVisuals(showNormal: false, showSavedGhost: hasGhost);
                    break;
            }
        }

        private void Collect()
        {
            _isCollectedInScene = true;
            SetColliderEnabled(false);
            SetVisuals(showNormal: false, showSavedGhost: false);

            if (_currentState == CollectibleState.Uncollected)
            {
                _currentState = CollectibleState.CollectedThisRun;
            }

            _onCollected?.Invoke();
            OnCollected?.Invoke(this);
        }

        private void SetColliderEnabled(bool isEnabled)
        {
            if (_collider != null)
            {
                _collider.enabled = isEnabled;
            }
        }

        private void SetVisuals(bool showNormal, bool showSavedGhost)
        {
            if (_normalVisual != null)
            {
                _normalVisual.SetActive(showNormal);
            }
            if (_alreadySavedVisual != null)
            {
                _alreadySavedVisual.SetActive(showSavedGhost);
            }

            // 専用の子ビジュアルが未指定の場合は自身の Renderer を直接切り替える
            if (_normalVisual == null && _alreadySavedVisual == null)
            {
                bool showAny = showNormal || showSavedGhost;
                Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    renderers[i].enabled = showAny;
                }
            }
        }
    }
}
