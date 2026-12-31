using System;
using System.Globalization;
using System.IO;
using System.Text;
using CorePublic.Managers;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CorePublic.SaveSystem
{
    /// <summary>What a saved value is about. A debug reset clears one part and keeps the other.</summary>
    public enum SavePart
    {
        Progress,
        Purchases
    }

    /// <summary>
    /// The one place that keeps what the player has achieved and owns: a single versioned JSON file, so the whole save
    /// can be exported, moved to another device and put back (cloud save itself isn't here). Systems own their values and
    /// keys, and read and write them through this class. Choices that belong to the device (sound, quality, tester name)
    /// stay in PlayerPrefs. Main thread only.
    /// </summary>
    public static class SaveStore
    {
        /// <summary>Raise it when the layout of the file changes, and convert older files in <see cref="Parse"/>.</summary>
        public const int CurrentVersion = 1;

        private const string VersionKey = "version";
        private const string SavedAtKey = "savedAt";
        private const string ProgressKey = "progress";
        private const string PurchasesKey = "purchases";

        /// <summary>
        /// Many values changed at once (a reset, or another save put in place): read yours again and refresh what is on
        /// screen. Not raised for normal changes.
        /// </summary>
        public static event Action DataReplaced;

        private static JObject _data;
        private static bool _dirty;
        private static SaveStoreRunner _runner;

        /// <summary>Where the save is. To look at it (Reboot > Save File Viewer); values are read and written through this class.</summary>
        public static string FilePath => Path.Combine(Application.persistentDataPath, "save.json");
        private static string TempPath => FilePath + ".tmp";
        private static string BackupPath => FilePath + ".bak";
        private static string BrokenPath => FilePath + ".broken";

        private static JObject Data => _data ??= Load();

        // Enter Play Mode reloads are off: statics survive between Play sessions.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            DataReplaced = null;
            _data = null;
            _dirty = false;
            _runner = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void CreateRunner()
        {
            _runner = new GameObject(nameof(SaveStore)).AddComponent<SaveStoreRunner>();
            UnityEngine.Object.DontDestroyOnLoad(_runner.gameObject);
        }

        public static int GetInt(string key, int defaultValue = 0, SavePart part = SavePart.Progress) => Get(key, defaultValue, part);
        public static float GetFloat(string key, float defaultValue = 0, SavePart part = SavePart.Progress) => Get(key, defaultValue, part);
        public static bool GetBool(string key, bool defaultValue = false, SavePart part = SavePart.Progress) => Get(key, defaultValue, part);
        public static string GetString(string key, string defaultValue = "", SavePart part = SavePart.Progress) => Get(key, defaultValue, part);

        // Written at the end of the frame. Call Save() after a change that must never be lost.
        public static void SetInt(string key, int value, SavePart part = SavePart.Progress) => Set(key, value, part);
        public static void SetFloat(string key, float value, SavePart part = SavePart.Progress) => Set(key, value, part);
        public static void SetBool(string key, bool value, SavePart part = SavePart.Progress) => Set(key, value, part);
        public static void SetString(string key, string value, SavePart part = SavePart.Progress) => Set(key, value ?? "", part);

        public static bool HasKey(string key, SavePart part = SavePart.Progress) => Part(part).ContainsKey(key);

        public static void DeleteKey(string key, SavePart part = SavePart.Progress)
        {
            if (Part(part).Remove(key)) MarkDirty();
        }

        /// <summary>
        /// Writes the changes to the file now. False when the file couldn't be written; the values stay in memory and
        /// the next save tries again.
        /// </summary>
        public static bool Save()
        {
            if (!_dirty) return true;
            try
            {
                Data[SavedAtKey] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                Write(Data.ToString(Formatting.Indented));
                _dirty = false;
                return true;
            }
            catch (Exception error)
            {
                Debug.LogError("The save file could not be written. " + error);
                return false;
            }
        }

        /// <summary>
        /// Forgets the player's progress. Purchases and device settings stay. Pass notify = false when the game is closing
        /// and there is nothing left to refresh.
        /// </summary>
        public static void ClearProgress(bool notify = true) => Clear(ProgressKey, notify);

        /// <summary>Forgets what the player bought, to test the shop again. Progress stays.</summary>
        public static void ClearPurchases() => Clear(PurchasesKey, true);

        /// <summary>The whole save as text, e.g. to upload it.</summary>
        public static string ExportJson()
        {
            Save();
            return Data.ToString(Formatting.None);
        }

        /// <summary>
        /// Puts another whole save (from <see cref="ExportJson"/>) in place of this one. Refused during a level, and when
        /// the text is broken or comes from a newer version of the game; the current save is kept then.
        /// </summary>
        public static bool ReplaceAll(string json)
        {
            if (CoreManager.Instance && CoreManager.Instance.IsLevelInProgress)
            {
                Debug.LogError("The save can't be replaced during a level.");
                return false;
            }

            JObject replacement;
            try
            {
                replacement = Parse(json);
            }
            catch (Exception error)
            {
                Debug.LogError("The save was not replaced, the new one can't be read. " + error.Message);
                return false;
            }

            _data = replacement;
            MarkDirty();
            bool saved = Save();
            DataReplaced?.Invoke();
            return saved;
        }

        private static JObject Part(SavePart part) =>
            (JObject)Data[part == SavePart.Purchases ? PurchasesKey : ProgressKey];

        private static T Get<T>(string key, T defaultValue, SavePart part)
        {
            if (!Part(part).TryGetValue(key, out var token)) return defaultValue;
            try
            {
                return token.Value<T>();
            }
            catch (Exception)
            {
                Debug.LogError($"The saved value of '{key}' is not a {typeof(T).Name}, using the default.");
                return defaultValue;
            }
        }

        private static void Set(string key, JToken value, SavePart part)
        {
            var values = Part(part);
            if (values.TryGetValue(key, out var old) && JToken.DeepEquals(old, value)) return;
            values[key] = value;
            MarkDirty();
        }

        private static void MarkDirty()
        {
            _dirty = true;
            // Nobody writes at the end of the frame outside Play, or while the game is closing.
            if (!_runner) Save();
        }

        private static void Clear(string partKey, bool notify)
        {
            Data[partKey] = new JObject();
            MarkDirty();
            Save();
            if (notify) DataReplaced?.Invoke();
        }

        private static JObject NewSave() => new JObject
        {
            [VersionKey] = CurrentVersion,
            [SavedAtKey] = "",
            [ProgressKey] = new JObject(),
            [PurchasesKey] = new JObject()
        };

        /// <summary>Throws when the text isn't a save this version of the game can use.</summary>
        private static JObject Parse(string json)
        {
            JObject save;
            // Dates stay the text they were saved as; Json.NET would turn them into its own date values.
            using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
                save = JObject.Load(reader);

            int version = save.Value<int?>(VersionKey) ?? 0;
            if (version < 1 || version > CurrentVersion)
                throw new InvalidDataException($"Save version {version} is not supported, this game uses {CurrentVersion}.");
            if (!(save[ProgressKey] is JObject) || !(save[PurchasesKey] is JObject))
                throw new InvalidDataException("The save has no progress or purchases part.");
            return save;
        }

        // A crash between the two moves of Write leaves only the temp file (complete) and the backup.
        private static JObject Load()
        {
            if (TryRead(FilePath, out var save)) return save;

            // Keep a file that can't be read, so a save isn't lost for good and the backup isn't overwritten by it.
            if (File.Exists(FilePath))
            {
                try
                {
                    File.Delete(BrokenPath);
                    File.Move(FilePath, BrokenPath);
                }
                catch (Exception error)
                {
                    Debug.LogError("The broken save file could not be set aside. " + error.Message);
                }

                if (TryRead(BackupPath, out save)) return save;
            }
            else if (TryRead(TempPath, out save) || TryRead(BackupPath, out save)) return save;

            return NewSave();
        }

        private static bool TryRead(string path, out JObject save)
        {
            save = null;
            if (!File.Exists(path)) return false;
            try
            {
                save = Parse(File.ReadAllText(path));
                return true;
            }
            catch (Exception error)
            {
                Debug.LogError($"The save file {path} can't be read. {error.Message}");
                return false;
            }
        }

        // The new file is complete on disk before it takes the old one's place, and the old one becomes the backup.
        private static void Write(string json)
        {
            var bytes = new UTF8Encoding(false).GetBytes(json);
            using (var stream = new FileStream(TempPath, FileMode.Create, FileAccess.Write))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }

            if (File.Exists(FilePath))
            {
                File.Delete(BackupPath);
                File.Move(FilePath, BackupPath);
            }

            File.Move(TempPath, FilePath);
        }
    }
}
