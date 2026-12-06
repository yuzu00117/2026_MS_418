using System;
using UnityEngine;

namespace Aura.Collectibles
{
    /// <summary>
    /// ステージ内収集アイテムの仮取得状態をいつ維持・リセットするかの設定。
    /// StageManager の Inspector からステージ単位で簡単に切り替えられる。
    /// </summary>
    [Serializable]
    public class CollectibleRetentionSettings
    {
        [Tooltip("ON: プレイヤー死亡時（リスポーン／同ステージ再読み込み）に仮取得状態を維持する\nOFF: 死亡時に仮取得状態をリセットして再出現させる")]
        [SerializeField] private bool _keepOnDeath = true;

        [Tooltip("ON: 途中で別シーン（ステージセレクトやタイトル等）へ抜けた際に仮取得状態をリセットする")]
        [SerializeField] private bool _resetOnStageExit = true;

        public bool KeepOnDeath => _keepOnDeath;
        public bool ResetOnStageExit => _resetOnStageExit;
    }
}
