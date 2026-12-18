using NUnit.Framework;
using UnityEngine;
namespace Aura.Echolocation.Tests
{
    public sealed class EchoHiddenHintTests
    {
        static EchoHiddenHintSettings CreateFade()
        {
            var settings = new EchoHiddenHintSettings { Mode = EchoHiddenHintMode.HeatHaze, IsDistanceFadeEnabled = true, FullDistance = 2, FadeStartDistance = 12 };
            settings.Near.Intensity = 1;
            settings.Far.Intensity = 0;
            return settings;
        }

        [Test]
        public void WithoutDistanceFadeAlwaysUsesNear()
        {
            var settings = CreateFade();
            settings.IsDistanceFadeEnabled = false;
            Assert.That(settings.GetLook(100).Intensity, Is.EqualTo(1));
        }

        [Test]
        public void ChangesLinearlyBetweenTheTwoDistances()
        {
            var settings = CreateFade();
            Assert.That(settings.GetLook(20).Intensity, Is.EqualTo(0));
            Assert.That(settings.GetLook(12).Intensity, Is.EqualTo(0));
            Assert.That(settings.GetLook(7).Intensity, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(settings.GetLook(2).Intensity, Is.EqualTo(1));
            Assert.That(settings.GetLook(0).Intensity, Is.EqualTo(1));
        }

        [Test]
        public void CurveShapesTheChange()
        {
            var settings = CreateFade();
            // 変化が始まってもしばらく薄いままにする、急に濃くなるカーブ。
            settings.Curve = new AnimationCurve(new Keyframe(0, 0), new Keyframe(0.5f, 0.1f), new Keyframe(1, 1));
            Assert.That(settings.GetLook(7).Intensity, Is.EqualTo(0.1f).Within(1e-3f));
        }

        [Test]
        public void ReversedDistancesSwitchAtFullDistance()
        {
            var settings = CreateFade();
            settings.FadeStartDistance = 1;
            Assert.That(settings.GetLook(2).Intensity, Is.EqualTo(1));
            Assert.That(settings.GetLook(2.1f).Intensity, Is.EqualTo(0));
        }

        [Test]
        public void IsVisibleWhenOnlyFarIsVisible()
        {
            var settings = CreateFade();
            settings.Near.Intensity = 0;
            settings.Far.Intensity = 0.3f;
            Assert.That(settings.IsVisible, Is.True);
            settings.IsDistanceFadeEnabled = false;
            Assert.That(settings.IsVisible, Is.False);
        }

        [Test]
        public void LegacyAppearanceMovesToNear()
        {
            // 距離で変える前のタグは、見た目を直接持っていた。
            const string legacy = "{\"_mode\":3,\"_color\":{\"r\":1,\"g\":0,\"b\":0,\"a\":1},\"_intensity\":0.8,\"_scale\":2,\"_speed\":3,\"_rainbow\":0.1}";
            var settings = new EchoHiddenHintSettings();
            JsonUtility.FromJsonOverwrite(legacy, settings);
            Assert.That(settings.Mode, Is.EqualTo(EchoHiddenHintMode.Shimmer));
            Assert.That(settings.Near.Color, Is.EqualTo(Color.red));
            Assert.That(settings.Near.Intensity, Is.EqualTo(0.8f));
            Assert.That(settings.Near.Scale, Is.EqualTo(2));
            Assert.That(settings.Near.Speed, Is.EqualTo(3));
            Assert.That(settings.Near.Rainbow, Is.EqualTo(0.1f));
            // 移した後は距離で変えないため、今までと同じ見え方になる。
            Assert.That(settings.IsDistanceFadeEnabled, Is.False);
            // 保存し直して読み込んでも、移した値を古い値で上書きしない。
            settings.Near.Intensity = 0.2f;
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(settings), settings);
            Assert.That(settings.Near.Intensity, Is.EqualTo(0.2f));
        }

