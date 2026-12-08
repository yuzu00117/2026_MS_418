using System;
using UnityEngine;

namespace Aura.Echolocation
{
    /// <summary>通常の描画を隠す対象が、照射によって実体化するまでの条件。</summary>
    [Serializable]
    public sealed class EchoMaterializationSettings : ISerializationCallbackReceiver
    {
        private const float DefaultRequiredSeconds = 1;
        private const float DefaultDecaySpeed = 1;
        private const float DefaultRevertSeconds = 5;
        private const float MaximumSeconds = 3600;
        private const float MaximumDecaySpeed = 100;

        [SerializeField, Min(0), Tooltip("この秒数エコーを当て続けると実体化します。0なら当たった瞬間に実体化します。")]
        private float _requiredSeconds = DefaultRequiredSeconds;
        [SerializeField, Tooltip("実体化する前に照射が途切れたときの、蓄積した照射時間の扱い。")]
        private EchoIrradiationInterruptionMode _interruptionMode = EchoIrradiationInterruptionMode.Reset;
        [SerializeField, Min(0), Tooltip("照射していない1秒あたりに減らす照射時間（秒）。1なら当てた時間と同じ速さで減ります。")]
        private float _decaySpeed = DefaultDecaySpeed;
        [SerializeField, Tooltip("実体化した後、エコーが当たらなくなったときの扱い。")]
        private EchoMaterializedPersistenceMode _persistenceMode = EchoMaterializedPersistenceMode.Permanent;
        [SerializeField, Min(0), Tooltip("最後にエコーが当たってからこの秒数で透明に戻ります。")]
        private float _revertSeconds = DefaultRevertSeconds;
        [SerializeField, Tooltip("透明な間、自身と子のColliderを有効にします。子EchoTargetの所有物は対象外です。")]
        private bool _isColliderEnabledWhileTransparent = true;
        [SerializeField, Tooltip("照射中（透明から実体化へ移る途中）、自身と子のColliderを有効にします。子EchoTargetの所有物は対象外です。")]
        private bool _isColliderEnabledWhileIrradiated = true;
        [SerializeField, Tooltip("実体化している間、自身と子のColliderを有効にします。子EchoTargetの所有物は対象外です。")]
        private bool _isColliderEnabledWhileMaterialized = true;
        // 状態ごとの設定に分ける前の項目。読み込んだときに上の3つへ移し、以後は常にfalseのまま保存する。
        [SerializeField, HideInInspector]
        private bool _isColliderDisabledWhileTransparent;

        public float RequiredSeconds { get => Sanitize(_requiredSeconds, MaximumSeconds); set => _requiredSeconds = value; }
        public EchoIrradiationInterruptionMode InterruptionMode { get => _interruptionMode; set => _interruptionMode = value; }
        public float DecaySpeed { get => Sanitize(_decaySpeed, MaximumDecaySpeed); set => _decaySpeed = value; }
        public EchoMaterializedPersistenceMode PersistenceMode { get => _persistenceMode; set => _persistenceMode = value; }
        public float RevertSeconds { get => Sanitize(_revertSeconds, MaximumSeconds); set => _revertSeconds = value; }
        public bool IsColliderEnabledWhileTransparent { get => _isColliderEnabledWhileTransparent; set => _isColliderEnabledWhileTransparent = value; }
        public bool IsColliderEnabledWhileIrradiated { get => _isColliderEnabledWhileIrradiated; set => _isColliderEnabledWhileIrradiated = value; }
        public bool IsColliderEnabledWhileMaterialized { get => _isColliderEnabledWhileMaterialized; set => _isColliderEnabledWhileMaterialized = value; }

        /// <summary>その状態のときに当たり判定を有効にするか。</summary>
        public bool IsColliderEnabled(EchoMaterializationState state) => state switch
        {
            EchoMaterializationState.Transparent => _isColliderEnabledWhileTransparent,
            EchoMaterializationState.Irradiated => _isColliderEnabledWhileIrradiated,
            _ => _isColliderEnabledWhileMaterialized
        };

        public EchoMaterializationSettings Copy() => (EchoMaterializationSettings)MemberwiseClone();

        void ISerializationCallbackReceiver.OnBeforeSerialize() { }

        // 旧項目は「実体化するまで無効」の意味だったため、透明と照射中だけを当たらない設定にして同じ動きを保つ。
        // 旧項目が無い（false）アセットでは、新しい項目の初期値（すべて当たる）がそのまま使われる。
        void ISerializationCallbackReceiver.OnAfterDeserialize() => MigrateLegacyCollider();

        /// <summary>状態ごとの設定に分ける前の項目を移す。移した後は旧項目をfalseにする。</summary>
        public void MigrateLegacyCollider()
        {
            if (!_isColliderDisabledWhileTransparent) return;
            _isColliderDisabledWhileTransparent = false;
            _isColliderEnabledWhileTransparent = false;
            _isColliderEnabledWhileIrradiated = false;
            _isColliderEnabledWhileMaterialized = true;
        }

        static float Sanitize(float value, float max) => EchoTagColorRule.FiniteClamp(value, 0, max, 0);
    }
}
