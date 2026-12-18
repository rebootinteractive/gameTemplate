using System;
using System.Collections.Generic;
using System.IO;
using CorePublic.Levels;
using CorePublic.ScriptableObjects;
using UnityEditor;
using UnityEngine;

namespace CorePublic.Editor.Levels
{
    /// <summary>
    /// Watches the JSON file of every LevelData that has one (LevelData.levelJson). When a file is saved, it is checked
    /// with the game's ILevelJsonValidator; a good file bumps the level's LevelJsonVersion and raises LevelChanged (games
    /// rebuild the level there: in Play mode, or the edit-time preview), a bad one is logged and shown on the Game view
    /// in Play mode while the last good version keeps playing. Polls the files' write times (a handful of stat calls), so
    /// it needs no OS file watcher. Keeps working while the Editor is in the background only if the Editor keeps ticking
    /// (Play mode with Run In Background, or `unity command editor set_auto_tick`).
    /// </summary>
    [InitializeOnLoad]
    public static class LevelJsonWatcher
    {
        /// <summary>
        /// A level's JSON file changed and passed its check. Raised on the main thread, in edit and Play mode (games
        /// rebuild an edit-time preview here). In Play mode, with AutoLoad on, the watcher then loads the saved level
        /// itself (LevelNavigation); off, the new content shows the next time that level loads (the game re-reads it
        /// because LevelJsonVersion changed).
        /// </summary>
        public static event Action<LevelData> LevelChanged;

        const string AutoLoadMenu = "Tools/Reboot/Levels/Auto Load Saved Levels";
        const string AutoLoadPref = "Reboot.Levels.AutoLoadSavedLevels";

        /// <summary>
        /// Play mode: load a level as soon as its file is saved (on), or leave the running level alone (off, the default:
        /// a save from someone else's AI doesn't pull the player out of their level). Per machine (EditorPrefs).
        /// </summary>
        public static bool AutoLoad
        {
            get => EditorPrefs.GetBool(AutoLoadPref, false);
            set => EditorPrefs.SetBool(AutoLoadPref, value);
        }

        [MenuItem(AutoLoadMenu, priority = 21)]
        static void ToggleAutoLoad()
        {
            AutoLoad = !AutoLoad;
            Debug.Log($"[Level JSON] Auto Load Saved Levels: {(AutoLoad ? "on" : "off")}.");
        }

        [MenuItem(AutoLoadMenu, true)]
        static bool ToggleAutoLoadCheck()
        {
            Menu.SetChecked(AutoLoadMenu, AutoLoad);
            return true;
        }

        const double PollSeconds = 0.2;
        const double SettleSeconds = 0.15;   // a file must stay unchanged this long before it is read (editors write in steps)
        const double NewFileScanSeconds = 2;

        class Entry
        {
            public LevelData Level;
            public string Path;
            public DateTime WriteTime;
            public double ChangedAt = -1;
        }

        static readonly List<Entry> Entries = new List<Entry>();
        static readonly HashSet<string> Folders = new HashSet<string>();
        static readonly HashSet<string> KnownFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> Hinted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static bool _dirty = true;
        static double _nextPoll, _nextScan;

        static LevelJsonWatcher()
        {
            EditorApplication.update += Update;
            EditorApplication.projectChanged += () => _dirty = true;
        }

        /// <summary>Re-reads the list of levels with a JSON file (after a level asset was made or relinked).</summary>
        public static void Refresh() => _dirty = true;

        static void Rebuild()
        {
            _dirty = false;
            var old = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in Entries) old[e.Path] = e.WriteTime;
            Entries.Clear();
            Folders.Clear();
            KnownFiles.Clear();
            foreach (var level in LevelJsonTools.AllLevelsWithJson())
            {
                var path = AssetDatabase.GetAssetPath(level.levelJson);
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                var time = old.TryGetValue(path, out var t) ? t : File.GetLastWriteTimeUtc(path);
                Entries.Add(new Entry { Level = level, Path = path, WriteTime = time });
                KnownFiles.Add(path);
                Folders.Add(System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/'));
            }
        }

        static void Update()
        {
            var now = EditorApplication.timeSinceStartup;
            if (now < _nextPoll || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            _nextPoll = now + PollSeconds;
            if (_dirty) Rebuild();

            foreach (var e in Entries)
            {
                if (e.Level == null || !File.Exists(e.Path)) { _dirty = true; continue; }
                var time = File.GetLastWriteTimeUtc(e.Path);
                if (time != e.WriteTime) { e.WriteTime = time; e.ChangedAt = now; continue; }
                if (e.ChangedAt >= 0 && now - e.ChangedAt >= SettleSeconds)
                {
                    e.ChangedAt = -1;
                    OnFileChanged(e);
                }
            }

            if (now >= _nextScan)
            {
                _nextScan = now + NewFileScanSeconds;
                HintNewFiles();
            }
        }

        static void OnFileChanged(Entry e)
        {
            var name = System.IO.Path.GetFileName(e.Path);
            var errors = new List<string>();
            var warnings = new List<string>();
            LevelJsonTools.Validate(e.Level, File.ReadAllText(e.Path), errors, warnings);
            foreach (var w in warnings) Debug.LogWarning($"[Level JSON] {name}: {w}", e.Level);
            if (errors.Count > 0)
            {
                Debug.LogError($"[Level JSON] {name} has {errors.Count} problem(s); not reloaded:\n" + string.Join("\n", errors), e.Level);
                LevelJsonErrorOverlay.Show($"{name} has {errors.Count} problem(s)", errors);
                return;
            }

            LevelJsonErrorOverlay.Hide();
            e.Level.LevelJsonVersion++;
            if (!EditorApplication.isPlaying) AssetDatabase.ImportAsset(e.Path);   // keeps the TextAsset (what builds read) in step
            Debug.Log(!EditorApplication.isPlaying || AutoLoad
                ? $"[Level JSON] {name} changed: reloading {e.Level.name}."
                : $"[Level JSON] {name} changed: {e.Level.name} shows it the next time it loads (Auto Load Saved Levels is off).", e.Level);
            try { LevelChanged?.Invoke(e.Level); }
            catch (Exception ex) { Debug.LogException(ex); }

            if (EditorApplication.isPlaying && AutoLoad)
            {
                int index = LevelNavigation.FunnelIndexOf(e.Level);
                if (index < 0) Debug.LogWarning($"[Level JSON] {e.Level.name} is not in the level funnel, so it can't be played. Add it to the funnel.", e.Level);
                else if (!LevelNavigation.Load(index)) Debug.LogWarning("[Level JSON] Can't load the level: the game has no level loader running (LevelNavigation).");
            }
        }

        /// <summary>Logs once about a new JSON file in a level folder that no level asset uses yet.</summary>
        static void HintNewFiles()
        {
            foreach (var folder in Folders)
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) continue;
                foreach (var file in Directory.GetFiles(folder, "*.json"))
                {
                    var path = file.Replace('\\', '/');
                    if (KnownFiles.Contains(path) || !Hinted.Add(path)) continue;
                    Debug.Log($"[Level JSON] {path} is not a level yet. Make it one with Tools > Reboot > Levels > Add New Level Files.");
                }
            }
        }
    }
}
