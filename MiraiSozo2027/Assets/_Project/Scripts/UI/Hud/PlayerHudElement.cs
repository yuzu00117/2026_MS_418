using Aura.Core;
using Aura.Entities;
using UnityEngine;

namespace Aura.UI.Hud
{
    /// <summary>
    /// プレイヤーの状態を表示する HUD 部品の共通部分。
    /// シーンに出たプレイヤー（GameManager.OnPlayerSpawned）を自動で見つけ、BindPlayer / UnbindPlayer を呼ぶ。
    /// プレイヤーが出直した（死んで復活した）ときも、新しいプレイヤーに付け替える
    /// </summary>
    public abstract class PlayerHudElement : MonoBehaviour
    {
        /// <summary>今表示しているプレイヤー。まだ見つかっていなければ null</summary>
        protected Player TargetPlayer { get; private set; }

        protected virtual void OnEnable()
        {
            GameManager.OnPlayerSpawned += HandlePlayerSpawned;
            // 有効になり直したときは、もう出ているプレイヤーに付け直す（Start より後で無効→有効にされた場合）
            if (TargetPlayer == null)
            {
                TryBindExistingPlayer();
            }
        }

        protected virtual void OnDisable()
        {
            GameManager.OnPlayerSpawned -= HandlePlayerSpawned;
            SetPlayer(null);
        }

        protected virtual void Start()
        {
            // OnEnable の時点ではまだ GameManager やプレイヤーが出来ていないことがあるので、もう一度探す
            if (TargetPlayer == null)
            {
                TryBindExistingPlayer();
            }
        }

        private void TryBindExistingPlayer()
        {
            if (GameManager.Instance != null && GameManager.Instance.CurrentPlayer != null)
            {
                SetPlayer(GameManager.Instance.CurrentPlayer);
                return;
            }
            Player existing = FindAnyObjectByType<Player>();
            if (existing != null)
            {
                SetPlayer(existing);
            }
        }

        private void HandlePlayerSpawned(Player player)
        {
            SetPlayer(player);
        }

        private void SetPlayer(Player player)
        {
            if (TargetPlayer == player)
            {
                return;
            }
            if (TargetPlayer != null)
            {
                UnbindPlayer(TargetPlayer);
            }
            TargetPlayer = player;
            if (TargetPlayer != null)
            {
                BindPlayer(TargetPlayer);
            }
        }

        /// <summary>表示するプレイヤーが決まったときに呼ばれる。イベントの購読などをする</summary>
        protected abstract void BindPlayer(Player player);

        /// <summary>表示していたプレイヤーから離れるときに呼ばれる。BindPlayer でした購読を解除する</summary>
        protected abstract void UnbindPlayer(Player player);
    }
}
