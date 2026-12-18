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