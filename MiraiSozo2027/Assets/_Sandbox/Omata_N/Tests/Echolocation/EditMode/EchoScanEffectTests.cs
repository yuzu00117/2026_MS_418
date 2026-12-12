// エフェクトが出した瞬間の位置と向きでワールドに置かれて追従しないこと、ループが1周期ごとにその時の向きで出し直されること、
// 大きさ・速さ・向きを生成したものだけに反映することを検証する。
using NUnit.Framework;
using UnityEngine;

namespace Aura.Echolocation.Tests
{
    public sealed class EchoScanEffectTests
    {
        private const float Radius = 8.5f;
        private const float Duration = 3;
        private GameObject _prefab;
        private GameObject _origin;
        private EchoScanEffect _effect;

        [SetUp]
        public void SetUp()
        {
            _prefab = new GameObject("Effect prefab", typeof(ParticleSystem));
            var main = _prefab.GetComponent<ParticleSystem>().main;
            main.duration = 1;
            _origin = new GameObject("Origin");
            _origin.transform.SetPositionAndRotation(new Vector3(1, 2, 3), Quaternion.Euler(0, 90, 0));
            _effect = new EchoScanEffect { Prefab = _prefab };
        }

        [TearDown]
        public void TearDown()
        {
            _effect.Release();
            Object.DestroyImmediate(_origin);
            Object.DestroyImmediate(_prefab);
        }

        void PlayOnce(Vector3 forward) => _effect.PlayOnce(_origin.transform, Radius, Duration, forward, Vector3.up);
        void UpdateLoop(bool isPlaying, float delta, Vector3 forward) =>
            _effect.UpdateLoop(isPlaying, delta, _origin.transform, Radius, Duration, forward, Vector3.up);

        [Test]
        public void PlayOnceStaysWhereItWasPlayed()
        {
            PlayOnce(Vector3.forward);
            Assert.That(_effect.InstanceCount, Is.EqualTo(1));
            var instance = _effect.GetInstance(0);
            Assert.That(instance.parent, Is.Null, "スキャン中心の子にしない");
            Assert.That(Vector3.Distance(instance.position, new Vector3(1, 2, 3)), Is.LessThan(1e-4f));
            Assert.That(Quaternion.Angle(instance.rotation, Quaternion.Euler(0, 90, 0)), Is.LessThan(.01f), "向きを合わせない時はスキャン中心の向き");

            _origin.transform.SetPositionAndRotation(new Vector3(10, 0, 0), Quaternion.Euler(0, 180, 0));
            Assert.That(Vector3.Distance(instance.position, new Vector3(1, 2, 3)), Is.LessThan(1e-4f), "出した後は追従しない");
            Assert.That(Quaternion.Angle(instance.rotation, Quaternion.Euler(0, 90, 0)), Is.LessThan(.01f));
        }

        [Test]
        public void FollowsOriginOnlyForFollowDuration()
        {
            _effect.FollowDuration = .5f;
            _effect.IsFacingDirection = true;
            PlayOnce(Vector3.forward);
            var instance = _effect.GetInstance(0);

            // 出したフレームは時間を進めない。
            _effect.UpdateInstances(1, _origin.transform, Vector3.forward, Vector3.up);
            _origin.transform.position = new Vector3(5, 0, 0);
            _effect.UpdateInstances(.3f, _origin.transform, Vector3.right, Vector3.up);
            Assert.That(Vector3.Distance(instance.position, new Vector3(5, 0, 0)), Is.LessThan(1e-4f), "追従する時間の間は位置を合わせる");
            Assert.That(Vector3.Angle(instance.forward, Vector3.right), Is.LessThan(.01f), "追従する時間の間は向きも合わせる");

            _origin.transform.position = new Vector3(6, 0, 0);
            _effect.UpdateInstances(.3f, _origin.transform, Vector3.right, Vector3.up);
            Assert.That(Vector3.Distance(instance.position, new Vector3(6, 0, 0)), Is.LessThan(1e-4f));

            // 合計0.6秒で0.5秒を過ぎたため、ここからは固定する。
            _origin.transform.position = new Vector3(20, 0, 0);
            _effect.UpdateInstances(.3f, _origin.transform, Vector3.back, Vector3.up);
            Assert.That(Vector3.Distance(instance.position, new Vector3(6, 0, 0)), Is.LessThan(1e-4f), "時間が過ぎたらその場に固定する");
            Assert.That(Vector3.Angle(instance.forward, Vector3.right), Is.LessThan(.01f));
        }

