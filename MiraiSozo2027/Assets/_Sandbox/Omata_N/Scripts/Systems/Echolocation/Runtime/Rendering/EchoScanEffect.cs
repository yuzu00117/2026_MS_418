// エコーのパーティクルのエフェクトを、出した瞬間のスキャン中心の位置と向きでワールドに置いて再生する。
// 出してから設定した秒数だけはスキャン中心に追従し、その後はプレイヤーが動いても追従しない。
// ループは1周期ごとに1回分を出し直し、そのたびに今の位置と向きを写す。
// 大きさ・速さ・向きは生成したエフェクトだけを変え、元のPrefabは書き換えない。
using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Aura.Echolocation
{
    /// <summary>エコーの使用中・開始時に再生するエフェクト。未設定なら何もしない。</summary>
    [Serializable]
    public sealed class EchoScanEffect
    {
        // Yamazaki_SのPF_vfx_echolocationのリングが広がりきったときの半径と、広がるまでの時間。
        private const float DefaultBaseRadius = 17;
        private const float DefaultBaseDuration = 1.5f;
        // 0で割らないための最小値。
        private const float MinimumBaseValue = .01f;
        // 正面の基準が真上・真下を向いた時は水平の向きが決まらないため、向きを変えない。
        private const float MinimumHorizontalSqrLength = 1e-6f;
        // 同時に置いておくエフェクトの上限。超えたら一番古いものを最初から出し直す。
        private const int MaxInstances = 16;
        // 再生を終えても次に使うために残しておく数。ループは前の分が消えきる前に次を出すため、出ている分と合わせて2つで回る。
        private const int MaxIdleInstances = 1;
        // ループの1周期が極端に短いPrefabでも、毎フレーム生成し続けないための下限（秒）。
        private const float MinimumLoopInterval = .05f;

        [SerializeField, Tooltip("再生するパーティクルのPrefab。出した瞬間のスキャン中心の位置と向きで、ワールドに生成します。")]
        private GameObject _prefab;
        [SerializeField, Tooltip("最大半径に合わせて、エフェクト全体を拡大・縮小します。")]
        private bool _isScaledToRadius;
        [SerializeField, Min(MinimumBaseValue), Tooltip("Prefabのままの大きさで広がりきったときの半径（m）。最大半径がこの値なら等倍です。")]
        private float _baseRadius = DefaultBaseRadius;
        [SerializeField, Tooltip("伝播時間に合わせて、エフェクトの再生速度を変えます。")]
        private bool _isSpeedMatchedToDuration;
        [SerializeField, Min(MinimumBaseValue), Tooltip("Prefabのままの速さで広がりきるまでの時間（秒）。伝播時間がこの値なら等速です。")]
        private float _baseDuration = DefaultBaseDuration;
        [SerializeField, Tooltip("出した時の正面の基準の水平方向にエフェクトの正面を向けます。オフならスキャン中心の向きのままです。")]
        private bool _isFacingDirection;
        [SerializeField, Tooltip("正面の基準に向きを合わせる時に、上下の傾きも合わせます。オフなら水平方向だけ合わせます。")]
        private bool _isPitchFollowed;
        [SerializeField, Min(0), Tooltip("出してからこの秒数だけスキャン中心の位置と向きに追従し、その後はその場に固定します。0なら出した瞬間に固定します。")]
        private float _followDuration;

        // 生成したエフェクト1つ分。Prefabと同じ並びでParticleSystemを持つ。
        private sealed class Instance
        {
            public GameObject GameObject;
            public ParticleSystem[] Particles;
            // 追従を続ける残り時間（秒）。0以下なら固定済み。
            public float FollowRemaining;
            // 出したフレームは時間を進めず、次のフレームから追従の時間を数える。
            public bool IsJustSpawned;
        }

        // 古い順に並べる。使い終わったものは作り直さず使い回す。
        [NonSerialized] private List<Instance> _instances;
        [NonSerialized] private GameObject _createdFrom;
        // 元のPrefabのParticleSystem。ループの周期と元の再生速度を読むために使い、書き換えない。
        [NonSerialized] private ParticleSystem[] _sourceParticles = Array.Empty<ParticleSystem>();
        // Prefabの一番上に設定された位置・拡大率・回転。スキャン中心から見た値として扱う。
        [NonSerialized] private Vector3 _originalPosition;
        [NonSerialized] private Vector3 _originalScale = Vector3.one;
        [NonSerialized] private Quaternion _originalRotation = Quaternion.identity;
        [NonSerialized] private float _loopElapsed;

        /// <summary>再生するPrefab。変更すると次に出す時から反映する。</summary>
        public GameObject Prefab { get => _prefab; set => _prefab = value; }
        /// <summary>最大半径に合わせて大きさを変えるか。</summary>
        public bool IsScaledToRadius { get => _isScaledToRadius; set => _isScaledToRadius = value; }
        /// <summary>Prefabのままの大きさの半径（m）。IsScaledToRadiusがtrueのときだけ効く。</summary>
        public float BaseRadius { get => _baseRadius; set => _baseRadius = value; }
        /// <summary>伝播時間に合わせて再生速度を変えるか。</summary>
        public bool IsSpeedMatchedToDuration { get => _isSpeedMatchedToDuration; set => _isSpeedMatchedToDuration = value; }
        /// <summary>Prefabのままの速さで広がりきるまでの時間（秒）。IsSpeedMatchedToDurationがtrueのときだけ効く。</summary>
        public float BaseDuration { get => _baseDuration; set => _baseDuration = value; }
        /// <summary>正面の基準の水平方向に向けるか。</summary>
        public bool IsFacingDirection { get => _isFacingDirection; set => _isFacingDirection = value; }
        /// <summary>上下の傾きも合わせるか。IsFacingDirectionがtrueのときだけ効く。</summary>
        public bool IsPitchFollowed { get => _isPitchFollowed; set => _isPitchFollowed = value; }
        /// <summary>出してから追従する時間（秒）。過ぎたらその場に固定する。0なら出した瞬間に固定する。</summary>
        public float FollowDuration { get => _followDuration; set => _followDuration = Mathf.Max(0, value); }

        /// <summary>ループを再生中か。1回だけの再生は含めない。</summary>
        public bool IsPlaying { get; private set; }
        /// <summary>生成済みのエフェクトの数。再生を終えて使い回しを待っているものも含む。</summary>
        public int InstanceCount => Instances.Count;

        private List<Instance> Instances => _instances ??= new List<Instance>();

        /// <summary>生成済みのエフェクトを古い順で返す。確認用で、位置や向きを書き換えない。</summary>
        public Transform GetInstance(int index) => Instances[index].GameObject ? Instances[index].GameObject.transform : null;

        /// <summary>
        /// 今のスキャン中心の位置と向きで1回だけ再生する。出した後は追従しない。
        /// 前に出したものがまだ再生中でも、それは止めずに別のエフェクトとして出す。
        /// </summary>
        public void PlayOnce(Transform origin, float radius, float duration, Vector3 forward, Vector3 up) =>
            Spawn(origin, radius, duration, forward, up);

        /// <summary>
        /// 毎フレーム呼び、ループの再生・停止と周期ごとの出し直しを行う。
        /// 再生を始めた時と、Prefabのループ1周期が過ぎるごとに、その時のスキャン中心の位置と向きで1回分を出す。
        /// 止めても、出ているエフェクトは最後まで再生してから消える。
        /// </summary>
        public void UpdateLoop(bool isPlaying, float delta, Transform origin, float radius, float duration, Vector3 forward, Vector3 up)
        {
            // Prefabを差し替えた時は、前のPrefabのエフェクトごと作り直してから始め直す。
            if (_createdFrom != _prefab)
                Release();
            if (!isPlaying || !_prefab || !origin)
            {
                IsPlaying = false;
                return;
            }

            if (!IsPlaying)
            {
                IsPlaying = true;
                _loopElapsed = 0;
                Spawn(origin, radius, duration, forward, up);
                return;
            }

            _loopElapsed += Mathf.Max(0, delta);
            float interval = GetLoopInterval(duration);
            if (_loopElapsed < interval)
                return;
            // 長く止まったフレームの後でも、まとめて何回も出さずに1回にする。
            _loopElapsed %= interval;
            Spawn(origin, radius, duration, forward, up);
        }

        /// <summary>
        /// 毎フレーム呼ぶ。出してから追従する時間が残っているエフェクトを、今のスキャン中心の位置と向きに合わせる。
        /// 時間が過ぎたものはその場に固定する。大きさと速さは出した時のまま変えない。
        /// 再生を終えたものは、次に使う分を1つだけ非表示で残し、それ以外は破棄する。
        /// </summary>
        public void UpdateInstances(float delta, Transform origin, Vector3 forward, Vector3 up)
        {
            var instances = Instances;
            int idleCount = 0;
            for (int i = 0; i < instances.Count; i++)
            {
                var instance = instances[i];
                // シーンの破棄などで外から消された時は数えない。
                if (!instance.GameObject)
                {
                    instances.RemoveAt(i--);
                    continue;
                }
                // 出したフレームは追従の時間を進めず、片付けもしない。
                if (instance.IsJustSpawned)
                {
                    instance.IsJustSpawned = false;
                    continue;
                }
                if (IsAlive(instance))
                {
                    if (instance.FollowRemaining > 0 && origin)
                    {
                        PlacePose(instance.GameObject.transform, origin, forward, up);
                        instance.FollowRemaining -= Mathf.Max(0, delta);
                    }
                    continue;
                }

                instance.FollowRemaining = 0;
                if (idleCount < MaxIdleInstances)
                {
                    idleCount++;
                    if (instance.GameObject.activeSelf)
                        instance.GameObject.SetActive(false);
                    continue;
                }
                DestroyObject(instance.GameObject);
                instances.RemoveAt(i--);
            }
        }

        /// <summary>生成したエフェクトをすべて破棄する。</summary>
        public void Release()
        {
            IsPlaying = false;
            foreach (var instance in Instances)
                DestroyObject(instance.GameObject);
            Instances.Clear();
            _createdFrom = null;
            _sourceParticles = Array.Empty<ParticleSystem>();
            _originalPosition = Vector3.zero;
            _originalScale = Vector3.one;
            _originalRotation = Quaternion.identity;
            _loopElapsed = 0;
        }

        void Spawn(Transform origin, float radius, float duration, Vector3 forward, Vector3 up)
        {
            if (!_prefab || !origin)
                return;
            if (_createdFrom != _prefab)
                ReadPrefab();

            var instance = TakeInstance(origin);
            // 再生を終えて非表示にしていたものを使い回す時は、表示に戻してから再生する。
            if (!instance.GameObject.activeSelf)
                instance.GameObject.SetActive(true);
            var effect = instance.GameObject.transform;
            float scale = _isScaledToRadius ? Mathf.Max(0, radius) / Mathf.Max(MinimumBaseValue, _baseRadius) : 1;
            // 親を持たないため、スキャン中心の子だった時と同じ見た目になるよう、中心の位置・大きさ・向きを写す。
            effect.localScale = Vector3.Scale(origin.lossyScale, _originalScale) * scale;
            PlacePose(effect, origin, forward, up);
            instance.FollowRemaining = _followDuration;
            instance.IsJustSpawned = true;

            float speedRatio = GetSpeedRatio(duration);
            for (int i = 0; i < instance.Particles.Length; i++)
            {
                var particle = instance.Particles[i];
                if (!particle)
                    continue;
                var main = particle.main;
                main.simulationSpeed = GetSourceSpeed(i) * speedRatio;
                // 前の再生が残っていても、始まりから見せる。
                particle.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                particle.Play(false);
            }
        }

        // Prefabの一番上の値と元のParticleSystemを覚える。前のPrefabのエフェクトは破棄する。
        void ReadPrefab()
        {
            Release();
            _createdFrom = _prefab;
            var root = _prefab.transform;
            _originalPosition = root.localPosition;
            _originalScale = root.localScale;
            _originalRotation = root.localRotation;
            _sourceParticles = _prefab.GetComponentsInChildren<ParticleSystem>(true);
        }

        // 再生を終えたものがあれば使い回し、なければ作る。上限に達していたら一番古いものを使う。
        Instance TakeInstance(Transform origin)
        {
            var instances = Instances;
            Instance taken = null;
            for (int i = 0; i < instances.Count; i++)
            {
                var instance = instances[i];
                // シーンの破棄などで外から消された時は数えない。
                if (!instance.GameObject)
                {
                    instances.RemoveAt(i--);
                    continue;
                }
                if (taken == null && !IsAlive(instance))
                {
                    taken = instance;
                    instances.RemoveAt(i--);
                }
            }

            if (taken == null && instances.Count >= MaxInstances)
            {
                taken = instances[0];
                instances.RemoveAt(0);
            }
            taken ??= CreateInstance(origin);
            // 出した順に並べるため、使った物は最後に回す。
            instances.Add(taken);
            return taken;
        }

        Instance CreateInstance(Transform origin)
        {
            var created = Object.Instantiate(_prefab);
            created.name = _prefab.name;
            // プレイヤーと同じシーンに置き、そのシーンを閉じた時に一緒に消えるようにする。
            var scene = origin.gameObject.scene;
            if (scene.IsValid() && scene.isLoaded && created.scene != scene)
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(created, scene);
            var particles = created.GetComponentsInChildren<ParticleSystem>(true);
            // ループは出し直しで作るため、生成したものはそれぞれ1回分だけ再生して終わるようにする。
            foreach (var particle in particles)
            {
                var main = particle.main;
                main.loop = false;
            }
            return new Instance { GameObject = created, Particles = particles };
        }

        static void DestroyObject(GameObject target)
        {
            if (!target)
                return;
            if (Application.isPlaying) Object.Destroy(target);
            else Object.DestroyImmediate(target);
        }

        // 放出中か、粒子が残っていれば再生中とみなす。放出をオフにした入れ物だけのParticleSystemは数えない。
        static bool IsAlive(Instance instance)
        {
            foreach (var particle in instance.Particles)
                if (particle && (particle.particleCount > 0 || particle.isEmitting && particle.emission.enabled))
                    return true;
            return false;
        }

        void PlacePose(Transform effect, Transform origin, Vector3 forward, Vector3 up)
        {
            effect.position = origin.TransformPoint(_originalPosition);
            effect.rotation = GetRotation(origin, forward, up);
        }

        Quaternion GetRotation(Transform origin, Vector3 forward, Vector3 up)
        {
            // 合わせない時は、スキャン中心の子だった時と同じ向きにする。
            Quaternion fallback = origin.rotation * _originalRotation;
            if (!_isFacingDirection || forward.sqrMagnitude <= MinimumHorizontalSqrLength)
                return fallback;
            if (_isPitchFollowed)
                // 正面の基準の上方向を使うと、真上・真下を向いても向きが決まる。
                return Quaternion.LookRotation(forward, up) * _originalRotation;
            Vector3 horizontal = Vector3.ProjectOnPlane(forward, Vector3.up);
            return horizontal.sqrMagnitude > MinimumHorizontalSqrLength
                ? Quaternion.LookRotation(horizontal, Vector3.up) * _originalRotation
                : fallback;
        }

        // 伝播時間が0（即時）の時は合わせる速さがないため、Prefabのままの速さにする。
        float GetSpeedRatio(float duration) =>
            _isSpeedMatchedToDuration && duration > 0 ? Mathf.Max(MinimumBaseValue, _baseDuration) / duration : 1;

        float GetSourceSpeed(int index) =>
            index < _sourceParticles.Length && _sourceParticles[index] ? _sourceParticles[index].main.simulationSpeed : 1;

        // Prefabのループ1周期の長さ（秒）。放出するParticleSystemのうち一番長い再生時間を、再生速度で割った値。
        float GetLoopInterval(float duration)
        {
            float speedRatio = GetSpeedRatio(duration);
            float interval = 0, fallback = 0;
            foreach (var particle in _sourceParticles)
            {
                if (!particle)
                    continue;
                float length = particle.main.duration / Mathf.Max(MinimumBaseValue, particle.main.simulationSpeed * speedRatio);
                fallback = Mathf.Max(fallback, length);
                if (particle.emission.enabled)
                    interval = Mathf.Max(interval, length);
            }
            return Mathf.Max(MinimumLoopInterval, interval > 0 ? interval : fallback);
        }
    }
}
