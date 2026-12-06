using UnityEngine;
using System;
using System.Collections.Generic;
using UnityEngine.SceneManagement;
using MiraiSozo.Options;
using Aura.Entities;
using Aura.PlayerControl;
using Aura.UI;

namespace Aura.Core
{
    [DefaultExecutionOrder(-600)]
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("UI Reference")]
        [Tooltip("ポーズメニューのCanvasやパネル（Prefabまたはシーン上のオブジェクト）")]
        [SerializeField] private GameObject _menuUI;

        private GameObject _currentMenuUI;

        [Header("Player")]
        [Tooltip("プレイヤーのプレハブ")]
        [SerializeField] private GameObject _playerPrefab;

        [Header("Player UI")]
        [Tooltip("プレイヤーUIのプレハブ (PF_UICanvas)")]
        [SerializeField] private GameObject _playerUI;

        private GameObject _currentPlayerUI;

        private bool _isPaused = false;
        private readonly HashSet<object> _pauseBlockers = new HashSet<object>();

        public bool IsPaused => _isPaused;
        public GameObject MenuUI => _currentMenuUI;

        /// <summary>
        /// 現在ポーズ／オプションメニューを開ける状態か（ブロッカーが1つでも登録されている場合は false）
        /// </summary>
        public bool CanPause
        {
            get
            {
                CleanupDestroyedPauseBlockers();
                return _pauseBlockers.Count == 0;
            }
        }

        /// <summary>
        /// 現在シーン上に存在するプレイヤーの参照
        /// </summary>
        public Player CurrentPlayer { get; private set; }

        /// <summary>
        /// プレイヤーがスポーン（またはシーン内で検出）されたときに発火するイベント
        /// </summary>
        public static event Action<Player> OnPlayerSpawned;

        //ポーズ前の状態保存
        private float _resumeTimeScale = 1f;
        private CursorLockMode _resumeCursorLock = CursorLockMode.Locked;
        private bool _resumeCursorVisible = false;
        private bool _resumePlayerEnabled = true;
        private bool _resumeUIEnabled = false;

        //ゲームで使用する用のInput
        public static InputSystem_Actions Actions { get; private set; }

        public static event Action ActionsChanged;

        private void Awake()
        {
            // PF_GameManager の子に PlayerStart が置かれているシーンで、
            // DontDestroyOnLoad への連れ去りや重複破棄時の道連れ消滅を防ぐため先にシーンルートへ切り離す
            DetachChildPlayerStarts();

            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
                InitializeMenuUI();
                Actions = new InputSystem_Actions();
                Actions.Enable();
                ActionsChanged?.Invoke();
                SceneManager.sceneLoaded += OnSceneLoaded;
            }
            else
            {
                Destroy(gameObject);
                return;
            }

        }

        private void DetachChildPlayerStarts()
        {
            PlayerStart[] childStarts = GetComponentsInChildren<PlayerStart>(true);
            for (int i = 0; i < childStarts.Length; i++)
            {
                childStarts[i].transform.SetParent(null, true);
            }
        }

        private void InitializeMenuUI()
        {
            if (_menuUI == null) return;

            // シーン上のオブジェクトではなくPrefabアセットが設定されている場合は、GameManagerの子として自動生成する
            if (!_menuUI.scene.IsValid())
            {
                _currentMenuUI = Instantiate(_menuUI, transform);
            }
            else
            {
                _currentMenuUI = _menuUI;
            }
        }

        private void OnDestroy()
        {
            if(Instance == this)
            {
                SceneManager.sceneLoaded -= OnSceneLoaded;
                Actions?.Disable();
                Actions?.Dispose();
                Actions = null;
                ActionsChanged?.Invoke();
                _pauseBlockers.Clear();
                _currentMenuUI = null;
                CurrentPlayer = null;
                Instance = null;
            }
        }

        /// <summary>
        /// ポーズ／オプション起動の禁止要因を登録する
        /// </summary>
        /// <param name="blocker">禁止を要求するオブジェクト（通常は this）</param>
        /// <param name="forceResumeIfPaused">すでにポーズ中の場合に即座にポーズを解除するか</param>
        public void AddPauseBlocker(object blocker, bool forceResumeIfPaused = false)
        {
            if (blocker == null) return;
            _pauseBlockers.Add(blocker);
            if (forceResumeIfPaused && _isPaused)
            {
                CompleteResumePause();
            }
        }

        /// <summary>
        /// ポーズ／オプション起動の禁止要因を解除する
        /// </summary>
        /// <param name="blocker">登録時に渡したオブジェクト</param>
        public void RemovePauseBlocker(object blocker)
        {
            if (blocker == null) return;
            _pauseBlockers.Remove(blocker);
        }

        private void CleanupDestroyedPauseBlockers()
        {
            if (_pauseBlockers.Count == 0) return;
            _pauseBlockers.RemoveWhere(b => b == null || (b is UnityEngine.Object unityObj && unityObj == null));
        }

        private void TrySpawnPlayer(Scene targetScene)
        {
            // 対象シーン以外の参照が残っていた場合はリセット
            if (CurrentPlayer != null && CurrentPlayer.gameObject.scene != targetScene)
            {
                CurrentPlayer = null;
            }

            // 1. 対象シーン内にすでにPlayerが配置されている場合はそれを取得して通知（重複スポーン防止＆テストシーン対応）
            if (CurrentPlayer == null)
            {
                CurrentPlayer = FindPlayerInScene(targetScene);
            }
            if (CurrentPlayer != null)
            {
                EnableGameplayInput();
                TrySpawnPlayerUI(targetScene);
                OnPlayerSpawned?.Invoke(CurrentPlayer);
                return;
            }

            // 2. 対象シーン内のプレイヤースタートを検索して新規スポーン（DontDestroyOnLoad 等は除外）
            PlayerStart firstStart = FindPlayerStartInScene(targetScene);
            if (firstStart == null) return;

            if (_playerPrefab == null)
            {
                Debug.LogError("PlayerPrefabが設定されていません");
                return;
            }

            GameObject playerObj = Instantiate(_playerPrefab, firstStart.transform.position, firstStart.transform.rotation);
            if (playerObj.TryGetComponent(out Player player))
            {
                CurrentPlayer = player;
                EnableGameplayInput();
                TrySpawnPlayerUI(targetScene);
                OnPlayerSpawned?.Invoke(player);
            }
        }

        private static Player FindPlayerInScene(Scene targetScene)
        {
            Player[] players = FindObjectsByType<Player>(FindObjectsSortMode.None);
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] != null && players[i].gameObject.scene == targetScene)
                {
                    return players[i];
                }
            }
            return null;
        }

        private static PlayerStart FindPlayerStartInScene(Scene targetScene)
        {
            PlayerStart[] starts = FindObjectsByType<PlayerStart>(FindObjectsSortMode.None);
            for (int i = 0; i < starts.Length; i++)
            {
                if (starts[i] != null && starts[i].gameObject.scene == targetScene)
                {
                    return starts[i];
                }
            }
            return null;
        }

        private void EnableGameplayInput()
        {
            if (Actions == null || _isPaused) return;
            // UIシーン（ステージセレクト等）からステージへ遷移した際、Player入力を確実に復帰させる
            Actions.UI.Disable();
            Actions.Player.Enable();
        }

        private void TrySpawnPlayerUI(Scene targetScene)
        {
            if (_currentPlayerUI != null && _currentPlayerUI.scene != targetScene)
            {
                _currentPlayerUI = null;
            }

            // すでに生成済み、または対象シーン内に直接配置されている場合は重複生成しない
            if (_currentPlayerUI != null) return;

            PlayerLifeUI[] existingUIs = FindObjectsByType<PlayerLifeUI>(FindObjectsSortMode.None);
            for (int i = 0; i < existingUIs.Length; i++)
            {
                if (existingUIs[i] != null && existingUIs[i].gameObject.scene == targetScene)
                {
                    _currentPlayerUI = existingUIs[i].transform.root.gameObject;
                    return;
                }
            }

            if (_playerUI == null)
            {
                Debug.LogWarning("PlayerUI (PF_UICanvas) が設定されていません");
                return;
            }

            _currentPlayerUI = Instantiate(_playerUI);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            CleanupDestroyedPauseBlockers();
            // ポーズ復帰がPlayer入力マップを上書きしないよう、先に即座にポーズ解除してからプレイヤー初期化を行う
            CompleteResumePause();
            TrySpawnPlayer(scene);
        }

        // Start is called once before the first execution of Update after the MonoBehaviour is created
        void Start()
        {
            TrySpawnPlayer(SceneManager.GetActiveScene());
        }

        // Update is called once per frame
        void Update()
        {
            if(Actions == null) return;

            // ポーズ入力の検出(Actions.All.Pause)
            if(Actions.All.Pause.triggered)
            {
                if(!_isPaused)
                {
                    Pause();
                }
                else
                {
                    //ポーズ中ならInGameOptionMenuにCancel処理を委譲
                    if(InGameOptionMenu.Instance != null && InGameOptionMenu.Instance.IsOpen)
                    {
                        InGameOptionMenu.Instance.HandlePause();
                    }
                    else
                    {
                        ResumePause();
                    }
                }
            }
        }

        public void Pause()
        {
            if (!CanPause || _isPaused || Actions == null) return;
            var menu = InGameOptionMenu.Instance;
            if (menu != null && menu.BoundCanvas == null) return;
            CacheResumeState();

            _isPaused = true;
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            Actions.Player.Disable();
            Actions.UI.Enable();

            if (_currentMenuUI != null) _currentMenuUI.SetActive(true);
            if (menu != null) menu.OpenMenu();
        }

        private void CacheResumeState()
        {
            _resumeTimeScale = Time.timeScale;
            _resumeCursorLock = Cursor.lockState;
            _resumeCursorVisible = Cursor.visible;
            _resumePlayerEnabled = Actions.Player.enabled;
            _resumeUIEnabled = Actions.UI.enabled;
        }

        public void ResumePause()
        {
            if(!_isPaused || Actions == null) return;
            var menu = InGameOptionMenu.Instance;
            if (menu != null && menu.IsOpen)
            {
                menu.RequestClose(CompleteResumePause);
                return;
            }
            CompleteResumePause();
        }

        private void CompleteResumePause()
        {
            if (!_isPaused || Actions == null) return;
            _isPaused = false;
            Time.timeScale = _resumeTimeScale;
            Cursor.lockState = _resumeCursorLock;
            Cursor.visible = _resumeCursorVisible;

            if (_resumePlayerEnabled) Actions.Player.Enable(); else Actions.Player.Disable();
            // ステージセレクト等のUIシーンでポーズを閉じた際、UI入力が無効化されないよう元の状態を復元する
            if (_resumeUIEnabled) Actions.UI.Enable(); else Actions.UI.Disable();

            //UIの非表示
            if(InGameOptionMenu.Instance != null && InGameOptionMenu.Instance.IsOpen)
            {
                InGameOptionMenu.Instance.CloseMenu();
            }
            if (_currentMenuUI != null)
            {
                _currentMenuUI.SetActive(false);
            }
        }
    }
}
