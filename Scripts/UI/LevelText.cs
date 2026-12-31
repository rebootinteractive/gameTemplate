using CorePublic.Managers;
using CorePublic.SaveSystem;

namespace CorePublic.UI
{
    /// <summary>
    ///     Shows the level number (from 1) on this object's text. After a win it keeps the number of the level just
    ///     won, even if the level counter already went up, until that level is unloaded or the next one starts.
    /// </summary>
    public class LevelText : TextController
    {
        private CoreManager _coreManager;

        private void Start()
        {
            _coreManager = CoreManager.Request();

            if (_coreManager == null) return;
            GlobalActions.OnLevelChanged += OnLevelChanged;
            GlobalActions.OnLevelDestroyed += ShowCurrentLevel;
            SaveStore.DataReplaced += ShowCurrentLevel;
            GlobalActions.OnNewLevelLoaded += ShowCurrentLevel;
            GlobalActions.OnGameStarted += ShowCurrentLevel;   // games without a LevelManager load no level

            ShowLevel(_coreManager.DisplayLevel);
        }

        private void OnDestroy()
        {
            GlobalActions.OnLevelChanged -= OnLevelChanged;
            GlobalActions.OnLevelDestroyed -= ShowCurrentLevel;
            SaveStore.DataReplaced -= ShowCurrentLevel;
            GlobalActions.OnNewLevelLoaded -= ShowCurrentLevel;
            GlobalActions.OnGameStarted -= ShowCurrentLevel;
        }

        private void OnLevelChanged(int level)
        {
            if (_coreManager) ShowLevel(_coreManager.DisplayLevel);
        }

        // The won level is gone by now. Not DisplayLevel: CoreManager may hear the same event after this text.
        private void ShowCurrentLevel()
        {
            ShowLevel(CoreManager.GameLevel);
        }

        private void ShowLevel(int level)
        {
            SetText((level + 1).ToString());
        }
    }
}