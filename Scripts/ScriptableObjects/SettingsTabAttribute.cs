using System;

namespace CorePublic.ScriptableObjects
{
    /// <summary>
    ///     Gives a GlobalSO its own tab in the Reboot > Settings window. One class per topic, e.g.
    ///     [SettingsTab("Enemies")] public class EnemySettings : GlobalSO&lt;EnemySettings&gt;.
    ///     RebootSettings has one too, without being a GlobalSO: no remote config, no GlobalScriptableObjectManager.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class SettingsTabAttribute : Attribute
    {
        public string Title { get; }

        /// <summary>Lower comes first; the same order is sorted by title.</summary>
        public int Order { get; }

        public SettingsTabAttribute(string title, int order = 0)
        {
            Title = title;
            Order = order;
        }
    }
}
