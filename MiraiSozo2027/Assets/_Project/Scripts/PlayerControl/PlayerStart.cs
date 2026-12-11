using UnityEngine;
using UnityEngine.SceneManagement;
using Aura.Core;
using Aura.Entities;
using Aura.UI;

namespace Aura.PlayerControl
{
    /// <summary>
    /// シーン開始時に、自分の位置へプレイヤーとプレイヤーUIを出す。
    /// PF_PlayerStart としてプレイヤーが必要なシーンにだけ置く（タイトル画面などには置かない）。
    /// </summary>
    // 他の部品の Start より先にプレイヤーを出し、Start 内で CurrentPlayer を参照できるようにする（GameManager の -600 より後）
    [DefaultExecutionOrder(-500)]
    public class PlayerStart : MonoBehaviour
    {
        [Header("Player")]
        [Tooltip("プレイヤーのプレハブ")]
        [SerializeField] private GameObject _playerPrefab;

        [Header("Player UI")]
        [Tooltip("プレイヤーUIのプレハブ (PF_UICanvas)")]
        [SerializeField] private GameObject _playerUI;

        // シーン読み込み通知で GameManager がポーズを解除した後に動くよう、Awake ではなく Start で出す
        private void Start()
        {
            Scene scene = gameObject.scene;

            // シーンにすでに Player が置かれている場合はそれを使う（重複スポーン防止＆テストシーン対応、複数の PlayerStart がある場合も1体だけ）
            Player player = FindInScene<Player>(scene);
            if (player == null)
            {
                player = SpawnPlayer();
                if (player == null) return;
            }

            if (FindInScene<PlayerLifeUI>(scene) == null)
            {
                SpawnPlayerUI();
            }

            if (GameManager.Instance != null)
            {
                GameManager.Instance.RegisterPlayer(player);
            }
        }

        private Player SpawnPlayer()
        {
            if (_playerPrefab == null)
            {
                Debug.LogError("PlayerPrefabが設定されていません");
                return null;
            }

            GameObject playerObj = Instantiate(_playerPrefab, transform.position, transform.rotation);
            return playerObj.TryGetComponent(out Player player) ? player : null;
        }

        private void SpawnPlayerUI()
        {
            if (_playerUI == null)
            {
                Debug.LogWarning("PlayerUI (PF_UICanvas) が設定されていません");
                return;
            }

            Instantiate(_playerUI);
        }

        private static T FindInScene<T>(Scene targetScene) where T : Component
        {
            T[] found = FindObjectsByType<T>(FindObjectsSortMode.None);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] != null && found[i].gameObject.scene == targetScene)
                {
                    return found[i];
                }
            }
            return null;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(transform.position + Vector3.up * 1f,
                                new Vector3(0.6f, 2f, 0.6f));
            Gizmos.color = Color.blue;
            Gizmos.DrawRay(transform.position + Vector3.up * 1f, transform.forward * 1.5f);
        }
    }
}
