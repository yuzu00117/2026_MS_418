using UnityEngine;
using System;
using System.Collections.Generic;
using UnityEngine.SceneManagement;
using MiraiSozo.Options;
using Aura.Entities;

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

        /// <summary>
        /// シーンに出たプレイヤーを登録し、操作入力を有効にして OnPlayerSpawned で通知する（PlayerStart から呼ばれる）
        /// </summary>
        public void RegisterPlayer(Player player)
        {
            if (player == null) return;
            CurrentPlayer = player;
            EnableGameplayInput();
            OnPlayerSpawned?.Invoke(player);
        }

        private void EnableGameplayInput()
        {
            if (Actions == null || _isPaused) return;
            // UIシーン（ステージセレクト等）からステージへ遷移した際、Player入力を確実に復帰させる
            Actions.UI.Disable();
            Actions.Player.Enable();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            CleanupDestroyedPauseBlockers();
            // ポーズ復帰がPlayer入力マップを上書きしないよう、PlayerStart.Start でプレイヤーが出る前にポーズ解除しておく
            CompleteResumePause();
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
