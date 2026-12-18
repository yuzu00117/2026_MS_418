using System.Collections.Generic;
using Aura.Echolocation;
using Aura.Inspector;
using UnityEngine;

namespace Aura.Wave.Echo
{
    /// @brief エコーロケーション（Omata_N の EchoTarget）で物が実体化するまで、その物が出すビームを見えなくし、念力で掴めなくする
    /// 見えないタレットの根元に、EchoTarget と一緒に付ける。EchoTarget の専用タグで「通常の描画を隠す」をオンにしておくと、
    /// タレットはエコーを当てると実体化し、そのときビームも見えるようになり、掴めるようになる
    /// ビームの見た目は、実体化するまで「見せ方」に関係なく隠すので、ビームにエコーを当てても何も起きない（実体化させるのはタレット本体だけ）
    /// 実体化する前も、当たり判定と、受け手（スイッチなど）に波を渡すことは今までどおり行う
    /// 実体化した後に透明へ戻る設定（専用タグの「一定時間で透明に戻る」）なら、ビームもまた見えなくなり、掴めなくなる
    /// ただし、透明に戻ったときに念力で掴まれている点は、念力で離されるまで掴まれたまま（WaveEmitter.IsBendBlocked は、掴まれている点を離さない）
    /// EchoTarget が無いか、通常の描画を隠さない物なら、いつも実体化しているとみなす（今までどおりのビーム）
    [DisallowMultipleComponent]
    public sealed class EchoMaterializedBeam : MonoBehaviour
    {
        [InspectorLabel("実体化を見る対象")]
        [Tooltip("実体化したかを読む EchoTarget（タレット本体）。空なら、この GameObject か親に付いたもの、無ければ子に付いたものを使う")]
        [SerializeField] private EchoTarget _target;  ///< 実体化したかを読む EchoTarget。空なら自分・親・子から探す

        [InspectorLabel("ビームを出す部品")]
        [Tooltip("実体化するまで隠すビームの WaveEmitter。空なら、この GameObject と子に付いたものすべてを使う")]
        [SerializeField] private WaveEmitter[] _emitters;  ///< 実体化するまで隠すビーム。空なら自分と子から探す

        [InspectorLabel("実体化するまで見えなくする")]
        [Tooltip("オンにすると、実体化するまでビームの見た目を出さない。当たり判定と、受け手に波を渡すことは変わらない")]
        [SerializeField] private bool _isHiddenUntilMaterialized = true;  ///< 実体化するまでビームの見た目を隠すか

        [InspectorLabel("実体化するまで念力で掴めなくする")]
        [Tooltip("オンにすると、実体化するまでビームの点を念力で掴めない（BeamSourceInfo の「念力で曲げられる」がオンでも）")]
        [SerializeField] private bool _isBendBlockedUntilMaterialized = true;  ///< 実体化するまで念力で掴めなくするか

        [InspectorLabel("実体化するまで隠す物")]
        [Tooltip("実体化するまで非表示にする物（発射口のエフェクトなど）。実体化したら表示し、透明に戻ったらまた隠す")]
        [SerializeField] private GameObject[] _hiddenObjects;  ///< 実体化するまで非表示にする物

        private readonly List<WaveEmitter> _appliedEmitters = new List<WaveEmitter>();  ///< 隠す・掴めなくするを切り替えているビーム

        /// @brief 実体化したかを読む EchoTarget
        public EchoTarget Target
        {
            get => _target;
            set => _target = value;
        }

        /// @brief 今、実体化しているとみなすか。EchoTarget が無ければ実体化しているとみなす
        public bool IsMaterialized => _target == null || _target.IsMaterialized;

        private void Awake()
        {
            if (_target == null)
            {
                _target = GetComponentInParent<EchoTarget>();
            }
            if (_target == null)
            {
                _target = GetComponentInChildren<EchoTarget>(true);
            }
        }

        private void OnEnable()
        {
            CollectEmitters();
            Apply();
        }

        private void OnDisable()
        {
            // 外したら、今までどおりのビームに戻す
            foreach (WaveEmitter emitter in _appliedEmitters)
            {
                if (emitter != null)
                {
                    emitter.IsBeamViewHidden = false;
                    emitter.IsBendBlocked = false;
                }
            }
        }

        // WaveEmitter は LateUpdate でビームを出すので、その前の Update で切り替える
        // （EchoTarget の実体化は LateUpdate で進むので、実体化した次のフレームから見える）
        private void Update()
        {
            Apply();
        }

        /// @brief 隠す・掴めなくするビームを集める
        private void CollectEmitters()
        {
            _appliedEmitters.Clear();
            if (_emitters != null && _emitters.Length > 0)
            {
                foreach (WaveEmitter emitter in _emitters)
                {
                    if (emitter != null)
                    {
                        _appliedEmitters.Add(emitter);
                    }
                }
                return;
            }
            GetComponentsInChildren(true, _appliedEmitters);
        }

        /// @brief 今の実体化の状態を、ビームに写す
        private void Apply()
        {
            bool isTransparent = !IsMaterialized;
            foreach (WaveEmitter emitter in _appliedEmitters)
            {
                if (emitter == null)
                {
                    continue;
                }
                emitter.IsBeamViewHidden = isTransparent && _isHiddenUntilMaterialized;
                emitter.IsBendBlocked = isTransparent && _isBendBlockedUntilMaterialized;
            }
            if (_hiddenObjects == null)
            {
                return;
            }
            foreach (GameObject hiddenObject in _hiddenObjects)
            {
                if (hiddenObject != null && hiddenObject.activeSelf == isTransparent)
                {
                    hiddenObject.SetActive(!isTransparent);
                }
            }
        }
    }
}
