using System;
using System.Collections;
using System.Collections.Generic;
using CorePublic.CurrencySystem;
using CorePublic.Helpers;
using CorePublic.Interfaces;
using CorePublic.SaveSystem;
using CorePublic.ScriptableObjects;
using UnityEngine;

namespace CorePublic.Managers
{
    [AddComponentMenu("*Reboot/Managers/Core Manager")]
    public sealed class CoreManager : BaseManager<CoreManager>
    {

        private static string LevelSaveKey = "GameLevel";
        private static string LastSavedGameStateKey = "LastSavedGameState";
        private static string IsFirstSessionKey = "IsFirstSession";

        [SerializeField] private bool saveEnabled = true;

        [Tooltip("If checked, start state will be triggered automatically when a level loaded")]
        [SerializeField]
        private bool autoStart = true;

        private ILevelTransition _levelTransition;

        public static GameStates LastSavedGameState
        {
            get => (GameStates)SaveStore.GetInt(LastSavedGameStateKey, (int)GameStates.Idle);
            set => SaveStore.SetInt(LastSavedGameStateKey, (int)value);
        }

        public GameStates GameState { get; private set; } = GameStates.Idle;

        /// <summary>
        /// True only while the level is being played (state InGame). <b>False while paused</b>,
        /// e.g. while the Settings panel is open. To ask "is this level still running",
        /// use <see cref="IsLevelInProgress"/>; to end a level, just call <see cref="WinGame"/>
        /// or <see cref="LostGame(Enum)"/> without checking this first.
        /// </summary>
        public bool IsGameStarted => GameState == GameStates.InGame;

        /// <summary>True while a level is running, playing or paused (InGame or Pause).</summary>
        public bool IsLevelInProgress => GameState == GameStates.InGame || GameState == GameStates.Pause;

        private enum PendingResult
        {
            None,
            Win,
            Lost
        }

        private PendingResult _pendingResult = PendingResult.None;
        private Enum _pendingLostReason;

        /// <summary>
        /// True when a win or loss was called while the game was paused. It's applied on
        /// resume (when the last pause owner calls <see cref="RemovePause"/>), and dropped by
        /// <see cref="ExitGame"/> or a new start.
        /// </summary>
        public bool HasPendingResult => _pendingResult != PendingResult.None;

        // Everyone holding a pause (see AddPause). The level stays paused while this isn't empty.
        private readonly HashSet<object> _pauseOwners = new HashSet<object>();

        /// <summary>The transition the game registered, or null (the next level loads directly).</summary>
        public ILevelTransition LevelTransition => _levelTransition;

        private bool _hasLevelManager;

        public float GameMoney
        {
            get
            {
                var currency = GetMainCurrency();
                if (currency == null)
                {
                    Debug.LogError("Currency is not found in the currency data");
                    return 0;
                }

                return currency.Value;
            }
            private set
            {
                var currency = GetMainCurrency();
                if (currency == null)
                {
                    Debug.LogError("Currency is not found in the currency data");
                    return;
                }

                currency.Earn(value - currency.Value);
            }
        }


        public int Level => GameLevel;

        // The level that was just won, while it is still on screen; null otherwise.
        private int? _wonLevel;

        /// <summary>
        /// The level to show in the UI (0-based, like <see cref="Level"/>). After a win, <see cref="Level"/> may go up
        /// (and be saved) while the player still looks at the level they won: this stays on that level until it is
        /// unloaded or the next one starts.
        /// </summary>
        public int DisplayLevel => _wonLevel ?? GameLevel;

        public static int GameLevel
        {
            get => SaveStore.GetInt(LevelSaveKey, 0);
            private set
            {
                SaveStore.SetInt(LevelSaveKey, value);
                SaveStore.Save();
            }
        }

        public static bool IsFirstSession
        {
            get => PlayerPrefsX.GetBool(IsFirstSessionKey, true);
            private set => PlayerPrefsX.SetBool(IsFirstSessionKey, value);
        }

        /// <summary>
        /// The number of times the game has been lost in current level.
        /// </summary>
        public int LostCounter
        {
            get => SaveStore.GetInt("LostCounter", 0);
            private set => SaveStore.SetInt("LostCounter", value);
        }

        public int ReviveCounter { get; private set; }

        protected override void Awake()
        {
            base.Awake();

            Screen.orientation = ScreenOrientation.Portrait;
            QualitySettings.vSyncCount = 0;
        }

