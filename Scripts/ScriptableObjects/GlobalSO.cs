using System;
using System.Collections.Generic;
using System.Reflection;
using CorePublic.Managers;
using UnityEngine;

namespace CorePublic.ScriptableObjects
{
    /// <summary>
    ///     Clears every GlobalSO&lt;T&gt; static instance at the start of each play session.
    ///     Needed because [RuntimeInitializeOnLoadMethod] is never invoked on open generic
    ///     types, and because statics survive between play sessions when
    ///     "Enter Play Mode Options > Reload Domain" is disabled.
    /// </summary>
    internal static class GlobalSOStaticReset
    {
        private static readonly List<Action> Resetters = new List<Action>();

        internal static void Register(Action resetter)
        {
            Resetters.Add(resetter);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetAll()
        {
            for (var i = 0; i < Resetters.Count; i++) Resetters[i].Invoke();
        }
    }

    public abstract class GlobalSO<T> : ScriptableObject, IGlobalSO where T : GlobalSO<T>
    {
        ScriptableObject IGlobalSO.Current => Instance;

        private static T _instance;

        /// <summary>
        ///     True when _instance is a runtime copy made for remote config, not the asset itself.
        /// </summary>
        private static bool _instanceIsRuntimeCopy;

        /// <summary>
        ///     Registers this closed generic type's reset hook once per domain. The explicit
        ///     static constructor runs before the first access to _instance.
        /// </summary>
        static GlobalSO()
        {
            GlobalSOStaticReset.Register(ResetInstance);
        }

        private static void ResetInstance()
        {
            if (_instanceIsRuntimeCopy && _instance != null) DestroyImmediate(_instance);
            _instance = null;
            _instanceIsRuntimeCopy = false;
        }

        public static T Instance
        {
            get
            {
#if UNITY_EDITOR
                // Never cache outside play mode. An editor tool touching Instance would
                // otherwise pin the static, which survives into play mode when Reload Domain
                // is disabled. Remote config is never applied in edit mode.
                if (!Application.isPlaying) return FindAssetInEditMode();
#endif
                if (_instance != null) return _instance;

                var goManager = GlobalScriptableObjectManager.Instance;
                if (goManager == null)
                {
                    Debug.LogError("GlobalScriptableObjectManager not found. Please ensure you have created a GlobalScriptableObjectManager in the scene.");
                    return null;
                }

                var asset = goManager.FindGlobalSO<T>();
                if (asset == null)
                {
                    Debug.LogWarning($"Failed to load settings for {typeof(T).Name}. Please ensure you have created a settings asset. To handle the issue, a new instance of the settings will be created.");
                    _instance = CreateInstance();
                    _instanceIsRuntimeCopy = true;
                    return _instance;
                }

                _instance = asset;
                _instanceIsRuntimeCopy = false;
                _instance.LoadSettings();
                return _instance;
            }
        }

#if UNITY_EDITOR
        private static T FindAssetInEditMode()
        {
            var goManager = FindObjectOfType<GlobalScriptableObjectManager>();
            if (goManager != null)
            {
                var fromManager = goManager.FindGlobalSO<T>();
                if (fromManager != null) return fromManager;
            }

            var guids = UnityEditor.AssetDatabase.FindAssets($"t:{typeof(T).Name}");
            foreach (var guid in guids)
            {
                var path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                var found = UnityEditor.AssetDatabase.LoadAssetAtPath<T>(path);
                if (found != null) return found;
            }

            Debug.LogError($"No {typeof(T).Name} asset found in the project.");
            return null;
        }
#endif

        protected static T CreateInstance()
        {
            var created = CreateInstance<T>();
            created.name = $"{typeof(T).Name} (Runtime)";
            return created;
        }

        /// <summary>
        ///     Optional: a remote config key whose value is a JSON object with any of this asset's fields, to change
        ///     many at once. Null = no such key. Single fields don't need it: each one always has its own key,
        ///     "Class_field" (see SettingsFields), which wins over the JSON.
        /// </summary>
        protected virtual string RemoteConfigKey { get; } = null;

        /// <summary>
        ///     Applies remote config to a runtime copy of the asset, never to the asset itself,
        ///     so remote values can't be saved into the .asset file in the Editor.
        ///     Called on the asset the first time Instance is read in a play session.
        /// </summary>
        protected virtual void LoadSettings()
        {
            var remote = RemoteConfig.Instance;
            if (remote == null) return;

            var fields = SettingsFields.Of(typeof(T));
            WarnUnknownKeys(remote, fields);

            var copy = ApplyRemoteJson(remote);
            foreach (var field in fields)
            {
                if (!SettingsFields.CanBeRemote(field)) continue;
                var key = SettingsFields.RemoteKey(typeof(T), field.Name);
                if (!remote.HasKey(key)) continue;

                if (copy == null) copy = CreateRuntimeCopy();
                SettingsFields.ApplyRemote(remote, key, field, copy);
            }

            if (copy == null) return;
            _instance = copy;
            _instanceIsRuntimeCopy = true;
        }

        /// <summary>A copy with the RemoteConfigKey JSON applied; null when there is none or it is broken.</summary>
        private T ApplyRemoteJson(RemoteConfig remote)
        {
            if (string.IsNullOrEmpty(RemoteConfigKey) || !remote.HasKey(RemoteConfigKey)) return null;

            var json = remote.GetJson(RemoteConfigKey);
            if (string.IsNullOrEmpty(json)) return null;

            var copy = CreateRuntimeCopy();
            try
            {
                JsonUtility.FromJsonOverwrite(json, copy);
                return copy;
            }
            catch (Exception e)
            {
                Debug.LogError($"Error parsing remote config for {GetType().Name}: {e.Message}");
                DestroyImmediate(copy);
                return null;
            }
        }

        private T CreateRuntimeCopy()
        {
            var copy = Instantiate((T)this);
            copy.name = $"{name} (Runtime)";
            return copy;
        }

        private static void WarnUnknownKeys(RemoteConfig remote, List<FieldInfo> fields)
        {
            var prefix = SettingsFields.RemotePrefix(typeof(T));
            foreach (var key in remote.GetKeys())
            {
                if (!key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                if (fields.Exists(field => prefix + field.Name == key)) continue;
                Debug.LogWarning($"Remote config key {key} does nothing: {typeof(T).Name} has no such field.");
            }
        }
    }
}
