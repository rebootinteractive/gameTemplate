using System;
using System.Collections.Generic;
using System.Linq;
using CorePublic.ScriptableObjects;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace CorePublic.Editor.Settings
{
    /// <summary>
    /// Reboot > Settings: every GlobalSO class with [SettingsTab] as a tab with its normal Inspector, a search over all
    /// of them, and checks. Right-click a parameter (or use the search) to copy its remote config key.
    /// </summary>
    public sealed class SettingsWindow : EditorWindow
    {
        private const float ListWidth = 150f;
        private const float KeyButtonWidth = 76f;
        private const float TabButtonWidth = 110f;
        private const long PollMilliseconds = 200;
        private const string CheckTab = "Check";

        [SerializeField] private string selected;
        [SerializeField] private string search = "";
        [SerializeField] private Vector2 listScroll;

        private List<SettingsTab> _tabs = new List<SettingsTab>();
        private List<SettingsChecks.Problem> _problems;
        private SearchField _searchField;
        private ScrollView _page;
        private VisualElement _inspectorHost;
        private ScriptableObject _inspected;

        [MenuItem("Reboot/Settings", priority = 0)]
        public static void Open() => GetWindow<SettingsWindow>("Settings");

        /// <summary>Copies a parameter's remote config key to the clipboard.</summary>
        internal static void CopyRemoteKey(Type type, string fieldName)
        {
            EditorGUIUtility.systemCopyBuffer = SettingsFields.RemoteKey(type, fieldName);
        }

        private void OnEnable()
        {
            minSize = new Vector2(480, 300);
            _searchField = new SearchField();
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.contextualPropertyMenu += AddCopyKey;
            _tabs = SettingsTab.FindAll();
        }

        private void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.contextualPropertyMenu -= AddCopyKey;
        }

        private void OnProjectChange() => Refresh();

        private void OnPlayModeChanged(PlayModeStateChange change) => Refresh();

        private void Refresh()
        {
            _tabs = SettingsTab.FindAll();
            _problems = null;
            UpdateInspector();
        }

        // The Inspector is an InspectorElement, as in Unity's own Inspector: Odin draws some fields ([Min]) with
        // UI Toolkit, and those stay empty in a plain OnGUI window. Everything around it is IMGUI.
        private void CreateGUI()
        {
            rootVisualElement.Add(new IMGUIContainer(DrawToolbar));

            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, flexGrow = 1 } };
            rootVisualElement.Add(row);
            row.Add(new IMGUIContainer(DrawList) { style = { width = ListWidth, flexShrink = 0 } });

            _page = new ScrollView { style = { flexGrow = 1, flexShrink = 1 } };
            row.Add(_page);
            _page.Add(new IMGUIContainer(DrawPage));
            _inspectorHost = new VisualElement();
            _page.Add(_inspectorHost);

            // In Play the shown object changes when the game loads its settings, and values change on their own.
            rootVisualElement.schedule.Execute(UpdateInspector).Every(PollMilliseconds);
            UpdateInspector();
        }

        private bool IsSearching => search.Trim().Length > 0;

        private SettingsTab SelectedTab =>
            selected == CheckTab ? null : _tabs.Find(tab => tab.Type.FullName == selected) ?? _tabs.FirstOrDefault();

        /// <summary>Shows the selected tab's Inspector; none while searching or on the Check tab.</summary>
        private void UpdateInspector()
        {
            if (_inspectorHost == null) return;

            var shown = IsSearching ? null : SelectedTab?.Shown;
            if (shown != _inspected || (shown && _inspectorHost.childCount == 0))
            {
                _inspected = shown;
                _inspectorHost.Clear();
                if (shown) _inspectorHost.Add(new InspectorElement(shown));
            }

            if (Application.isPlaying) Repaint();
        }

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            using (var change = new EditorGUI.ChangeCheckScope())
            {
                search = _searchField.OnToolbarGUI(search) ?? "";
                if (change.changed) UpdateInspector();
            }
        }

        /// <summary>What is above the Inspector, or the whole page for the search and the checks.</summary>
        private void DrawPage()
        {
            if (_tabs.Count == 0)
                EditorGUILayout.HelpBox("No settings yet. Put [SettingsTab(\"Title\")] on a GlobalSO class.", MessageType.Info);
            else if (IsSearching) DrawSearch(search.Trim());
            else if (selected == CheckTab) DrawChecks();
            else DrawTabHeader(SelectedTab);
        }

        private void DrawList()
        {
            using (var scope = new EditorGUILayout.ScrollViewScope(listScroll, EditorStyles.helpBox))
            {
                listScroll = scope.scrollPosition;
                foreach (var tab in _tabs) DrawListItem(tab.Title, tab.Type.FullName);
                EditorGUILayout.Space();
                DrawListItem(CheckTab, CheckTab);
            }
        }

        private void DrawListItem(string title, string id)
        {
            var isSelected = (selected == CheckTab ? CheckTab : SelectedTab.Type.FullName) == id;
            if (GUILayout.Toggle(isSelected, title, EditorStyles.toolbarButton) && !isSelected) Select(id);
        }

        private void Select(string id)
        {
            selected = id;
            search = "";
            _page.scrollOffset = Vector2.zero;
            GUI.FocusControl(null);
            UpdateInspector();
        }

        private void DrawTabHeader(SettingsTab tab)
        {
            if (!tab.Asset)
            {
                EditorGUILayout.HelpBox($"{tab.Type.Name} has no asset. Create one and add it to the " +
                                        "GlobalScriptableObjectManager's list.", MessageType.Warning);
                return;
            }

            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.ObjectField("Asset", tab.Asset, tab.Type, false);

            var shown = tab.Shown;
            if (shown != tab.Asset) DrawRemoteNote(tab, shown);
        }

        private static void DrawRemoteNote(SettingsTab tab, ScriptableObject shown)
        {
            var remote = tab.Fields.Where(field => SettingsFields.IsRemote(tab.Asset, shown, field))
                .Select(field => $"{field.Name}: {SettingsFields.Format(field.GetValue(shown))} " +
                                 $"(asset: {SettingsFields.Format(field.GetValue(tab.Asset))})");
            EditorGUILayout.HelpBox("Remote config changed these values. Edits here last until Play ends; they don't " +
                                    "change the asset.\n" + string.Join("\n", remote), MessageType.Info);
        }

        private void DrawSearch(string text)
        {
            var words = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var found = false;
            foreach (var tab in _tabs)
            {
                var shown = tab.Shown;
                if (!shown) continue;

                SerializedObject serialized = null;
                foreach (var field in tab.Fields)
                {
                    if (serialized == null) serialized = new SerializedObject(shown);
                    var property = serialized.FindProperty(field.Name);
                    if (property == null) continue;

                    var searched = $"{tab.Title} {field.Name} {property.displayName} {property.tooltip}";
                    if (!words.All(word => searched.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)) continue;

                    found = true;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(tab.Title, EditorStyles.miniButton, GUILayout.Width(TabButtonWidth)))
                        {
                            Select(tab.Type.FullName);
                            GUIUtility.ExitGUI();
                        }

                        using (new EditorGUILayout.VerticalScope())
                            EditorGUILayout.PropertyField(property, new GUIContent(property.displayName, property.tooltip), true);

                        using (new EditorGUI.DisabledScope(!SettingsFields.CanBeRemote(field)))
                            if (GUILayout.Button(new GUIContent("Copy key", SettingsFields.RemoteKey(tab.Type, field.Name)),
                                    EditorStyles.miniButton, GUILayout.Width(KeyButtonWidth)))
                                CopyRemoteKey(tab.Type, field.Name);
                    }
                }

                serialized?.ApplyModifiedProperties();
            }

            if (!found) EditorGUILayout.HelpBox($"Nothing found for \"{text}\".", MessageType.Info);
        }

        private void DrawChecks()
        {
            if (GUILayout.Button("Check all settings", GUILayout.Height(24))) _problems = SettingsChecks.Run(_tabs);
            if (_problems == null) return;

            if (_problems.Count == 0) EditorGUILayout.HelpBox("No problems found.", MessageType.Info);
            foreach (var problem in _problems)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(problem.Tab.Title, EditorStyles.miniButton, GUILayout.Width(TabButtonWidth)))
                    {
                        Select(problem.Tab.Type.FullName);
                        GUIUtility.ExitGUI();
                    }

                    EditorGUILayout.LabelField(problem.Text, EditorStyles.wordWrappedLabel);
                }
            }
        }

        // The right-click menu of Unity's own fields. Odin's fields: SettingsKeyOdinMenu.
        private static void AddCopyKey(GenericMenu menu, SerializedProperty property)
        {
            var type = property.serializedObject.targetObject.GetType();
            if (!type.IsDefined(typeof(SettingsTabAttribute), false)) return;

            var name = property.propertyPath.Split('.')[0];
            menu.AddItem(new GUIContent($"Copy Remote Key ({SettingsFields.RemoteKey(type, name)})"), false,
                () => CopyRemoteKey(type, name));
        }
    }
}