        [Test]
        public void ZeroFollowDurationFixesImmediately()
        {
            PlayOnce(Vector3.forward);
            _effect.UpdateInstances(0, _origin.transform, Vector3.forward, Vector3.up);
            _origin.transform.position = new Vector3(5, 0, 0);
            _effect.UpdateInstances(.1f, _origin.transform, Vector3.forward, Vector3.up);
            Assert.That(Vector3.Distance(_effect.GetInstance(0).position, new Vector3(1, 2, 3)), Is.LessThan(1e-4f));
        }

        [Test]
        public void FinishedEffectsAreCleanedUpExceptOneForReuse()
        {
            PlayOnce(Vector3.forward);
            PlayOnce(Vector3.forward);
            PlayOnce(Vector3.forward);
            Assert.That(_effect.InstanceCount, Is.EqualTo(3));
            var first = _effect.GetInstance(0).gameObject;
            // 出したフレームは片付けない。
            _effect.UpdateInstances(0, _origin.transform, Vector3.forward, Vector3.up);
            Assert.That(_effect.InstanceCount, Is.EqualTo(3));

            // 再生を終えた状態にする。
            for (int i = 0; i < _effect.InstanceCount; i++)
                _effect.GetInstance(i).GetComponent<ParticleSystem>().Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _effect.UpdateInstances(0, _origin.transform, Vector3.forward, Vector3.up);
            Assert.That(_effect.InstanceCount, Is.EqualTo(1), "次に使う1つだけ残して破棄する");
            Assert.That(_effect.GetInstance(0).gameObject.activeSelf, Is.False, "残した分は非表示にする");

            PlayOnce(Vector3.forward);
            Assert.That(_effect.InstanceCount, Is.EqualTo(1), "残した分を使い回す");
            Assert.That(_effect.GetInstance(0).gameObject.activeSelf, Is.True, "使い回す時は表示に戻す");
            Assert.That(_effect.GetInstance(0).gameObject, Is.SameAs(first));
        }

        [Test]
        public void PlayOnceKeepsEarlierEffectPlaying()
        {
            PlayOnce(Vector3.forward);
            _origin.transform.position = new Vector3(10, 0, 0);
            PlayOnce(Vector3.forward);
            Assert.That(_effect.InstanceCount, Is.EqualTo(2), "再生中の前のエフェクトは止めずに別に出す");
            Assert.That(Vector3.Distance(_effect.GetInstance(0).position, new Vector3(1, 2, 3)), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(_effect.GetInstance(1).position, new Vector3(10, 0, 0)), Is.LessThan(1e-4f));
            Assert.That(_effect.IsPlaying, Is.False, "1回だけの再生はループの再生状態に含めない");
        }

        [Test]
        public void LoopRespawnsEachCycleWithCurrentDirection()
        {
            _effect.IsFacingDirection = true;
            _effect.IsPitchFollowed = true;
            UpdateLoop(true, 0, Vector3.right);
            Assert.That(_effect.IsPlaying, Is.True);
            Assert.That(_effect.InstanceCount, Is.EqualTo(1), "始めた時に1回分を出す");

            UpdateLoop(true, .5f, Vector3.back);
            Assert.That(_effect.InstanceCount, Is.EqualTo(1), "1周期（1秒）が過ぎるまでは出さない");
            Assert.That(Vector3.Angle(_effect.GetInstance(0).forward, Vector3.right), Is.LessThan(.01f), "出した後は向きを変えない");

            _origin.transform.position = new Vector3(10, 0, 0);
            UpdateLoop(true, .6f, Vector3.forward);
            Assert.That(_effect.InstanceCount, Is.EqualTo(2), "1周期ごとに出し直す");
            Assert.That(Vector3.Angle(_effect.GetInstance(0).forward, Vector3.right), Is.LessThan(.01f));
            Assert.That(Vector3.Distance(_effect.GetInstance(0).position, new Vector3(1, 2, 3)), Is.LessThan(1e-4f));
            Assert.That(Vector3.Angle(_effect.GetInstance(1).forward, Vector3.forward), Is.LessThan(.01f), "その時の向きを写す");
            Assert.That(Vector3.Distance(_effect.GetInstance(1).position, new Vector3(10, 0, 0)), Is.LessThan(1e-4f), "その時の位置を写す");
        }

