using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CorePublic.Editor.Settings
{
    /// <summary>
    /// Writes the Settings window's changed assets to disk, by hand or by itself (autosave). An edit alone only changes
    /// the asset in memory, and is lost when Unity closes or the file changes on disk before a save. Autosave only
    /// writes what changed while the window watched: opening the window must not save changes left from before.
    /// </summary>
    internal sealed class SettingsSaver
    {
        private const string AutosaveKey = "Reboot.Settings.Autosave";

        // Long enough that dragging a value or typing doesn't write the file at every step.
        private const double QuietSeconds = 0.5;

        private class Watched
        {
            public int DirtyCount;
            public bool Pending;
            public double ChangedAt;
        }

        private readonly Dictionary<ScriptableObject, Watched> _watched = new Dictionary<ScriptableObject, Watched>();

        /// <summary>Remembered per person, for all projects.</summary>
        public static bool Autosave
        {
            get => EditorPrefs.GetBool(AutosaveKey, true);
            set => EditorPrefs.SetBool(AutosaveKey, value);
        }

        public static bool IsUnsaved(ScriptableObject asset) => asset && EditorUtility.IsDirty(asset);

        /// <summary>Notes new changes and, with autosave on, saves those that have been quiet. True when it saved.</summary>
        public bool Poll(IEnumerable<ScriptableObject> assets)
        {
            var now = EditorApplication.timeSinceStartup;
            foreach (var asset in assets)
            {
                if (!asset) continue;

                var count = EditorUtility.GetDirtyCount(asset);
                if (!_watched.TryGetValue(asset, out var watched))
                {
                    _watched[asset] = new Watched { DirtyCount = count };
                    continue;
                }

                if (!EditorUtility.IsDirty(asset)) watched.Pending = false;
                else if (count != watched.DirtyCount)
                {
                    watched.Pending = true;
                    watched.ChangedAt = now;
                }

                watched.DirtyCount = count;
            }

            return SavePending(watched => now - watched.ChangedAt >= QuietSeconds);
        }

        /// <summary>With autosave on, saves noted and new changes now, without waiting for them to be quiet.</summary>
        public bool Flush(IEnumerable<ScriptableObject> assets) => Poll(assets) | SavePending(_ => true);

        public static void Save(ScriptableObject asset)
        {
            if (IsUnsaved(asset)) AssetDatabase.SaveAssetIfDirty(asset);
        }

        private bool SavePending(System.Func<Watched, bool> isDue)
        {
            if (!Autosave) return false;

            var due = _watched.Where(pair => pair.Key && pair.Value.Pending && isDue(pair.Value)).ToList();
            foreach (var pair in due)
            {
                Save(pair.Key);
                pair.Value.Pending = false;
                pair.Value.DirtyCount = EditorUtility.GetDirtyCount(pair.Key);
            }

            return due.Count > 0;
        }
    }
}
