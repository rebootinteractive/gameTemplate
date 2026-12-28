using System.Linq;
using CorePublic.CurrencySystem;
using CorePublic.Managers;
using CorePublic.ScriptableObjects;
using UnityEngine;

namespace CorePublic.Debugging
{
    /// <summary>The debug stats every game on core has: version, level, game state and currencies.</summary>
    internal static class CoreDebugStats
    {
        internal static void Register()
        {
            DebugStats.Add("Version", Version);
            DebugStats.Add("Level", Level);
            DebugStats.Add("State", () => CoreManager.Instance ? CoreManager.Instance.GameState.ToString() : null);
            DebugStats.Add("Currencies", Currencies);
        }

        private static string Version()
        {
            string version = Application.version;
            var settings = RebootSettings.Instance;
            if (!settings) return version;
#if UNITY_ANDROID
            version += $" ({settings.androidVersionCode})";
#elif UNITY_IOS
            version += $" ({settings.iosBuildNumber})";
#endif
            return version;
        }

        // Counted from 1, like the number the player sees.
        private static string Level()
        {
            if (!CoreManager.Instance) return null;
            string number = (CoreManager.Instance.Level + 1).ToString();
            var level = LevelManager.Instance ? LevelManager.Instance.ActiveLevelData : null;
            return level ? $"{number}  {level.LevelName}" : number;
        }

        private static string Currencies()
        {
            // Before the managers are loaded, reading a GlobalSO would miss its remote values.
            if (!CoreManager.Instance) return null;
            var data = CurrencyData.Instance;
            return data && data.currencies != null
                ? string.Join(", ", data.currencies.Select(c => $"{c.name} {c.Value}"))
                : null;
        }
    }
}