        private IEnumerator Start()
        {
            _hasLevelManager = LevelManager.Request();
            GlobalActions.OnLevelDestroyed += ClearWonLevel;
            SaveStore.DataReplaced += OnSaveReplaced;

            if (autoStart)
            {
                if (_hasLevelManager)
                    GlobalActions.OnNewLevelLoaded += StartGameNextFrame;
                else
                {
                    yield return null;
                    GlobalActions.OnLevelChanged += StartGameNextFrame;
                    GlobalActions.OnGameRestarted += StartGameNextFrame;
                    StartGameNextFrame();
                }
            }
        }


        public new void OnDestroy()
        {
            base.OnDestroy();
            GlobalActions.OnLevelDestroyed -= ClearWonLevel;
            SaveStore.DataReplaced -= OnSaveReplaced;
            if (!saveEnabled)
                SaveStore.ClearProgress(false);

            if (autoStart)
            {
                if (_hasLevelManager)
                    GlobalActions.OnNewLevelLoaded -= StartGameNextFrame;
                else
                {
                    GlobalActions.OnLevelChanged -= StartGameNextFrame;
                    GlobalActions.OnGameRestarted -= StartGameNextFrame;
                }
            }

            IsFirstSession = false;
        }




        public void StartGame()
        {
            if (IsGameStarted)
            {
                Debug.LogError("Game is already started. You can not start the game after it is started already");
                return;
            }

            ClearPendingResult();
            _pauseOwners.Clear();
            ReviveCounter = 0;
            ClearWonLevel();
            GameState = GameStates.InGame;
            LastSavedGameState = GameState;
            GlobalActions.OnGameStarted?.Invoke();
        }

        private void StartGameNextFrame(int arg)
        {
            StartCoroutine(_StartGameNextFrame());
        }

        private void StartGameNextFrame()
        {
            StartCoroutine(_StartGameNextFrame());
        }

        private IEnumerator _StartGameNextFrame()
        {
            yield return null;
            StartGame();
        }

        /// <summary>
        /// Wins the level. While paused (e.g. Settings is open), the win is kept pending and
        /// applied when the game resumes, so the player sees it after closing the panel.
        /// Call it without checking <see cref="IsGameStarted"/> first: that is false while paused.
        /// </summary>
        public void WinGame()
        {
            if (GameState == GameStates.Pause)
            {
                SetPendingResult(PendingResult.Win, null);
                return;
            }

            if (GameState != GameStates.InGame)
            {
                Debug.LogError("Gameplay is not started you can not trigger win game action");
                return;
            }

            LostCounter = 0;
            // Before OnGameWin: its listeners may increase the level.
            _wonLevel = GameLevel;
            GameState = GameStates.Win;
            LastSavedGameState = GameState;
            GlobalActions.OnGameWin?.Invoke();
            GlobalActions.OnGameEnded?.Invoke();
        }

        public void LostGame()
        {
            LostGame(null);
        }

        /// <summary>
        /// Loses the level. While paused, the loss is kept pending and applied on resume,
        /// like <see cref="WinGame"/>.
        /// </summary>
        public void LostGame(Enum reason)
        {
            if (GameState == GameStates.Pause)
            {
                SetPendingResult(PendingResult.Lost, reason);
                return;
            }

            if (GameState != GameStates.InGame)
            {
                Debug.LogError("Gameplay is not started you can not trigger lost game action");
                return;
            }

            LostCounter++;
            GameState = GameStates.Lost;
            LastSavedGameState = GameState;
            GlobalActions.OnGameLost?.Invoke();
            GlobalActions.OnGameLostWithReason?.Invoke(reason);
            GlobalActions.OnGameEnded?.Invoke();
        }

        public void ConfirmLost()
        {
            if (GameState != GameStates.Lost)
            {
                Debug.LogError("Game is not lost you can not confirm lost");
                return;
            }

            GameState = GameStates.DefiniteLost;
            LastSavedGameState = GameState;
            GlobalActions.OnGameLostConfirmed?.Invoke();
        }

        public void ExitGame()
        {
            if (GameState != GameStates.InGame && GameState != GameStates.Pause)
            {
                Debug.LogError("Gameplay is not started or paused you can not exit the game");
                return;
            }

            // A win or loss that was waiting for the resume no longer applies.
            SetStateToIdle();

            GlobalActions.OnGameExit?.Invoke();
            GlobalActions.OnGameEnded?.Invoke();
        }

