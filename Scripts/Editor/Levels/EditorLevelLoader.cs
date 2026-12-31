using System;
using System.Collections.Generic;
using System.Linq;
using CorePublic.ScriptableObjects;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CorePublic.Editor.Levels
{
    /// <summary>
    /// Shows a level in the open game scene outside Play. The game builds it: it subscribes to LoadLevel and ClearLevel
    /// from an [InitializeOnLoad] editor class. A level's LevelPrefab is placed here, as LevelManager does in Play.
    ///
    /// This class owns keeping the level out of everything else. It is cleared before Play, before the scene is saved,
    /// before the scene closes and before scripts reload, and loaded again after (after Play only with AutoLoad on).
    /// Everything the game adds to the scene during LoadLevel is marked DontSave here and removed on a clear, also when
    /// the game leaves it behind. What the game changes on objects that were already there (the camera), it puts back
    /// itself in ClearLevel.
    /// </summary>
    [InitializeOnLoad]
    public static class EditorLevelLoader
    {
        // These events are not reset when Play starts, unlike runtime statics: the subscribers are [InitializeOnLoad]
        // classes, which don't run again without a domain reload.

        /// <summary>
        /// Build this level in the open game scene, now (not over several frames). Awake, OnEnable and Start don't run
        /// outside Play, and neither do GlobalActions, so call what the level needs directly.
        /// </summary>
        public static event Action<LevelData> LoadLevel;

        /// <summary>
        /// Remove the built level and put back what was changed on the scene's own objects. Raised once for each
        /// LoadLevel, before scripts reload too, so fields set in LoadLevel are still there.
        /// </summary>
        public static event Action ClearLevel;

        /// <summary>
        /// The game scene's asset path. Set it from an [InitializeOnLoad] class. Empty: any open scene counts as the
        /// game scene.
        /// </summary>
        public static string GameScenePath { get; set; } = "";

        const string AutoLoadPref = "Reboot.Levels.AutoLoadInScene";
        // SessionState because the level comes back after a script reload, and statics don't
        const string LevelKey = "Reboot.EditorLevelLoader.Level";
        const string ObjectsKey = "Reboot.EditorLevelLoader.Objects";
        const string AfterReloadKey = "Reboot.EditorLevelLoader.AfterReload";
        const string AfterPlayKey = "Reboot.EditorLevelLoader.AfterPlay";

        static LevelData _afterSave;
        static LevelData _failed;   // threw while loading; a good save of its file tries again

        /// <summary>
        /// Outside Play: load a level when it is picked in the Level Editor, when its file is saved and when Play stops.
        /// Off: only when asked. Per machine (EditorPrefs). Play mode has its own switch, LevelJsonWatcher.AutoLoad.
        /// </summary>
        public static bool AutoLoad
        {
            get => EditorPrefs.GetBool(AutoLoadPref, true);
            set => EditorPrefs.SetBool(AutoLoadPref, value);
        }

        /// <summary>The level standing in the scene outside Play, null when there is none.</summary>
        public static LevelData Level => Recall(LevelKey);

        /// <summary>Some game code builds levels outside Play.</summary>
        public static bool HasListener => LoadLevel != null;

        /// <summary>The game scene is open and loaded.</summary>
        public static bool IsGameSceneOpen => string.IsNullOrEmpty(GameScenePath) || GameScene.isLoaded;

        static Scene GameScene => string.IsNullOrEmpty(GameScenePath) ? SceneManager.GetActiveScene() : SceneManager.GetSceneByPath(GameScenePath);

        static bool IsLoaded => SessionState.GetString(LevelKey, "") != "";

        static EditorLevelLoader()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorSceneManager.sceneSaving += OnSceneSaving;
            EditorSceneManager.sceneSaved += OnSceneSaved;
            EditorSceneManager.sceneClosing += (scene, isRemoved) => { if (IsGameScene(scene)) Clear(); };
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeReload;
            LevelJsonWatcher.LevelChanged += OnFileSaved;
            // delayed so every game class has subscribed
            EditorApplication.delayCall += () =>
            {
                var level = Recall(AfterReloadKey);
                SessionState.EraseString(AfterReloadKey);
                if (level) Load(level);
            };
        }

        /// <summary>Loads the level in the game scene, in place of the one that stands there. False when it can't.</summary>
        public static bool Load(LevelData level)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return false;
            Clear();
            _failed = null;
            if (!level || !IsGameSceneOpen || (!HasListener && !level.LevelPrefab)) return false;

            Remember(LevelKey, level);
            var before = new HashSet<GameObject>(SceneObjects());
            bool failed = false;
            try
            {
                if (level.LevelPrefab) PrefabUtility.InstantiatePrefab(level.LevelPrefab, GameScene);
                LoadLevel?.Invoke(level);
            }
            catch (Exception e)
            {
                Debug.LogException(e, level);
                failed = true;
            }

            var added = new HashSet<GameObject>(SceneObjects().Where(o => !before.Contains(o)));
            foreach (var o in added) o.hideFlags |= HideFlags.DontSave;
            SessionState.SetIntArray(ObjectsKey, added
                .Where(o => !o.transform.parent || !added.Contains(o.transform.parent.gameObject))
                .Select(o => o.GetInstanceID()).ToArray());

            if (failed)
            {
                Clear();
                _failed = level;
                return false;
            }

            RepaintViews();
            return true;
        }

        /// <summary>Takes the level out of the scene. Does nothing when there is none.</summary>
        public static void Clear()
        {
            if (!IsLoaded || Application.isPlaying) return;
            SessionState.EraseString(LevelKey);
            try { ClearLevel?.Invoke(); }
            catch (Exception e) { Debug.LogException(e); }

            foreach (var id in SessionState.GetIntArray(ObjectsKey, Array.Empty<int>()))
                if (EditorUtility.InstanceIDToObject(id) is GameObject left && left) Object.DestroyImmediate(left);
            SessionState.EraseIntArray(ObjectsKey);
            RepaintViews();
        }

        /// <summary>Play mode: the level to show when Play stops, if one stood in the scene before Play.</summary>
        internal static void SetAfterPlay(LevelData level)
        {
            if (level && SessionState.GetString(AfterPlayKey, "") != "") Remember(AfterPlayKey, level);
        }

        // ---------------------------------------------------------------- when it is cleared and loaded again

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode)
            {
                Remember(AfterPlayKey, Level);
                Clear();
            }
            else if (change == PlayModeStateChange.EnteredEditMode)
            {
                var level = Recall(AfterPlayKey);
                SessionState.EraseString(AfterPlayKey);
                if (level && AutoLoad) Load(level);
            }
        }

        static void OnSceneSaving(Scene scene, string path)
        {
            if (!IsLoaded || Application.isPlaying || !IsGameScene(scene)) return;
            var level = Level;
            Clear();
            _afterSave = level;
        }

        static void OnSceneSaved(Scene scene)
        {
            if (!_afterSave || !IsGameScene(scene)) return;
            var level = _afterSave;
            _afterSave = null;
            Load(level);
        }

        // Cleared while the game's code still knows what it built, so its ClearLevel needs no care for reloads
        static void OnBeforeReload()
        {
            if (!IsLoaded || Application.isPlaying) return;
            Remember(AfterReloadKey, Level);
            Clear();
        }

        // Only raised for a file without mistakes, so a bad save leaves the last good version standing
        static void OnFileSaved(LevelData level)
        {
            if (AutoLoad && (level == Level || level == _failed)) Load(level);
        }

        // ---------------------------------------------------------------- helpers

        static bool IsGameScene(Scene scene) => scene == GameScene;

        static void Remember(string key, LevelData level) =>
            SessionState.SetString(key, level ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(level)) : "");

        static LevelData Recall(string key)
        {
            var guid = SessionState.GetString(key, "");
            return guid == "" ? null : AssetDatabase.LoadAssetAtPath<LevelData>(AssetDatabase.GUIDToAssetPath(guid));
        }

        // every open scene, because a new object without a parent lands in the active one
        static IEnumerable<GameObject> SceneObjects()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var part in root.GetComponentsInChildren<Transform>(true))
                        yield return part.gameObject;
            }
        }

        static void RepaintViews()
        {
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
            foreach (var window in Resources.FindObjectsOfTypeAll<LevelEditor>()) window.Repaint();
        }
    }
}
