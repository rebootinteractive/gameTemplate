using UnityEditor;
#if UNITY_EDITOR
using UnityEditor.Build;
#endif
using UnityEngine;

namespace CorePublic.ScriptableObjects
{
    /// <summary>
    /// The app's identity (name, icon, bundle IDs, version) and its remote config environments; the Project tab of
    /// Reboot > Settings. Not a GlobalSO: builds need it without a scene, and remote config needs it to start.
    /// </summary>
    [SettingsTab("Project", 107)]
    public class RebootSettings : ScriptableObject
    {
        private const string SettingsPath = "Assets/Settings/RebootSettings.asset";
        private const string SettingsDirectory = "Assets/Settings";
        
        private static RebootSettings _instance;
        
        public static RebootSettings Instance
        {
            get
            {
                if (_instance == null)
                {
#if UNITY_EDITOR
                    _instance = AssetDatabase.LoadAssetAtPath<RebootSettings>(SettingsPath);
                    if (_instance == null)
                    {
                        _instance = CreateAndSaveInstance();
                    }
#else
                    // For runtime, we'll use the preloaded asset approach
                    _instance = FindSettingsInPreloadedAssets();
                    if (_instance == null)
                    {
                        Debug.LogError("RebootSettings not found in preloaded assets! Make sure to add it to Player Settings > Preloaded Assets.");
                    }
#endif
                }
                return _instance;
            }
        }

#if UNITY_EDITOR
        private static RebootSettings CreateAndSaveInstance()
        {
            var settings = CreateInstance<RebootSettings>();
            
            if (!AssetDatabase.IsValidFolder(SettingsDirectory))
            {
                AssetDatabase.CreateFolder("Assets", "Settings");
            }
            
            AssetDatabase.CreateAsset(settings, SettingsPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            
            Debug.Log($"Created RebootSettings at {SettingsPath}");
            return settings;
        }
        
        public static void EnsureInPreloadedAssets()
        {
            var preloadedAssets = PlayerSettings.GetPreloadedAssets();
            var settingsAsset = Instance;
            
            bool alreadyPreloaded = false;
            foreach (var asset in preloadedAssets)
            {
                if (asset == settingsAsset)
                {
                    alreadyPreloaded = true;
                    break;
                }
            }
            
            if (!alreadyPreloaded)
            {
                var newPreloadedAssets = new Object[preloadedAssets.Length + 1];
                for (int i = 0; i < preloadedAssets.Length; i++)
                {
                    newPreloadedAssets[i] = preloadedAssets[i];
                }
                newPreloadedAssets[preloadedAssets.Length] = settingsAsset;
                PlayerSettings.SetPreloadedAssets(newPreloadedAssets);
                Debug.Log("Added RebootSettings to preloaded assets");
            }
        }
#endif
        
        private static RebootSettings FindSettingsInPreloadedAssets()
        {
#if UNITY_EDITOR
            var preloadedAssets = PlayerSettings.GetPreloadedAssets();
            foreach (var asset in preloadedAssets)
            {
                if (asset is RebootSettings rebootSettings)
                {
                    return rebootSettings;
                }
            }
            return null;
#else
            // In runtime builds, preloaded assets are automatically loaded at startup
            // We can find them using FindObjectsOfTypeAll since they're already loaded
            var allSettings = Resources.FindObjectsOfTypeAll<RebootSettings>();
            return allSettings.Length > 0 ? allSettings[0] : null;
#endif
        }

        [Header("App (press Update Project Settings after a change)")]
        [Tooltip("The name under the app's icon on the phone.")]
        public string gameName;
        [Tooltip("The app's default icon, used wherever Player Settings has no icon of its own for a platform.")]
        public Texture2D gameIcon;
        [Tooltip("The app's ID on Google Play. A different ID is a different app.")]
        public string androidBundleID;
        [Tooltip("The app's ID on the App Store. A different ID is a different app.")]
        public string iosBundleID="com.reboot.testgames";
        [Tooltip("The version players see in the store. Raise the last number after each store release.")]
        public string bundleVersion = "1.0.0";

        [Header("Remote config")]
        [Tooltip("ID of the Unity remote config environment for Android builds, except development builds.")]
        public string remoteConfigEnvironmentIDAndroid = "xxx_android_xxx";
        [Tooltip("ID of the Unity remote config environment for iOS builds, except development builds.")]
        public string remoteConfigEnvironmentIDIOS = "xxx_ios_xxx";
        [Tooltip("ID of the Unity remote config environment for the Editor and development builds. Server builds, internal ones too, use the ones above.")]
        public string remoteConfigEnvironmentIDDebug = "xxx_dev_xxx";

        // A game can't read its own build number while it runs, so RebootBuildPreProcessor puts it here
        // for the length of a build. The number itself is in Player Settings, set by Jenkins.
        [SerializeField, HideInInspector] private string builtNumber;

        /// <summary>The build number of the running build. Empty in the Editor.</summary>
        public string BuiltNumber => builtNumber;

#if UNITY_EDITOR
        /// <summary>Only for the build step: writes the number into the asset, or clears it with "".</summary>
        public void SetBuiltNumber(string number)
        {
            if ((builtNumber ?? "") == number) return;
            builtNumber = number;
            EditorUtility.SetDirty(this);
            AssetDatabase.SaveAssetIfDirty(this);
        }

        public void UpdateProjectSettings()
        {
            PlayerSettings.companyName = "Reboot Interactive";
            PlayerSettings.productName = gameName;
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.iOS, iosBundleID);
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, androidBundleID);
            PlayerSettings.bundleVersion = bundleVersion;
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { gameIcon }, IconKind.Any);

            // Ensure this settings asset is in preloaded assets for runtime access
            EnsureInPreloadedAssets();

            Debug.Log("Project settings updated");
        }

        public bool ReadyToBuild(out string error)
        {
            error = "";
            bool fieldsFull = gameName != "" && androidBundleID != "" && iosBundleID != "" &&
                              remoteConfigEnvironmentIDAndroid != "" && remoteConfigEnvironmentIDIOS != "";
            if (!fieldsFull)
            {
                error = "Reboot settings fields are not fulfilled";
                return false;
            }

            if (PlayerSettings.companyName != "Reboot Interactive" ||
                PlayerSettings.productName != gameName ||
                PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.iOS) != iosBundleID ||
                PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android) != androidBundleID ||
                PlayerSettings.bundleVersion != bundleVersion ||
                PlayerSettings.GetIconsForTargetGroup(BuildTargetGroup.Unknown)[0] != gameIcon)
            {
                error = "Reboot settings fields are not synced with player settings!";
                return false;
            }

            return true;
        }
#endif
    }
}