        /// <summary>
        /// Pauses the running level on behalf of <paramref name="owner"/> (usually the caller, <c>this</c>).
        /// The level stays paused until every owner has called <see cref="RemovePause"/>, so a popup,
        /// the tutorial and anything else can pause without resuming each other's pause.
        /// Does nothing outside a running level. All owners are dropped when a level starts or exits.
        /// </summary>
        public void AddPause(object owner)
        {
            if (owner == null)
            {
                Debug.LogError("AddPause needs an owner, usually the caller (this)");
                return;
            }

            if (!IsLevelInProgress) return;
            if (!_pauseOwners.Add(owner)) return;
            if (GameState == GameStates.InGame) EnterPause();
        }

        /// <summary>
        /// Drops <paramref name="owner"/>'s pause. The level resumes when no owner is left, and a win
        /// or loss called during the pause is applied then. Does nothing if this owner holds no pause.
        /// </summary>
        public void RemovePause(object owner)
        {
            if (owner == null || !_pauseOwners.Remove(owner)) return;
            if (_pauseOwners.Count == 0 && GameState == GameStates.Pause) ExitPause();
        }

        /// <summary>True while <paramref name="owner"/> holds a pause.</summary>
        public bool IsPausedBy(object owner)
        {
            return owner != null && _pauseOwners.Contains(owner);
        }

        [Obsolete("Use AddPause(this): pauses from different places then don't resume each other.")]
        public void PauseGame()
        {
            if (GameState != GameStates.InGame)
            {
                Debug.LogError("Game is not in game you can not pause the game");
                return;
            }

            AddPause(this);
        }

        [Obsolete("Use RemovePause(this): pauses from different places then don't resume each other.")]
        public void ResumeGame()
        {
            if (GameState != GameStates.Pause)
            {
                Debug.LogError("Game is not paused you can not resume the game");
                return;
            }

            RemovePause(this);
        }

        private void EnterPause()
        {
            GameState = GameStates.Pause;
            LastSavedGameState = GameState;
            GlobalActions.OnGamePaused?.Invoke();
        }

        private void ExitPause()
        {
            GameState = GameStates.InGame;
            LastSavedGameState = GameState;
            GlobalActions.OnGameResumed?.Invoke();

            // Apply a win or loss that happened while paused. A resume listener may already
            // have ended or paused the level again; only apply while still in game.
            var pending = _pendingResult;
            var reason = _pendingLostReason;
            ClearPendingResult();
            if (GameState != GameStates.InGame) return;
            if (pending == PendingResult.Win) WinGame();
            else if (pending == PendingResult.Lost) LostGame(reason);
        }

        /// <summary>
        /// Sets how the game moves from a won level to the next one (e.g. a camera slide).
        /// Replaces the one registered before.
        /// </summary>
        public void RegisterLevelTransition(ILevelTransition transition)
        {
            _levelTransition = transition;
        }

        /// <summary>Removes <paramref name="transition"/> if it's the registered one.</summary>
        public void UnregisterLevelTransition(ILevelTransition transition)
        {
            if (_levelTransition == transition) _levelTransition = null;
        }

        /// <summary>
        /// Moves on to the next level through the registered <see cref="ILevelTransition"/>,
        /// or calls <paramref name="loadNextLevel"/> right away when none is registered.
        /// Runs on CoreManager, so the caller (e.g. a win panel) may be deactivated meanwhile.
        /// </summary>
        public void PlayLevelTransition(Action loadNextLevel)
        {
            if (loadNextLevel == null)
            {
                Debug.LogError("PlayLevelTransition needs a loadNextLevel callback");
                return;
            }

            if (_levelTransition == null)
            {
                loadNextLevel();
                return;
            }

            StartCoroutine(PlayLevelTransitionCoroutine(_levelTransition, loadNextLevel));
        }

        private IEnumerator PlayLevelTransitionCoroutine(ILevelTransition transition, Action loadNextLevel)
        {
            var loaded = false;
            yield return transition.Play(() =>
            {
                if (loaded)
                {
                    Debug.LogWarning("The level transition loaded the next level more than once; ignored");
                    return;
                }

                loaded = true;
                loadNextLevel();
            });

            if (!loaded)
            {
                Debug.LogWarning("The level transition ended without loading the next level; loading it now");
                loadNextLevel();
            }
        }

