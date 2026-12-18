using System.Collections.Generic;
using Aura.Effect;
using UnityEngine;

namespace Aura.Wave
{
    /// @brief ビームの線（点の列）を、向きがほとんど変わらない「真っすぐな区間」に分け、区間ごとに 1 つずつエフェクトを置く
    /// WaveFireEffect が、ビームのエフェクトを曲がりに沿わせるのに使う
    /// ・曲げていないビームは 1 区間。曲げた所だけが細かい区間に分かれる
    /// ・区間ごとのエフェクトは、区間の始まりに置いて区間の向きへ向け、ビームの本体の粒（円柱など）だけを、前後（Z）に区間の長さまで伸び縮みさせる。
    ///   本体の粒は、EffectController があれば Switch の粒のうちその場にとどまる物、無ければその場にとどまる粒すべて
    ///   飛ぶ粒（速さや速度のある物）は伸び縮みさせない（短い区間でも、飛ぶ距離が縮まないように）
    /// ・EffectController があれば、2 つ目以降の区間（跳ね返った先や曲がった先）では本体の粒だけを出す
    /// ・前へ真っすぐ飛ぶ粒（形の機能を使わず、速さと寿命が一定の物）は、区間の終わりで消えるよう寿命を縮める。設定がこれに当てはまらない粒は縮めない
    /// ・区間が減ったら、余ったエフェクトのエミッタを止める（出ている粒は寿命まで残す）。作った物は消さずに使い回す
    /// ・粒は区間についていくように、作った物だけを実行時にローカル空間に切り替える（プレハブそのものは変えない）
    public sealed class BeamEffectRuns
    {
        private const float MinSegmentLength = 0.0001f;  ///< これより短い線は、区間を作るときに飛ばす（m）
        private const float MinScale = 0.0001f;          ///< 伸び縮みの倍率の下限（0 にすると行列が壊れるため）

        /// @brief 区間 1 つ分のエフェクト
        private sealed class RunEffect
        {
            public ParticleSystem Root;                                    ///< エフェクトの一番上
            public EffectController Controller;                            ///< 親に付いた EffectController。無ければ null
            public readonly List<Transform> Stretched = new List<Transform>();  ///< 区間の長さに合わせて伸び縮みさせる粒の Transform
            public readonly List<Vector3> BaseScales = new List<Vector3>();     ///< 伸び縮みさせる粒の、元の大きさ
            public readonly List<ForwardParticle> Forward = new List<ForwardParticle>();  ///< 前へ飛ぶ粒（区間の終わりで消すため寿命を縮める）
            public bool IsPlaying;                                         ///< エミッタを出しているか
        }

        /// @brief 前へ飛ぶ粒 1 つ分。区間の終わりを越えないよう、寿命を「残りの長さ ÷ 速さ」までに縮める
        private struct ForwardParticle
        {
            public ParticleSystem System;  ///< 粒
            public float BaseLifetime;     ///< 元の寿命（秒）
            public float Speed;            ///< 出る速さ（m/秒）
            public float Offset;           ///< エフェクトの一番上から見た、前後（Z）の位置（m）
        }

        /// @brief 点の列から作った、真っすぐな区間 1 つ
        private struct Run
        {
            public Vector3 Start;      ///< 区間の始まり
            public Vector3 Direction;  ///< 区間の向き（長さ 1）
            public float Length;       ///< 区間の長さ（m）
        }

        private readonly ParticleSystem _prefab;                        ///< 区間ごとに作るエフェクトのプレハブ
        private readonly List<RunEffect> _effects = new List<RunEffect>();  ///< 作ったエフェクト（区間の順。使い回す）
        private readonly List<Run> _runs = new List<Run>();             ///< このフレームの区間

        /// @param prefab 区間ごとに作るエフェクトのプレハブ
        public BeamEffectRuns(ParticleSystem prefab)
        {
            _prefab = prefab;
        }

        /// @brief このエフェクトのプレハブ
        public ParticleSystem Prefab => _prefab;

