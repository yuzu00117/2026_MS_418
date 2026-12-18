using System.Collections.Generic;
using Aura.Inspector;
using UnityEngine;

namespace Aura.Effect
{
    /// @brief エフェクトのプレハブの一番上（親）に付け、子のパーティクルを種類ごとのリストに振り分けて、止め方を決める部品
    /// 使い方: プレハブの親に付けて、子の ParticleSystem を Burst / Switch / Keep のどれかのリストに入れる
    /// ・どのリストにもない子は、Keep と同じ扱いになる（離すと出すのをやめ、出た粒は残す）
    /// ・いつ Play するか（押したとき、起動したときなど）は呼ぶ側が決める。波攻撃以外（ギミックなど）でも使う
    /// ・Burst: 押した・起動したときに 1 回出す
    /// ・Switch: 離すと粒ごと消す
    ///   ビームのエフェクト（WaveFireEffect）では、ビームの本体としても使う。その場にとどまる物はビームの長さに合わせて伸ばし、跳ね返った先でも出す
    /// ・Keep: 離すと出すのをやめ、出た粒は残す
    [DisallowMultipleComponent]
    public sealed class EffectController : MonoBehaviour
    {
        [InspectorLabel("Burst")]
        [SerializeField] private List<ParticleSystem> _burstParticles = new List<ParticleSystem>();  ///< 押した・起動したときに 1 回出す粒

        [InspectorLabel("Switch")]
        [Tooltip("離すと粒ごと消す粒。ビームのエフェクトでは、ビームの長さに合わせて伸ばし、跳ね返った先でも出す粒にもなる")]
        [SerializeField] private List<ParticleSystem> _switchParticles = new List<ParticleSystem>();  ///< 離すと粒ごと消す粒

        [InspectorLabel("Keep")]
        [SerializeField] private List<ParticleSystem> _keepParticles = new List<ParticleSystem>();    ///< 離すと出すのをやめ、出た粒は残す粒

        private ParticleSystem[] _allParticles;              ///< 自分の子のパーティクルすべて（Awake で集める）
        private HashSet<ParticleSystem> _switchSet;          ///< Switch のリストに入っているパーティクル（判定で毎回 new しないため）
        private bool _isPlaying;                             ///< Play してから Release するまでの間か

        private void Awake()
        {
            _allParticles = GetComponentsInChildren<ParticleSystem>(true);
            _switchSet = new HashSet<ParticleSystem>();
            for (int i = 0; i < _switchParticles.Count; i++)
            {
                if (_switchParticles[i] != null)
                {
                    _switchSet.Add(_switchParticles[i]);
                }
            }
        }

        private void OnValidate()
        {
            ParticleSystem[] systems = GetComponentsInChildren<ParticleSystem>(true);
            List<string> missingNames = null;
            for (int i = 0; i < systems.Length; i++)
            {
                ParticleSystem system = systems[i];
                if (system == null)
                {
                    continue;
                }
                if (Contains(_burstParticles, system) || Contains(_switchParticles, system) || Contains(_keepParticles, system))
                {
                    continue;
                }
                if (missingNames == null)
                {
                    missingNames = new List<string>();
                }
                missingNames.Add(system.name);
            }
            if (missingNames != null)
            {
                Debug.LogWarning($"EffectController: どのリストにも入っていない子のパーティクルがあります（{string.Join(", ", missingNames)}）。どのリストにもない子は Keep と同じ扱いになります", this);
            }
        }

        /// @brief すべての粒を出し始める（Burst はここで 1 回出る）
        public void Play()
        {
            if (_allParticles == null)
            {
                return;
            }
            _isPlaying = true;
            for (int i = 0; i < _allParticles.Length; i++)
            {
                ParticleSystem system = _allParticles[i];
                if (system != null)
                {
                    system.Play(false);
                }
            }
        }

        /// @brief 出すのをやめる。Switch は粒ごと消し、それ以外は出た粒を残す
        public void Release()
        {
            if (_allParticles == null)
            {
                return;
            }
            _isPlaying = false;
            for (int i = 0; i < _switchParticles.Count; i++)
            {
                ParticleSystem system = _switchParticles[i];
                if (system != null)
                {
                    system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
            for (int i = 0; i < _allParticles.Length; i++)
            {
                ParticleSystem system = _allParticles[i];
                if (system == null || _switchSet.Contains(system))
                {
                    continue;
                }
                // Burst も出すのをやめる。出すだけ止めて粒は残すので、次に Play したときにもう一度 1 回出し直せる
                system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        /// @brief Keep のリストの粒だけを出し始める（ビームが当たっている間だけ出すときなど）
        public void PlayKeep()
        {
            for (int i = 0; i < _keepParticles.Count; i++)
            {
                ParticleSystem system = _keepParticles[i];
                if (system != null)
                {
                    system.Play(false);
                }
            }
        }

        /// @brief Keep のリストの粒だけ出すのをやめ、出た粒は残す
        /// Play で全体を出している間は止めない（起動した後も出し続けるため）
        public void ReleaseKeep()
        {
            if (_isPlaying)
            {
                return;
            }
            for (int i = 0; i < _keepParticles.Count; i++)
            {
                ParticleSystem system = _keepParticles[i];
                if (system != null)
                {
                    system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                }
            }
        }

        /// @brief system が Switch のリストに入っているか
        public bool IsSwitch(ParticleSystem system)
        {
            return Contains(_switchParticles, system);
        }

        /// @brief list に system が入っているか
        private static bool Contains(List<ParticleSystem> list, ParticleSystem system)
        {
            if (list == null)
            {
                return false;
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == system)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