        [Test]
        public void StopLoopKeepsPlayedEffects()
        {
            UpdateLoop(true, 0, Vector3.forward);
            UpdateLoop(false, 5, Vector3.forward);
            Assert.That(_effect.IsPlaying, Is.False);
            Assert.That(_effect.InstanceCount, Is.EqualTo(1), "止めても出ているエフェクトは最後まで残す");

            UpdateLoop(true, 0, Vector3.forward);
            Assert.That(_effect.IsPlaying, Is.True);
        }

        [Test]
        public void SpawnMatchesRadiusDurationAndDirection()
        {
            _effect.IsScaledToRadius = true;
            _effect.BaseRadius = 17;
            _effect.IsSpeedMatchedToDuration = true;
            _effect.BaseDuration = 1.5f;
            _effect.IsFacingDirection = true;
            PlayOnce(Quaternion.Euler(30, 0, 0) * Vector3.forward);
            var instance = _effect.GetInstance(0);
            Assert.That(instance.localScale.x, Is.EqualTo(.5f).Within(1e-4f));
            var particle = instance.GetComponent<ParticleSystem>();
            Assert.That(particle.main.simulationSpeed, Is.EqualTo(.5f).Within(1e-4f));
            Assert.That(particle.main.loop, Is.False, "1回分だけ再生する");
            var source = _prefab.GetComponent<ParticleSystem>().main;
            Assert.That(source.simulationSpeed, Is.EqualTo(1).Within(1e-4f), "元のPrefabは書き換えない");
            Assert.That(source.loop, Is.True, "元のPrefabは書き換えない");
            // 上下の傾きは無視して、水平方向だけを向く。
            Assert.That(Vector3.Angle(instance.forward, Vector3.forward), Is.LessThan(.01f));
        }

        [Test]
        public void SpawnFollowsPitchWhenEnabled()
        {
            _effect.IsFacingDirection = true;
            _effect.IsPitchFollowed = true;
            Vector3 forward = Quaternion.Euler(30, 90, 0) * Vector3.forward;
            PlayOnce(forward);
            Assert.That(Vector3.Angle(_effect.GetInstance(0).forward, forward), Is.LessThan(.01f), "上下の傾きも含めて同じ向きになる");
        }

        [Test]
        public void SpawnKeepsPrefabValuesWhenOptionsAreOff()
        {
            var main = _prefab.GetComponent<ParticleSystem>().main;
            main.simulationSpeed = 2;
            _prefab.transform.localScale = new Vector3(2, 1, 3);
            _prefab.transform.localRotation = Quaternion.Euler(0, 45, 0);
            PlayOnce(Vector3.forward);
            var instance = _effect.GetInstance(0);
            Assert.That(instance.localScale, Is.EqualTo(new Vector3(2, 1, 3)), "Prefabの拡大率のまま");
            Assert.That(Quaternion.Angle(instance.rotation, Quaternion.Euler(0, 135, 0)), Is.LessThan(.01f), "スキャン中心の子だった時と同じ向き");
            Assert.That(instance.GetComponent<ParticleSystem>().main.simulationSpeed, Is.EqualTo(2).Within(1e-4f), "Prefabに設定された速さのまま");
        }

        [Test]
        public void ReleaseDestroysCreatedEffects()
        {
            PlayOnce(Vector3.forward);
            var instance = _effect.GetInstance(0).gameObject;
            _effect.Release();
            Assert.That(_effect.InstanceCount, Is.Zero);
            Assert.That(instance == null, Is.True);
        }

        [Test]
        public void DoesNothingWithoutPrefab()
        {
            _effect.Prefab = null;
            UpdateLoop(true, 0, Vector3.forward);
            PlayOnce(Vector3.forward);
            Assert.That(_effect.IsPlaying, Is.False);
            Assert.That(_effect.InstanceCount, Is.Zero);
        }
    }
}
