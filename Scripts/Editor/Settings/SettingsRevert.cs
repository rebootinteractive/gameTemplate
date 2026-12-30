using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using CorePublic.ScriptableObjects;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace CorePublic.Editor.Settings
{
    /// <summary>
    /// Takes one settings asset back to the last commit of the branch checked out here. It only reads from git and
    /// writes the asset's file: nothing is staged, unstaged or committed. What git said is kept until the next
    /// <see cref="Look"/>, because the window asks on every draw.
    /// </summary>
    internal sealed class SettingsRevert
    {
        private const int GitTimeoutMilliseconds = 5000;
        private const int MostListedChanges = 15;

        private ScriptableObject _asset;
        private byte[] _committed;
        private bool _fileDiffers;

        /// <summary>False when the project isn't in a git repo, or git isn't installed.</summary>
        public bool HasGit { get; } =
            Git(Application.dataPath, "rev-parse --is-inside-work-tree", out var output) &&
            System.Text.Encoding.UTF8.GetString(output).Trim() == "true";

        public bool IsCommitted => _committed != null;

        public bool CanRevert => _asset && IsCommitted && (_fileDiffers || EditorUtility.IsDirty(_asset));

        /// <summary>Reads the asset's committed version again. Null when no single asset is shown.</summary>
        public void Look(ScriptableObject asset)
        {
            _asset = asset;
            _committed = null;
            _fileDiffers = false;
            if (!HasGit || !asset) return;

            var path = FilePath(asset);
            if (!File.Exists(path)) return;

            // --filters gives the file as a checkout would write it (line endings, LFS).
            if (!Git(Path.GetDirectoryName(path), $"cat-file --filters \"HEAD:./{Path.GetFileName(path)}\"", out var bytes)) return;
            _committed = bytes;
            _fileDiffers = !File.ReadAllBytes(path).SequenceEqual(bytes);
        }

        /// <summary>Asks first, because Undo can't bring the values back. True when it reverted.</summary>
        public bool AskAndRevert()
        {
            if (!CanRevert) return false;

            var changes = Changes();
            var listed = string.Join("\n", changes.Take(MostListedChanges));
            if (changes.Count > MostListedChanges) listed += $"\n... and {changes.Count - MostListedChanges} more";
            if (changes.Count == 0) listed = "No values change, only how the file is written.";

            if (!EditorUtility.DisplayDialog($"Revert {_asset.name}?",
                    $"The whole asset goes back to the last commit. You can't undo this.\n\n{listed}", "Revert", "Cancel"))
                return false;

            Revert();
            return true;
        }

        internal void Revert()
        {
            // Without this, a later save could write the thrown away values over the file again.
            EditorUtility.ClearDirty(_asset);
            File.WriteAllBytes(FilePath(_asset), _committed);
            AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(_asset), ImportAssetOptions.ForceUpdate);
        }

        /// <summary>One line per value that a revert changes: "name: now -> committed".</summary>
        internal List<string> Changes()
        {
            var lines = new List<string>();
            var temporary = FileUtil.GetUniqueTempPathInProject() + ".asset";
            var loaded = Array.Empty<Object>();
            try
            {
                File.WriteAllBytes(temporary, _committed);
                loaded = InternalEditorUtility.LoadSerializedFileAndForget(temporary);
                var committed = loaded.FirstOrDefault(obj => obj && obj.GetType() == _asset.GetType());
                if (!committed) return new List<string> { "(The committed version can't be read, so its values can't be listed.)" };

                using var nowObject = new SerializedObject(_asset);
                using var thenObject = new SerializedObject(committed);
                var now = Values(nowObject);
                var then = Values(thenObject);
                foreach (var path in now.Keys.Union(then.Keys))
                {
                    now.TryGetValue(path, out var a);
                    then.TryGetValue(path, out var b);
                    if (a != null && b != null && SerializedProperty.DataEquals(a, b)) continue;
                    lines.Add($"{path.Replace(".Array.data[", "[").Replace(".Array.size", " count")}: {Text(a)} -> {Text(b)}");
                }
            }
            finally
            {
                foreach (var obj in loaded)
                    if (obj) Object.DestroyImmediate(obj);
                File.Delete(temporary);
            }

            return lines;
        }

        private static Dictionary<string, SerializedProperty> Values(SerializedObject serialized)
        {
            var values = new Dictionary<string, SerializedProperty>();
            var property = serialized.GetIterator();
            var enter = true;
            while (property.NextVisible(enter))
            {
                enter = property.propertyType == SerializedPropertyType.Generic;
                if (!enter && property.propertyPath != "m_Script") values[property.propertyPath] = property.Copy();
            }

            return values;
        }

        private static string Text(SerializedProperty property)
        {
            if (property == null) return "none";
            switch (property.propertyType)
            {
                case SerializedPropertyType.ArraySize: return property.intValue.ToString();
                case SerializedPropertyType.AnimationCurve:
                case SerializedPropertyType.Gradient:
                case SerializedPropertyType.ManagedReference: return "(other value)";
                case SerializedPropertyType.Enum:
                    var index = property.enumValueIndex;
                    return index >= 0 && index < property.enumDisplayNames.Length
                        ? property.enumDisplayNames[index]
                        : property.intValue.ToString();
                default: return SettingsFields.Format(property.boxedValue);
            }
        }

        private static string FilePath(ScriptableObject asset) => Path.GetFullPath(AssetDatabase.GetAssetPath(asset));

        // Bytes, not text: the file has to come back exactly as it was committed.
        private static bool Git(string folder, string arguments, out byte[] output)
        {
            output = null;
            var info = new ProcessStartInfo("git", arguments)
            {
                WorkingDirectory = folder,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            try
            {
                using var process = Process.Start(info);
                if (process == null) return false;

                using var bytes = new MemoryStream();
                var reading = process.StandardOutput.BaseStream.CopyToAsync(bytes);
                process.ErrorDataReceived += (_, _) => { };
                process.BeginErrorReadLine();
                if (!process.WaitForExit(GitTimeoutMilliseconds))
                {
                    process.Kill();
                    Debug.LogWarning($"Settings: git {arguments} took too long.");
                    return false;
                }

                reading.Wait(GitTimeoutMilliseconds);
                output = bytes.ToArray();
                return process.ExitCode == 0;
            }
            catch (Exception)
            {
                return false; // git isn't installed
            }
        }
    }
}