        [Test]
        public void DistanceFollowsRotatedLongObject()
        {
            // 長さ10の細長い棒を45度回すと、世界の軸にそろえた箱は約7x7に膨らむ。
            var bounds = new Bounds(Vector3.zero, new Vector3(10, 0.2f, 0.2f));
            var localToWorld = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(0, 45, 0), Vector3.one);
            // 棒から離れた、膨らんだ箱の角の近く。
            var point = new Vector3(3, 0, 3);
            Assert.That(EchoHiddenHintDistance.FromLocalBounds(localToWorld, bounds, point), Is.EqualTo(Mathf.Sqrt(18) - 0.1f).Within(1e-3f));
            // 棒の真上は、棒までの距離。
            Assert.That(EchoHiddenHintDistance.FromLocalBounds(localToWorld, bounds, new Vector3(0, 2, 0)), Is.EqualTo(1.9f).Within(1e-4f));
            // 中にいるときは0。
            Assert.That(EchoHiddenHintDistance.FromLocalBounds(localToWorld, bounds, Vector3.zero), Is.EqualTo(0));
        }

        [Test]
        public void CopyNearToFarCopiesOwnNear()
        {
            var settings = CreateFade();
            settings.Near.Color = Color.green;
            settings.Near.Scale = 3;
            settings.CopyNearToFar();
            Assert.That(settings.Far.Color, Is.EqualTo(Color.green));
            Assert.That(settings.Far.Scale, Is.EqualTo(3));
            Assert.That(settings.Far.Intensity, Is.EqualTo(1));
            // 写した後は別の見た目として変えられる。
            settings.Far.Intensity = 0.2f;
            Assert.That(settings.Near.Intensity, Is.EqualTo(1));
        }

        [Test]
        public void HiddenWhileIrradiatedByDefault()
        {
            var settings = new EchoHiddenHintSettings();
            Assert.That(settings.GetMaterializationWeight(EchoMaterializationState.Transparent, 0.5f), Is.EqualTo(1));
            Assert.That(settings.GetMaterializationWeight(EchoMaterializationState.Irradiated, 0.5f), Is.EqualTo(0));
            Assert.That(settings.GetMaterializationWeight(EchoMaterializationState.Materialized, 1), Is.EqualTo(0));
        }

        [Test]
        public void FadesTowardMaterializationWhileIrradiated()
        {
            var settings = new EchoHiddenHintSettings { IsShownWhileIrradiated = true };
            Assert.That(settings.GetMaterializationWeight(EchoMaterializationState.Transparent, 0), Is.EqualTo(1));
            Assert.That(settings.GetMaterializationWeight(EchoMaterializationState.Irradiated, 0.25f), Is.EqualTo(0.75f).Within(1e-5f));
            Assert.That(settings.GetMaterializationWeight(EchoMaterializationState.Irradiated, 1), Is.EqualTo(0));
            // 照射をやめて透明に戻っても、たまった分だけ薄いまま（状態が変わる瞬間に濃さが跳ねない）。
            Assert.That(settings.GetMaterializationWeight(EchoMaterializationState.Transparent, 0.25f), Is.EqualTo(0.75f).Within(1e-5f));
            Assert.That(settings.GetMaterializationWeight(EchoMaterializationState.Materialized, 1), Is.EqualTo(0));
        }

        [Test]
        public void KeepsFullWhileIrradiatedWithoutFade()
        {
            var settings = new EchoHiddenHintSettings { IsShownWhileIrradiated = true, IsFadedTowardMaterialization = false };
            Assert.That(settings.GetMaterializationWeight(EchoMaterializationState.Irradiated, 0.9f), Is.EqualTo(1));
            Assert.That(settings.GetMaterializationWeight(EchoMaterializationState.Materialized, 1), Is.EqualTo(0));
        }

        [Test]
        public void ScaleIntensityKeepsOtherValues()
        {
            var look = new EchoHiddenHintLook(Color.red, 0.8f, 2, 3, 0.5f).ScaleIntensity(0.5f);
            Assert.That(look.Intensity, Is.EqualTo(0.4f).Within(1e-5f));
            Assert.That(look.Color, Is.EqualTo(Color.red));
            Assert.That(look.Scale, Is.EqualTo(2));
        }

        [Test]
        public void CopyIsIndependent()
        {
            var original = CreateFade();
            var copy = original.Copy();
            copy.Near.Intensity = 0.1f;
            copy.Curve.MoveKey(1, new Keyframe(1, 0.5f));
            Assert.That(original.Near.Intensity, Is.EqualTo(1));
            Assert.That(original.Curve.Evaluate(1), Is.EqualTo(1));
        }
    }
}