        /// @brief 点の列に沿って、区間ごとにエフェクトを置いて出す
        /// @param points ビームの点（出る位置から順）
        /// @param up エフェクトの上の向き（区間の向きのまわりのねじれを決める）
        /// @param effectLength エフェクトの元の長さ（m）。区間の長さをこれで割った倍率で、前後に伸び縮みさせる
        /// @param mergeAngle 隣の線の向きが、区間の始まりの向きからこの角度（度）以内なら、同じ区間にまとめる
        /// @param maxRunLength 1 区間の長さの上限（m）。これを超えるなら、次の区間に分ける（0 なら上限なし）
        public void Draw(IReadOnlyList<Vector3> points, Vector3 up, float effectLength, float mergeAngle, float maxRunLength)
        {
            BuildRuns(points, mergeAngle, maxRunLength);
            for (int i = 0; i < _runs.Count; i++)
            {
                RunEffect effect = GetEffect(i);
                Run run = _runs[i];
                Vector3 runUp = Mathf.Abs(Vector3.Dot(run.Direction, up.normalized)) > 0.999f ? Vector3.Cross(run.Direction, Vector3.right) : up;
                effect.Root.transform.SetPositionAndRotation(run.Start, Quaternion.LookRotation(run.Direction, runUp));
                float scale = effectLength > 0.0f ? Mathf.Max(MinScale, run.Length / effectLength) : 1.0f;
                for (int j = 0; j < effect.Stretched.Count; j++)
                {
                    Vector3 baseScale = effect.BaseScales[j];
                    effect.Stretched[j].localScale = new Vector3(baseScale.x, baseScale.y, baseScale.z * scale);
                }
                // 物に当たって止まった所より先へ、波紋などが抜けて見えないようにする
                // shortcut: 寿命は粒が出た瞬間に決まるので、飛んでいる途中で手前に物が来ると少しはみ出す。気になったら粒を毎フレーム消す方式にする
                foreach (ForwardParticle forward in effect.Forward)
                {
                    ParticleSystem.MainModule main = forward.System.main;
                    main.startLifetime = Mathf.Clamp((run.Length - forward.Offset) / forward.Speed, 0.0f, forward.BaseLifetime);
                }
                if (!effect.IsPlaying)
                {
                    effect.IsPlaying = true;
                    effect.Root.Play(true);
                }
            }
            StopFrom(_runs.Count);
        }

        /// @brief すべての区間のエミッタを止める。出ている粒は寿命まで残す
        public void Stop()
        {
            StopFrom(0);
        }

        /// @brief 作ったエフェクトをすべて消す
        public void Destroy()
        {
            foreach (RunEffect effect in _effects)
            {
                if (effect.Root != null)
                {
                    Object.Destroy(effect.Root.gameObject);
                }
            }
            _effects.Clear();
        }

        /// @brief 点の列を、真っすぐな区間に分ける（_runs）
        private void BuildRuns(IReadOnlyList<Vector3> points, float mergeAngle, float maxRunLength)
        {
            _runs.Clear();
            float minDot = Mathf.Cos(Mathf.Clamp(mergeAngle, 0.0f, 90.0f) * Mathf.Deg2Rad);
            bool hasRun = false;
            Run current = default;
            for (int i = 0; i + 1 < points.Count; i++)
            {
                Vector3 segment = points[i + 1] - points[i];
                float length = segment.magnitude;
                if (length < MinSegmentLength)
                {
                    continue;
                }
                Vector3 direction = segment / length;
                // 区間の始まりの向きと比べる（少しずつ曲がる所で、区間が大きく曲がったまま伸び続けないように）
                // 長さの上限を超えるなら、向きが同じでも次の区間にする（少しの誤差で 1 本の線が分かれないよう、わずかに余裕を持たせる）
                bool isTooLong = maxRunLength > 0.0f && Vector3.Distance(current.Start, points[i + 1]) > maxRunLength + MinSegmentLength * 10.0f;
                if (hasRun && !isTooLong && Vector3.Dot(direction, current.Direction) >= minDot)
                {
                    // 同じ区間に入れる。向きは、始まりから今の終わりまでの向きに直す
                    Vector3 toEnd = points[i + 1] - current.Start;
                    current.Length = toEnd.magnitude;
                    current.Direction = toEnd / current.Length;
                    continue;
                }
                if (hasRun)
                {
                    _runs.Add(current);
                }
                current = new Run { Start = points[i], Direction = direction, Length = length };
                hasRun = true;
            }
            if (hasRun)
            {
                _runs.Add(current);
            }
        }

