using System;
using System.Collections.Generic;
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

    public abstract class GlobalSO<T> : ScriptableObject where T : GlobalSO<T>
    {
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
        /// If not null, it will be used to load settings from remote config. If null, it means this settings will not be loaded from remote config.
        /// To enable remote config, fill the RemoteConfigKey at the child class.
        /// </summary>
        protected virtual string RemoteConfigKey { get; } = null;

        /// <summary>
        ///     Applies remote config to a runtime copy of the asset, never to the asset itself,
        ///     so remote values can't be saved into the .asset file in the Editor.
        ///     Called on the asset the first time Instance is read in a play session.
        /// </summary>
        protected virtual void LoadSettings()
        {
            if (string.IsNullOrEmpty(RemoteConfigKey)) return;
            if (RemoteConfig.Instance == null) return;
            if (RemoteConfig.Instance.HasKey(RemoteConfigKey) == false) return;

            var json = RemoteConfig.Instance.GetJson(RemoteConfigKey);
            if (string.IsNullOrEmpty(json)) return;

            var copy = Instantiate((T)this);
            copy.name = $"{name} (Runtime)";
            try
            {
                JsonUtility.FromJsonOverwrite(json, copy);
            }
            catch (Exception e)
            {
                Debug.LogError($"Error parsing remote config for {GetType().Name}: {e.Message}");
                DestroyImmediate(copy);
                return;
            }

            _instance = copy;
            _instanceIsRuntimeCopy = true;
        }
    }
}
