using System;
using System.IO;
using System.Linq;
using CorePublic.SaveSystem;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace CorePublic.Editor
{
    /// <summary>
    /// Shows every value in the player's save file, live in Play mode. It reads the file and not <see cref="SaveStore"/>,
    /// so looking at a save can never change it.
    /// </summary>
    public class SaveFileWindow : EditorWindow
    {
        private JObject _save;
        private string _error;
        private DateTime _readTime;
        private string _search = "";
        private SearchField _searchField;
        private Vector2 _scroll;

        [MenuItem("Reboot/Save File Viewer")]
        public static void Open() => GetWindow<SaveFileWindow>("Save File");

        private void OnEnable()
        {
            _searchField = new SearchField();
            Read();
        }

        // About ten times a second, also while the window isn't focused.
        private void OnInspectorUpdate()
        {
            // A missing file has a fixed old date, so deleting it is noticed too.
            if (File.GetLastWriteTimeUtc(SaveStore.FilePath) == _readTime) return;
            Read();
            Repaint();
        }

        private void Read()
        {
            _save = null;
            _error = null;
            _readTime = File.GetLastWriteTimeUtc(SaveStore.FilePath);
            if (!File.Exists(SaveStore.FilePath)) return;
            try
            {
                // Dates stay as they are written in the file.
                using (var reader = new JsonTextReader(new StringReader(File.ReadAllText(SaveStore.FilePath)))
                           { DateParseHandling = DateParseHandling.None })
                    _save = JObject.Load(reader);
            }
            catch (Exception error)
            {
                _error = error.Message;
            }
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                _search = _searchField.OnToolbarGUI(_search);
                using (new EditorGUI.DisabledScope(!File.Exists(SaveStore.FilePath)))
                    if (GUILayout.Button("Show File", EditorStyles.toolbarButton, GUILayout.ExpandWidth(false)))
                        EditorUtility.RevealInFinder(SaveStore.FilePath);
            }

            if (_error != null)
            {
                EditorGUILayout.HelpBox("The save file can't be read. " + _error, MessageType.Error);
                return;
            }

            if (_save == null)
            {
                EditorGUILayout.HelpBox("There is no save file yet. The game writes it when the first value is saved.", MessageType.Info);
                return;
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var property in _save.Properties().Where(p => !(p.Value is JObject))) DrawValue(property);
            foreach (var property in _save.Properties().Where(p => p.Value is JObject)) DrawPart(property.Name, (JObject)property.Value);
            EditorGUILayout.EndScrollView();
        }

        private void DrawPart(string partName, JObject values)
        {
            var shown = values.Properties()
                .Where(p => p.Name.IndexOf(_search ?? "", StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"{ObjectNames.NicifyVariableName(partName)} ({shown.Count})", EditorStyles.boldLabel);
            if (shown.Count == 0) EditorGUILayout.LabelField(values.Count == 0 ? "Nothing saved" : "No match", EditorStyles.miniLabel);
            foreach (var property in shown) DrawValue(property);
        }

        // Selectable, so a key or value can be copied, but never edited.
        private static void DrawValue(JProperty property)
        {
            var row = EditorGUILayout.GetControlRect();
            float keyWidth = row.width * 0.45f;
            EditorGUI.SelectableLabel(new Rect(row.x, row.y, keyWidth, row.height), property.Name);
            EditorGUI.SelectableLabel(new Rect(row.x + keyWidth, row.y, row.width - keyWidth, row.height),
                property.Value.Type == JTokenType.String ? (string)property.Value : property.Value.ToString(Formatting.None));
        }
    }
}
