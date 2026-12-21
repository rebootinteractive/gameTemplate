using System;
using CorePublic.Managers;
using UnityEngine;

namespace CorePublic.ScriptableObjects
{
    [CreateAssetMenu(fileName = "Data", menuName = "Reboot/LevelData", order = 1), Serializable]
    public class LevelData : ScriptableObject
    {
        public string LevelName => name;
        public GameObject LevelPrefab;
        
        /// <summary>
        /// If checked, level will be skipped if the levelfunnel is being repeated.
        /// </summary>
        public bool SkipOnRepeat = false;

        [Tooltip("Optional. The level's content as a JSON file, read when the level loads (no import step). Games that " +
                 "use it parse it themselves; this asset keeps the funnel entry and the Unity-only fields.")]
        public TextAsset levelJson;

        /// <summary>True when this level's content comes from a JSON file.</summary>
        public bool HasLevelJson => levelJson != null;

        /// <summary>
        /// Goes up by one each time the Editor sees this level's JSON file change (LevelJsonWatcher). Games that cache the
        /// parsed level compare it to re-parse after an edit. Not saved; 0 after a domain reload and in builds.
        /// </summary>
        [NonSerialized] public int LevelJsonVersion;

        [Tooltip("Stable key of this level: the asset's Unity GUID, copied here by the Editor (when level assets are " +
                 "imported, after each script reload and before each build) so builds can read it. It survives renames and funnel moves; a duplicated asset " +
                 "gets its own. Don't edit it.")]
        [SerializeField] private string levelGuid;

        [Tooltip("Hash of a prefab level's content, written by the Editor before each build. JSON levels hash their " +
                 "file at runtime instead.")]
        [SerializeField, HideInInspector] private string prefabContentHash;

        /// <summary>
        /// Stable key of this level (the asset's GUID). Same level = same key after renames, funnel moves and edits.
        /// Falls back to "name:&lt;asset name&gt;" for an asset the Editor hasn't stamped yet.
        /// </summary>
        public string LevelGuid => string.IsNullOrEmpty(levelGuid) ? "name:" + name : levelGuid;

        [NonSerialized] private string _jsonHash;
        [NonSerialized] private int _jsonHashVersion = -1;

        /// <summary>
        /// First 16 hex characters of the SHA-256 of the level's content: the JSON text (line endings made "\n"), or
        /// for prefab levels the prefab file at build time. Same <see cref="LevelGuid"/> with a new hash = the level was
        /// edited. Empty when there is nothing to hash.
        /// </summary>
        public string ContentHash
        {
            get
            {
                if (!HasLevelJson) return prefabContentHash ?? string.Empty;
                if (_jsonHash == null || _jsonHashVersion != LevelJsonVersion)
                {
                    _jsonHash = ShortHash((ReadLevelJson() ?? string.Empty).Replace("\r\n", "\n"));
                    _jsonHashVersion = LevelJsonVersion;
                }

                return _jsonHash;
            }
        }

        /// <summary>First 16 hex characters of the SHA-256 of a text (UTF-8).</summary>
        public static string ShortHash(string text) => ShortHash(System.Text.Encoding.UTF8.GetBytes(text ?? string.Empty));

        /// <summary>First 16 hex characters of the SHA-256 of some bytes.</summary>
        public static string ShortHash(byte[] bytes)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            var hash = sha.ComputeHash(bytes ?? Array.Empty<byte>());
            var sb = new System.Text.StringBuilder(16);
            for (int i = 0; i < 8; i++) sb.Append(hash[i].ToString("x2"));
            return sb.ToString();
        }

        /// <summary>
        /// The level's JSON text, or null when it has none. In the Editor it is read from the file on disk, so a save
        /// is seen at once even before Unity reimports the TextAsset; builds read the TextAsset.
        /// </summary>
        public string ReadLevelJson()
        {
            if (levelJson == null) return null;
#if UNITY_EDITOR
            var path = UnityEditor.AssetDatabase.GetAssetPath(levelJson);
            if (!string.IsNullOrEmpty(path) && System.IO.File.Exists(path)) return System.IO.File.ReadAllText(path);
#endif
            return levelJson.text;
        }

#if UNITY_EDITOR

        /// <summary>
        /// Copies the asset's GUID into <see cref="LevelGuid"/> and, for prefab levels, hashes the prefab file.
        /// True when something changed (the asset is then marked dirty). Called by LevelIdentityStamper.
        /// </summary>
        public bool StampIdentity()
        {
            var path = UnityEditor.AssetDatabase.GetAssetPath(this);
            if (string.IsNullOrEmpty(path)) return false;
            bool changed = false;

            var guid = UnityEditor.AssetDatabase.AssetPathToGUID(path);
            if (!string.IsNullOrEmpty(guid) && levelGuid != guid)
            {
                levelGuid = guid;
                changed = true;
            }

            string prefabHash = string.Empty;
            if (!HasLevelJson && LevelPrefab)
            {
                var prefabPath = UnityEditor.AssetDatabase.GetAssetPath(LevelPrefab);
                if (!string.IsNullOrEmpty(prefabPath) && System.IO.File.Exists(prefabPath))
                    prefabHash = ShortHash(System.IO.File.ReadAllText(prefabPath).Replace("\r\n", "\n"));
            }

            if ((prefabContentHash ?? string.Empty) != prefabHash)
            {
                prefabContentHash = prefabHash;
                changed = true;
            }

            if (changed) UnityEditor.EditorUtility.SetDirty(this);
            return changed;
        }

#if ODIN_INSPECTOR
        [Sirenix.OdinInspector.Button]
#else
        [ContextMenu("Play Level")]
#endif
        public void PlayLevel()
        {
            //Start editor play mode
            UnityEditor.EditorApplication.isPlaying = true;
            var levelManager = FindObjectOfType<LevelManager>();
            if (levelManager == null)
            {
                Debug.LogError("Level Manager not found in scene");
                return;
            }
            levelManager.TestLevelData = this;

        }
#endif
    }
}