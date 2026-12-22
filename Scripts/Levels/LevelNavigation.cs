using CorePublic.Managers;
using CorePublic.ScriptableObjects;
using UnityEngine;

namespace CorePublic.Levels
{
    /// <summary>
    /// Loads a game level from anywhere: the level keys (LevelShortcuts), the Level Editor window, level hot reload and
    /// a game's own tools. How a level is loaded (leaving the running one, scenes, popups) belongs to the game, so the
    /// game registers an ILevelLoader once (e.g. from a [RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]); without one
    /// nothing loads and the methods return false. Indexes are funnel indexes (0-based) of the current funnel.
    /// </summary>
    public static class LevelNavigation
    {
        static ILevelLoader _loader;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => _loader = null;

        /// <summary>Sets the game's level loader (the last one registered wins).</summary>
        public static void RegisterLoader(ILevelLoader loader) => _loader = loader;

        /// <summary>A loader is registered and can load now.</summary>
        public static bool CanLoad => _loader != null && _loader.CanLoad && LevelCount > 0;

        /// <summary>Levels in the current funnel (0 when no LevelManager is running).</summary>
        public static int LevelCount => LevelManager.Instance ? LevelManager.Instance.NumberOfTotalLevels : 0;

        /// <summary>The level counter (0-based; past the funnel's end when levels repeat). After a win it already points at the next level.</summary>
        public static int Counter => CoreManager.Instance ? CoreManager.Instance.Level : -1;

        /// <summary>Funnel index of this level asset, -1 if it is not in the current funnel.</summary>
        public static int FunnelIndexOf(LevelData level)
        {
            var lm = LevelManager.Instance;
            if (!lm || !level) return -1;
            for (int i = 0; i < lm.NumberOfTotalLevels; i++)
                if (lm.FunnelLibrary.GetLevel(i) == level) return i;
            return -1;
        }

        /// <summary>Funnel index of the level on screen (the counter if that level isn't in the funnel, e.g. a test level).</summary>
        public static int Current
        {
            get
            {
                var lm = LevelManager.Instance;
                int i = lm ? FunnelIndexOf(lm.ActiveLevelData) : -1;
                return i >= 0 ? i : Counter;
            }
        }

        /// <summary>Loads funnel level `index` (clamped to the funnel). False when no loader can load.</summary>
        public static bool Load(int index)
        {
            if (!CanLoad) return false;
            return _loader.LoadLevel(Mathf.Clamp(index, 0, LevelCount - 1));
        }

        /// <summary>Loads the level on screen again from the start (also from its win or lose screen).</summary>
        public static bool Restart()
        {
            if (!CanLoad) return false;
            int current = Current;
            return _loader.LoadLevel(current >= 0 ? current : Counter);
        }

        /// <summary>Loads the level `delta` steps from the one on screen, in the funnel (stops at the ends).</summary>
        public static bool Step(int delta)
        {
            int total = LevelCount, current = Current;
            if (total <= 0 || current < 0) return false;
            int to = Mathf.Clamp(Mathf.Min(current, total - 1) + delta, 0, total - 1);
            return to != current && Load(to);
        }

#if UNITY_EDITOR
        /// <summary>Editor: the current funnel, read from the assets (no running LevelManager needed). Null if none.</summary>
        public static LevelFunnel EditorCurrentFunnel()
        {
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:" + nameof(LevelFunnelLibrary)))
            {
                var lib = UnityEditor.AssetDatabase.LoadAssetAtPath<LevelFunnelLibrary>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (!lib || lib.LevelFunnels == null) continue;
                if (lib.LevelFunnelIndex >= 0 && lib.LevelFunnelIndex < lib.LevelFunnels.Length) return lib.LevelFunnels[lib.LevelFunnelIndex];
            }
            return null;
        }

        /// <summary>
        /// Editor, outside Play: makes this level the saved level counter (CoreManager.SetLevel, no callback), so the
        /// next Play, from the game scene or the boot scene, starts on it. False when it isn't in the current funnel.
        /// </summary>
        public static bool EditorSetAsSelected(LevelData level)
        {
            var funnel = EditorCurrentFunnel();
            int index = funnel && funnel.Levels != null && level ? System.Array.IndexOf(funnel.Levels, level) : -1;
            if (index < 0)
            {
                Debug.LogWarning($"[Levels] {(level ? level.name : "This level")} is not in the current level funnel, so it can't be selected. Add it to the funnel.", level);
                return false;
            }
            CoreManager.SetLevel(index, preventCallback: true);
            return true;
        }

        /// <summary>Editor, outside Play: selects this level (EditorSetAsSelected) and enters Play in the open scene.</summary>
        public static void EditorPlay(LevelData level)
        {
            if (Application.isPlaying || !EditorSetAsSelected(level)) return;
            UnityEditor.EditorPrefs.SetBool("RebootPlayMode_EnableInitialScene", false);   // Reboot play-mode tool: start in the open scene
            UnityEditor.EditorApplication.isPlaying = true;
        }
#endif
    }

    /// <summary>A game's way of loading a level; register it with LevelNavigation.RegisterLoader.</summary>
    public interface ILevelLoader
    {
        /// <summary>The game can load a level now (its managers are running).</summary>
        bool CanLoad { get; }

        /// <summary>
        /// Leaves the running level (if any) and loads the level at this level counter (a funnel index): set the counter
        /// (CoreManager.SetLevel), then load. True when the load started.
        /// </summary>
        bool LoadLevel(int levelCounter);
    }
}