        private void SetPendingResult(PendingResult result, Enum lostReason)
        {
            if (_pendingResult != PendingResult.None)
            {
                Debug.LogWarning("A " + _pendingResult + " is already pending; ignoring " + result);
                return;
            }

            _pendingResult = result;
            _pendingLostReason = lostReason;
            Debug.Log("Game is paused: " + result + " will be applied when the game resumes");
        }

        private void ClearWonLevel()
        {
            _wonLevel = null;
        }

        private void ClearPendingResult()
        {
            _pendingResult = PendingResult.None;
            _pendingLostReason = null;
        }

        public void EarnMoney(float amount, string reason = "")
        {
            GameMoney += amount;
            GlobalActions.OnGameMoneyChanged?.Invoke(GameMoney);
            GlobalActions.OnGameCurrencyEarn?.Invoke(reason, amount);
        }

        public void EarnMoney(float amount)
        {
            EarnMoney(amount, "N/A");
        }


        public void SetStateToIdle()
        {
            ClearPendingResult();
            ClearWonLevel();
            _pauseOwners.Clear();
            GameState = GameStates.Idle;
            LastSavedGameState = GameState;
        }

        public void SpendMoney(float amount, string reason = "")
        {
            if (amount > GameMoney)
            {
                Debug.LogError("Not enough money to spend");
                return;
            }

            GameMoney -= amount;
            GlobalActions.OnGameMoneyChanged?.Invoke(GameMoney);
            GlobalActions.OnGameCurrencySpend?.Invoke(reason, amount);
        }


        // OnLevelChanged isn't raised: it would load the level.
        private static void OnSaveReplaced()
        {
            var currencyData = CurrencyData.Instance;
            if (currencyData == null || currencyData.currencies == null || currencyData.currencies.Length == 0) return;
            foreach (var currency in currencyData.currencies) currency.OnValueChanged?.Invoke(currency.Value);
            GlobalActions.OnGameMoneyChanged?.Invoke(currencyData.currencies[0].Value);
        }

        /// <summary>Forgets the player's progress. Purchases and device settings (sound, quality...) stay.</summary>
        public static void ClearSaveData()
        {
            Debug.Log("Save data cleared!");
            SaveStore.ClearProgress();
        }

        public static void IncreaseLevel()
        {
            if (CoreManager.Instance && CoreManager.Instance.IsGameStarted)
            {
                Debug.LogError("Gameplay is continuing You can not increase level during a gameplay");
                return;
            }

            GlobalActions.OnPreLevelIncrease?.Invoke();
            GameLevel++;
            GlobalActions.OnLevelChanged?.Invoke(GameLevel);
        }

        public static void SetLevel(int levelIndex, bool preventCallback = false)
        {
            GameLevel = levelIndex;
            if (!preventCallback)
                GlobalActions.OnLevelChanged?.Invoke(GameLevel);
        }

        public void RestartGame()
        {
            if (IsGameStarted)
            {
                Debug.LogError("Gameplay is continuing You can not increase level during a gameplay");
                return;
            }

            GlobalActions.OnGameRestarted?.Invoke();
        }

        public void Revive()
        {
            if (IsGameStarted)
            {
                Debug.LogError("Gameplay is continuing You can not revive during a gameplay");
                return;
            }

            if (GameState != GameStates.Lost)
            {
                Debug.LogError("Game state is not Lost. You can not revive the game");
                return;
            }

            GameState = GameStates.InGame;
            LastSavedGameState = GameState;
            ReviveCounter++;
            GlobalActions.OnGameRevived?.Invoke();
        }

        public static Currency GetMainCurrency()
        {
            var currencyData = CurrencyData.Instance;
            if (currencyData == null) return null;
            if (currencyData.currencies == null || currencyData.currencies.Length == 0)
            {
                Debug.LogWarning("There is no currency in the currency data, Creating a currency in the currency data with name 'MainMoney'");
                currencyData.currencies = new Currency[1];
                currencyData.currencies[0] = new Currency();
                currencyData.currencies[0].name = "MainMoney";
            }

            return currencyData.currencies[0];
        }

        [ContextMenu("Release Instance")]
        public new void ReleaseInstance()
        {
            base.ReleaseInstance();
        }
    }
}