using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using CorePublic.Levels;
using CorePublic.ScriptableObjects;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CorePublic.Editor.Levels
{
    /// <summary>
    /// Level JSON tools: checking files with the game's ILevelJsonValidator, the menu items an AI can run through the
    /// Unity CLI (`unity command editor invoke_menu --path "Reboot/Levels/..."`), and the check before every build.
    /// </summary>
    public static class LevelJsonTools
    {
        const string Tag = "[Level JSON]";
        const string Menu = "Reboot/Levels/";

        static List<ILevelJsonValidator> _validators;

        static List<ILevelJsonValidator> Validators
        {
            get
            {
                if (_validators != null) return _validators;
                _validators = new List<ILevelJsonValidator>();
                foreach (var type in TypeCache.GetTypesDerivedFrom<ILevelJsonValidator>())
                {
                    if (type.IsAbstract || type.IsInterface) continue;
                    try { _validators.Add((ILevelJsonValidator)Activator.CreateInstance(type)); }
                    catch (Exception e) { Debug.LogError($"{Tag} Could not create {type.Name}: {e.Message}"); }
                }
                return _validators;
            }
        }

        /// <summary>Every LevelData asset in the project that has a JSON file.</summary>
        public static IEnumerable<LevelData> AllLevelsWithJson() =>
            AssetDatabase.FindAssets($"t:{nameof(LevelData)}")
                .Select(g => AssetDatabase.LoadAssetAtPath<LevelData>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(l => l != null && l.levelJson != null);

        /// <summary>Checks a level's JSON with the validators made for its type (none: only that it is there).</summary>
        public static void Validate(LevelData level, string json, List<string> errors, List<string> warnings)
        {
            var file = level.levelJson ? Path.GetFileName(AssetDatabase.GetAssetPath(level.levelJson)) : level.name;
            if (string.IsNullOrWhiteSpace(json)) { errors.Add("the file is empty"); return; }
            foreach (var v in Validators)
            {
                if (v.LevelDataType != null && !v.LevelDataType.IsInstanceOfType(level)) continue;
                try { v.Validate(json, file, errors, warnings); }
                catch (Exception e) { errors.Add($"{v.GetType().Name} failed: {e.Message}"); }
            }
        }

        /// <summary>Checks every level JSON; returns the problems as "file: problem" lines.</summary>
        public static List<string> ValidateAll(out int count)
        {
            var problems = new List<string>();
            count = 0;
            foreach (var level in AllLevelsWithJson())
            {
                count++;
                var errors = new List<string>();
                Validate(level, level.ReadLevelJson(), errors, new List<string>());
                var file = Path.GetFileName(AssetDatabase.GetAssetPath(level.levelJson));
                problems.AddRange(errors.Select(e => $"{file} ({level.name}): {e}"));
            }
            return problems;
        }

        [MenuItem(Menu + "Validate All Level Files", priority = 0)]
        public static void ValidateAllMenu()
        {
            var problems = ValidateAll(out var count);
            if (problems.Count == 0) Debug.Log($"{Tag} All {count} level files are fine.");
            else Debug.LogError($"{Tag} {problems.Count} problem(s) in {count} level files:\n" + string.Join("\n", problems));
        }

        /// <summary>
        /// Makes a level asset for every JSON file in a level folder (a folder that already holds a level's JSON) that no
        /// level uses yet, and adds it to the end of the current level funnel. Files with problems are skipped.
        /// </summary>
        [MenuItem(Menu + "Add New Level Files", priority = 1)]
        public static void AddNewLevelFiles()
        {
            AssetDatabase.Refresh();   // files written outside Unity (by an AI) may not be imported yet
            var levels = AllLevelsWithJson().ToList();
            var used = new HashSet<string>(levels.Select(l => AssetDatabase.GetAssetPath(l.levelJson)), StringComparer.OrdinalIgnoreCase);
            var folders = used.Select(p => Path.GetDirectoryName(p)?.Replace('\\', '/')).Where(f => !string.IsNullOrEmpty(f)).Distinct().ToList();
            if (folders.Count == 0) { Debug.LogWarning($"{Tag} No level uses a JSON file yet, so there is no level folder. Make the first one with Assets > Create Level From JSON."); return; }

            var files = folders.SelectMany(f => AssetDatabase.FindAssets("t:TextAsset", new[] { f })
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .Where(p => Path.GetDirectoryName(p)?.Replace('\\', '/') == f && p.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
                .Where(p => !used.Contains(p)).ToList();
            if (files.Count == 0) { Debug.Log($"{Tag} No new level files in {string.Join(", ", folders)}."); return; }

            // the new assets go where the existing level assets are
            var assetFolder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(levels[0]))?.Replace('\\', '/');
            CreateLevels(files, assetFolder);
        }

        static readonly Regex NumberPrefix = new Regex(@"^Level\s*\d+\s*-\s*", RegexOptions.IgnoreCase);

        /// <summary>A level's name without its number: its JSON file's name, else the asset name without "Level N - ".</summary>
        public static string BaseName(LevelData level) =>
            !level ? "" : level.levelJson ? level.levelJson.name : NumberPrefix.Replace(level.name, "");

        /// <summary>The asset name of the level at funnel index `index`: "Level N - name" (N counts from 1).</summary>
        public static string NumberedName(int index, string baseName) => $"Level {index + 1} - {baseName}";

        /// <summary>
        /// Renames every level asset of the current funnel to "Level N - name" by its place in the funnel (name = its JSON
        /// file's name). Run it after reordering the funnel. Only names change; GUIDs and references stay.
        /// </summary>
        [MenuItem(Menu + "Name Levels By Funnel Order", priority = 2)]
        public static void NameLevelsByFunnelOrder()
        {
            var funnel = CurrentFunnel();
            if (funnel == null || funnel.Levels == null) return;
            var renamed = 0;
            var seen = new HashSet<LevelData>();
            for (int i = 0; i < funnel.Levels.Length; i++)
            {
                var level = funnel.Levels[i];
                if (!level || !seen.Add(level)) continue;   // a level listed twice keeps its first number
                var name = NumberedName(i, BaseName(level));
                if (level.name == name) continue;
                var error = AssetDatabase.RenameAsset(AssetDatabase.GetAssetPath(level), name);
                if (!string.IsNullOrEmpty(error)) { Debug.LogError($"{Tag} Could not rename {level.name} to {name}: {error}", level); continue; }
                renamed++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"{Tag} Named {renamed} level asset(s) by their place in {funnel.name} ({funnel.Levels.Length} levels).", funnel);
        }

        [MenuItem("Assets/Create Level From JSON", priority = 2000)]
        static void CreateFromSelection()
        {
            var files = Selection.objects.OfType<TextAsset>().Select(AssetDatabase.GetAssetPath)
                .Where(p => p.EndsWith(".json", StringComparison.OrdinalIgnoreCase)).ToList();
            var first = AllLevelsWithJson().FirstOrDefault();
            var folder = first ? Path.GetDirectoryName(AssetDatabase.GetAssetPath(first))?.Replace('\\', '/') : null;
            CreateLevels(files, folder);
        }

        [MenuItem("Assets/Create Level From JSON", true)]
        static bool CreateFromSelectionValid() =>
            Selection.objects.OfType<TextAsset>().Any(t => AssetDatabase.GetAssetPath(t).EndsWith(".json", StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Makes a level asset (the game's LevelData type, named "Level N - file name" by its place in the funnel) for each
        /// JSON file and adds it to the end of the current level funnel. assetFolder null: next to the file. Returns the levels made.
        /// </summary>
        public static List<LevelData> CreateLevels(IList<string> jsonPaths, string assetFolder)
        {
            var made = new List<LevelData>();
            var type = LevelType();
            if (type == null) return made;
            var funnel = CurrentFunnel();
            var next = funnel && funnel.Levels != null ? funnel.Levels.Length : 0;   // funnel index of the next new level

            foreach (var path in jsonPaths)
            {
                var text = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
                if (text == null) { Debug.LogError($"{Tag} {path} is not a text asset."); continue; }

                var level = (LevelData)ScriptableObject.CreateInstance(type);
                level.levelJson = text;
                var errors = new List<string>();
                Validate(level, File.ReadAllText(path), errors, new List<string>());
                if (errors.Count > 0)
                {
                    Debug.LogError($"{Tag} {Path.GetFileName(path)} has {errors.Count} problem(s); no level made:\n" + string.Join("\n", errors));
                    UnityEngine.Object.DestroyImmediate(level);
                    continue;
                }

                var folder = string.IsNullOrEmpty(assetFolder) ? Path.GetDirectoryName(path)?.Replace('\\', '/') : assetFolder;
                var assetPath = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{NumberedName(next + made.Count, Path.GetFileNameWithoutExtension(path))}.asset");
                AssetDatabase.CreateAsset(level, assetPath);
                made.Add(level);
                Debug.Log($"{Tag} Made level {assetPath} from {Path.GetFileName(path)}.", level);
            }

            if (made.Count > 0)
            {
                AddToCurrentFunnel(made);
                AssetDatabase.SaveAssets();
                LevelJsonWatcher.Refresh();
            }
            return made;
        }

        /// <summary>The game's LevelData type: from its validator, else the only concrete LevelData class with no subclass.</summary>
        static Type LevelType()
        {
            var fromValidators = Validators.Select(v => v.LevelDataType).Where(t => t != null).Distinct().ToList();
            if (fromValidators.Count == 1) return fromValidators[0];

            var leaves = TypeCache.GetTypesDerivedFrom<LevelData>()
                .Where(t => !t.IsAbstract && !TypeCache.GetTypesDerivedFrom(t).Any(s => !s.IsAbstract)).ToList();
            if (leaves.Count == 1) return leaves[0];
            Debug.LogError($"{Tag} Can't tell which LevelData class a level file makes ({string.Join(", ", (fromValidators.Count > 0 ? fromValidators : leaves).Select(t => t.Name))}). " +
                           $"Give the game exactly one {nameof(ILevelJsonValidator)} with its {nameof(ILevelJsonValidator.LevelDataType)}.");
            return null;
        }

        /// <summary>The funnel the game plays: the current funnel of the project's LevelFunnelLibrary.</summary>
        public static LevelFunnel CurrentFunnel()
        {
            var libs = AssetDatabase.FindAssets($"t:{nameof(LevelFunnelLibrary)}")
                .Select(g => AssetDatabase.LoadAssetAtPath<LevelFunnelLibrary>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(l => l != null).ToList();
            if (libs.Count == 0) { Debug.LogError($"{Tag} No LevelFunnelLibrary asset found."); return null; }
            if (libs.Count > 1) Debug.LogWarning($"{Tag} {libs.Count} LevelFunnelLibrary assets; using {AssetDatabase.GetAssetPath(libs[0])}.");
            var lib = libs[0];
            var funnel = lib.LevelFunnels != null && lib.LevelFunnelIndex >= 0 && lib.LevelFunnelIndex < lib.LevelFunnels.Length
                ? lib.LevelFunnels[lib.LevelFunnelIndex] : null;
            if (funnel == null) Debug.LogError($"{Tag} {lib.name} has no level funnel at index {lib.LevelFunnelIndex}.", lib);
            return funnel;
        }

        static void AddToCurrentFunnel(List<LevelData> levels)
        {
            var funnel = CurrentFunnel();
            if (funnel == null) { Debug.LogWarning($"{Tag} The new levels were not added to a funnel."); return; }
            Undo.RecordObject(funnel, "Add Levels To Funnel");
            var list = (funnel.Levels ?? Array.Empty<LevelData>()).ToList();
            list.AddRange(levels.Where(l => !list.Contains(l)));
            funnel.Levels = list.ToArray();
            EditorUtility.SetDirty(funnel);
            Debug.Log($"{Tag} Added {levels.Count} level(s) to the end of {funnel.name} ({list.Count} levels).", funnel);
        }
    }

    /// <summary>Stops a build when a level JSON file has a problem, so a broken level never reaches a device.</summary>
    class LevelJsonBuildCheck : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            var problems = LevelJsonTools.ValidateAll(out var count);
            if (problems.Count > 0)
                throw new BuildFailedException($"[Level JSON] {problems.Count} problem(s) in {count} level files:\n" + string.Join("\n", problems));
        }
    }
}
