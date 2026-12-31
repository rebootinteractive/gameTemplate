using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CorePublic.Managers;
using CorePublic.ScriptableObjects;
using UnityEditor;
using UnityEngine;

namespace CorePublic.Editor.Settings
{
    /// <summary>One tab of the Settings window: a class with [SettingsTab] and its asset (null when there is none).</summary>
    internal sealed class SettingsTab
    {
        public string Title;
        public int Order;
        public Type Type;
        public ScriptableObject Asset;
        public List<FieldInfo> Fields;

        /// <summary>False for RebootSettings: it has no remote values and no place in a GlobalScriptableObjectManager.</summary>
        public bool IsGlobal => IsGlobalType(Type);

        public static bool IsGlobalType(Type type) => typeof(IGlobalSO).IsAssignableFrom(type);

        /// <summary>In Play the instance the game reads (a runtime copy when remote values apply), else the asset.</summary>
        public ScriptableObject Shown
        {
            get
            {
                // Only once the game's managers exist: reading it earlier would skip remote config.
                var manager = Application.isPlaying ? GlobalScriptableObjectManager.Instance : null;
                if (!Asset || !IsGlobal || !manager || !manager.GlobalScriptableObjects.Contains(Asset)) return Asset;
                var current = ((IGlobalSO)Asset).Current;
                return current ? current : Asset;
            }
        }

        public static List<SettingsTab> FindAll()
        {
            return TypeCache.GetTypesWithAttribute<SettingsTabAttribute>()
                .Where(type => !type.IsAbstract && (IsGlobalType(type) || type == typeof(RebootSettings)))
                .Select(type =>
                {
                    var attribute = type.GetCustomAttribute<SettingsTabAttribute>();
                    return new SettingsTab
                    {
                        Title = attribute.Title,
                        Order = attribute.Order,
                        Type = type,
                        Asset = FindAsset(type),
                        Fields = SettingsFields.Of(type)
                    };
                })
                .OrderBy(tab => tab.Order).ThenBy(tab => tab.Title, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static ScriptableObject FindAsset(Type type)
        {
            return AssetDatabase.FindAssets($"t:{type.Name}")
                .Select(guid => AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(guid)))
                .FirstOrDefault(asset => asset && asset.GetType() == type);
        }
    }
}