        /// @brief 番号 index の区間のエフェクトを返す。まだ無ければ作る
        private RunEffect GetEffect(int index)
        {
            while (_effects.Count <= index)
            {
                _effects.Add(CreateEffect(_effects.Count));
            }
            RunEffect effect = _effects[index];
            if (effect.Root == null)
            {
                effect = CreateEffect(index);
                _effects[index] = effect;
            }
            return effect;
        }

        /// @brief プレハブからエフェクトを 1 つ作る。粒をローカル空間にし、伸び縮みさせる粒を集める
        /// EffectController があれば、伸ばすのは Switch の粒だけにし、2 つ目以降の区間（跳ね返った先や曲がった先）は Switch の粒だけを出す
        /// @param index 区間の番号（0 が撃った所から始まる区間）
        private RunEffect CreateEffect(int index)
        {
            // 撃ち手の大きさに引っ張られないよう、親を付けずに作り、毎フレーム位置と向きを合わせる
            ParticleSystem root = Object.Instantiate(_prefab);
            root.name = _prefab.name;
            // 作った瞬間に自動で出始めないよう止めておき、置いてから出す
            root.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var effect = new RunEffect { Root = root, Controller = root.GetComponent<EffectController>() };
            foreach (ParticleSystem system in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = system.main;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                if (system == root)
                {
                    continue;
                }
                // ビームの本体の粒か。EffectController が無ければ、その場にとどまる粒を本体とみなす
                bool isBeamBody = effect.Controller != null ? effect.Controller.IsSwitch(system) : IsStaying(system);
                if (index > 0 && effect.Controller != null && !isBeamBody)
                {
                    // 銃口のリングや煙、波紋の輪などは、撃った所の区間だけで出す（跳ね返った所や曲がった所から、銃口のように出さない）
                    ParticleSystem.EmissionModule emission = system.emission;
                    emission.enabled = false;
                }
                else if (isBeamBody && IsStaying(system))
                {
                    effect.Stretched.Add(system.transform);
                    effect.BaseScales.Add(system.transform.localScale);
                }
                else if (TryGetForward(root, system, out ForwardParticle forward))
                {
                    effect.Forward.Add(forward);
                }
            }
            return effect;
        }

        /// @brief その場にとどまる粒か（出る速さが 0 で、速度の機能を使っていない）。円柱などの、伸び縮みさせる粒
        private static bool IsStaying(ParticleSystem system)
        {
            ParticleSystem.MainModule main = system.main;
            ParticleSystem.MinMaxCurve speed = main.startSpeed;
            bool hasSpeed = speed.mode switch
            {
                ParticleSystemCurveMode.Constant => !Mathf.Approximately(speed.constant, 0.0f),
                ParticleSystemCurveMode.TwoConstants => !Mathf.Approximately(speed.constantMin, 0.0f) || !Mathf.Approximately(speed.constantMax, 0.0f),
                _ => true,
            };
            return !hasSpeed && !system.velocityOverLifetime.enabled;
        }

        /// @brief 前へ真っすぐ飛ぶ粒か（形の機能を使わず前へ出る、寿命と速さが一定の粒）。そうなら、寿命を縮めるための値を返す
        private static bool TryGetForward(ParticleSystem root, ParticleSystem system, out ForwardParticle forward)
        {
            forward = default;
            ParticleSystem.MainModule main = system.main;
            if (system.shape.enabled || system.velocityOverLifetime.enabled
                || main.startSpeed.mode != ParticleSystemCurveMode.Constant || main.startLifetime.mode != ParticleSystemCurveMode.Constant
                || main.startSpeed.constant <= 0.0f)
            {
                return false;
            }
            forward = new ForwardParticle
            {
                System = system,
                BaseLifetime = main.startLifetime.constant,
                Speed = main.startSpeed.constant,
                Offset = root.transform.InverseTransformPoint(system.transform.position).z,
            };
            return true;
        }

        /// @brief 番号 index 以降の区間のエミッタを止める
        private void StopFrom(int index)
        {
            for (int i = index; i < _effects.Count; i++)
            {
                RunEffect effect = _effects[i];
                if (effect.IsPlaying && effect.Root != null)
                {
                    if (effect.Controller != null)
                    {
                        effect.Controller.Release();
                    }
                    else
                    {
                        effect.Root.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    }
                }
                effect.IsPlaying = false;
            }
        }
    }
}
