using UnityEditor;
using UnityEngine;

namespace CorePublic.Editor.Levels
{
    /// <summary>
    /// Keeps the game running in Play mode while the Editor is in the background, so a level file saved from another
    /// window (an AI's terminal, a text editor) shows at once instead of when Unity gets focus back. Only in projects
    /// whose levels use JSON files, only in the Editor: the project's own Run In Background (what builds use) is put
    /// back when Play stops. Toggle: Tools > Reboot > Levels > Keep Playing In Background (on by default).
    /// </summary>
    [InitializeOnLoad]
    static class LevelJsonPlayInBackground
    {
        const string MenuPath = "Tools/Reboot/Levels/Keep Playing In Background";
        const string PrefKey = "Reboot.Levels.KeepPlayingInBackground";
        const string SavedKey = "Reboot.Levels.RunInBackgroundBeforePlay";   // SessionState: survives the domain reload on entering Play

        static bool Enabled
        {
            get => EditorPrefs.GetBool(PrefKey, true);
            set => EditorPrefs.SetBool(PrefKey, value);
        }

        static LevelJsonPlayInBackground()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.delayCall += () => Menu.SetChecked(MenuPath, Enabled);
        }

        [MenuItem(MenuPath, priority = 20)]
        static void Toggle()
        {
            Enabled = !Enabled;
            Menu.SetChecked(MenuPath, Enabled);
            if (EditorApplication.isPlaying)
            {
                if (Enabled) TurnOn();
                else Restore();
            }
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode && Enabled) TurnOn();
            else if (change == PlayModeStateChange.ExitingPlayMode) Restore();
        }

        static void TurnOn()
        {
            if (Application.runInBackground) return;
            var usesJson = false;
            foreach (var _ in LevelJsonTools.AllLevelsWithJson()) { usesJson = true; break; }
            if (!usesJson) return;
            SessionState.SetBool(SavedKey, true);   // it was off: turn it back off when Play stops
            Application.runInBackground = true;
        }

        static void Restore()
        {
            if (!SessionState.GetBool(SavedKey, false)) return;
            SessionState.EraseBool(SavedKey);
            Application.runInBackground = false;
            PlayerSettings.runInBackground = false;   // in case the Editor wrote the runtime value through to the setting
        }
    }
}
