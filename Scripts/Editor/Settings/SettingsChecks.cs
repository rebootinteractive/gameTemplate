using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using CorePublic.Managers;
using CorePublic.ScriptableObjects;
using UnityEditor;
using UnityEngine;

namespace CorePublic.Editor.Settings
{
    /// <summary>
    /// The Settings window's Check tab: parameters no code seems to use, parameters without a tooltip, and settings
    /// without an asset or not registered in a GlobalScriptableObjectManager. "Unused" is read from the code's text,
    /// so look before deleting one.
    /// </summary>
    internal static class SettingsChecks
    {
        internal struct Problem
        {
            public SettingsTab Tab;
            public string Text;
        }

        public static List<Problem> Run(List<SettingsTab> tabs)
        {
            var problems = new List<Problem>();
            var managers = ManagerFiles();
            var code = Directory.GetFiles(Application.dataPath, "*.cs", SearchOption.AllDirectories)
                .ToDictionary(Path.GetFullPath, path => WithoutComments(File.ReadAllText(path)));

            foreach (var tab in tabs)
            {
                void Add(string text) => problems.Add(new Problem { Tab = tab, Text = text });

                if (!tab.Asset)
                {
                    Add($"{tab.Type.Name} has no asset.");
                    continue;
                }

                var guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(tab.Asset));
                if (tab.IsGlobal && !managers.Any(text => text.Contains(guid)))
                    Add($"{tab.Asset.name} is not in the list of a GlobalScriptableObjectManager: the game can't find it.");

                var ownPath = Path.GetFullPath(AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(tab.Asset)));
                foreach (var field in tab.Fields)
                {
                    if (!HasTooltip(field)) Add($"{field.Name} has no tooltip.");
                    // Only core reads RebootSettings, and only the project's own code is searched.
                    if (tab.IsGlobal && !IsUsed(tab.Type, field.Name, ownPath, code)) Add($"{field.Name} may be unused: no code reads it.");
                }
            }

            return problems;
        }

        // Odin's PropertyTooltip counts too; by name, because core doesn't need Odin.
        private static bool HasTooltip(FieldInfo field) =>
            field.GetCustomAttributes(true).Any(a => a is TooltipAttribute || a.GetType().Name == "PropertyTooltipAttribute");

        private static bool IsUsed(Type type, string field, string ownPath, Dictionary<string, string> code)
        {
            // Only files that name the class: ".title" alone is in too many others.
            var member = new Regex($@"\.\s*{Regex.Escape(field)}\b");
            foreach (var file in code)
            {
                if (file.Key != ownPath)
                {
                    if (file.Value.Contains(type.Name) && member.IsMatch(file.Value)) return true;
                    continue;
                }

                // Its own class: once is the declaration. Attributes (ShowIf) don't count.
                var text = Regex.Replace(file.Value, @"(?m)^[ \t]*(\[[^\]]*\]\s*)+", "");
                if (Regex.Matches(text, $@"\b{Regex.Escape(field)}\b").Count > 1) return true;
            }

            return false;
        }

        private static string WithoutComments(string text) =>
            Regex.Replace(text, @"//[^\n]*|/\*.*?\*/", "", RegexOptions.Singleline);

        /// <summary>The text of every prefab and scene that has a GlobalScriptableObjectManager or changes its list.</summary>
        private static List<string> ManagerFiles()
        {
            var script = AssetDatabase.FindAssets($"{nameof(GlobalScriptableObjectManager)} t:MonoScript").FirstOrDefault();
            return Directory.EnumerateFiles(Application.dataPath, "*.*", SearchOption.AllDirectories)
                .Where(path => path.EndsWith(".prefab", StringComparison.Ordinal) || path.EndsWith(".unity", StringComparison.Ordinal))
                .Select(File.ReadAllText)
                .Where(text => (script != null && text.Contains(script)) ||
                               text.Contains($"{nameof(GlobalScriptableObjectManager.GlobalScriptableObjects)}.Array.data"))
                .ToList();
        }
    }
}
