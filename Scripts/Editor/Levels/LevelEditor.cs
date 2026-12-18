using System;
using System.Collections.Generic;
using System.Linq;
using CorePublic.Levels;
using CorePublic.Managers;
using CorePublic.ScriptableObjects;
using UnityEditor;
using UnityEngine;

namespace CorePublic.Editor.Levels
{
    /// <summary>
    /// The level page (Tools > Reboot > Levels > Level Editor). On its own it is a level picker for the current funnel:
    /// dropdown and &lt; / &gt; in funnel order, the level's asset and JSON file, Play As Test Level. In Play mode picking
    /// a level loads it in the running game (LevelNavigation), and the window follows the game's own level changes
    /// (level keys, win / next level, hot reload, debug jumps).
    ///
    /// A game makes it its own by subclassing (any editor assembly): override DrawLevelDetails for stats or fields,
    /// CanPreview / PreviewLevel / ClearPreview to build a level into the open scene at edit time, OnLevelSelected,
    /// DrawExtraButtons and WindowTitle. The menu opens the game's subclass when there is one.
    /// </summary>
    public class LevelEditor : EditorWindow
    {
        const string Menu = "Tools/Reboot/Levels/Level Editor";

        [MenuItem(Menu, priority = 40)]
        public static void Open()
        {
            var type = TypeCache.GetTypesDerivedFrom<LevelEditor>().FirstOrDefault(t => !t.IsAbstract) ?? typeof(LevelEditor);
            var window = GetWindow(type);
            window.titleContent = new GUIContent(((LevelEditor)window).WindowTitle);
        }

        /// <summary>The window's tab title.</summary>
        protected virtual string WindowTitle => "Levels";

        /// <summary>The current funnel's levels, in order (all level assets if there is no funnel).</summary>
        protected LevelData[] Levels = Array.Empty<LevelData>();

        /// <summary>Index of the selected level in Levels (= its funnel index when there is a funnel), -1 for none.</summary>
        protected int SelectedIndex = -1;

        protected LevelData Selected => SelectedIndex >= 0 && SelectedIndex < Levels.Length ? Levels[SelectedIndex] : null;

        /// <summary>Edit mode: build each picked level into the scene (only when CanPreview).</summary>
        protected bool PreviewOnSelect
        {
            get => EditorPrefs.GetBool(PrefKey("PreviewOnSelect"), true);
            set => EditorPrefs.SetBool(PrefKey("PreviewOnSelect"), value);
        }

        bool _hasFunnel;
        string[] _names = Array.Empty<string>();
        LevelData _lastActive;
        Vector2 _scroll;

        string PrefKey(string name) => $"Reboot.LevelEditor.{GetType().FullName}.{name}";

        // ---------------------------------------------------------------- what a game overrides

        /// <summary>Called after a level is picked (by the user or by following the game).</summary>
        protected virtual void OnLevelSelected(LevelData level) { }

        /// <summary>Draws the selected level's details under the picker (default: nothing).</summary>
        protected virtual void DrawLevelDetails(LevelData level) { }

        /// <summary>Extra buttons in the action row.</summary>
        protected virtual void DrawExtraButtons() { }

        /// <summary>The game can build a level into the open scene at edit time (shows Preview / Clear).</summary>
        protected virtual bool CanPreview => false;

        /// <summary>Builds this level into the open scene at edit time.</summary>
        protected virtual void PreviewLevel(LevelData level) { }

        /// <summary>Removes the edit-time build.</summary>
        protected virtual void ClearPreview() { }

        // ---------------------------------------------------------------- window

        protected virtual void OnEnable()
        {
            RefreshLevels();
            var guid = EditorPrefs.GetString(PrefKey("Selected"), "");
            int i = Array.FindIndex(Levels, l => l && AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(l)) == guid);
            SelectedIndex = i >= 0 ? i : (Levels.Length > 0 ? 0 : -1);
        }

        /// <summary>Reads the current funnel again (after levels are added or reordered).</summary>
        protected void RefreshLevels()
        {
            var funnel = CurrentFunnelQuiet();
            _hasFunnel = funnel != null && funnel.Levels != null;
            Levels = _hasFunnel
                ? funnel.Levels.ToArray()
                : AssetDatabase.FindAssets($"t:{nameof(LevelData)}").Select(g => AssetDatabase.LoadAssetAtPath<LevelData>(AssetDatabase.GUIDToAssetPath(g)))
                    .Where(l => l).OrderBy(l => AssetDatabase.GetAssetPath(l), Comparer<string>.Create(EditorUtility.NaturalCompare)).ToArray();
            _names = Levels.Select((l, i) => !l ? $"{i + 1}  (missing)" : l.levelJson ? $"{i + 1}  {l.name}  ·  {l.levelJson.name}" : $"{i + 1}  {l.name}").ToArray();
            if (SelectedIndex >= Levels.Length) SelectedIndex = Levels.Length - 1;
        }

        static LevelFunnel CurrentFunnelQuiet()
        {
            var lib = AssetDatabase.FindAssets($"t:{nameof(LevelFunnelLibrary)}")
                .Select(g => AssetDatabase.LoadAssetAtPath<LevelFunnelLibrary>(AssetDatabase.GUIDToAssetPath(g))).FirstOrDefault(l => l);
            return lib && lib.LevelFunnels != null && lib.LevelFunnelIndex >= 0 && lib.LevelFunnelIndex < lib.LevelFunnels.Length
                ? lib.LevelFunnels[lib.LevelFunnelIndex] : null;
        }

        /// <summary>Picks a level. fromGame: the game already shows it, so it isn't loaded again.</summary>
        protected void Select(int index, bool fromGame = false)
        {
            if (index < 0 || index >= Levels.Length) return;
            SelectedIndex = index;
            var level = Levels[index];
            EditorPrefs.SetString(PrefKey("Selected"), level ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(level)) : "");
            OnLevelSelected(level);
            if (!fromGame)
            {
                if (Application.isPlaying) LoadInGame(level);
                else if (CanPreview && PreviewOnSelect && level) PreviewLevel(level);
            }
            Repaint();
        }

        /// <summary>Play mode: loads this level in the running game (nothing if it is already being played).</summary>
        protected void LoadInGame(LevelData level)
        {
            if (!level) return;
            var lm = LevelManager.Instance;
            if (lm && lm.ActiveLevelData == level && CoreManager.Instance && CoreManager.Instance.IsLevelInProgress) return;
            int index = LevelNavigation.FunnelIndexOf(level);
            if (index < 0) { Debug.LogWarning($"[Levels] {level.name} is not in the level funnel, so it can't be played. Add it to the funnel.", level); return; }
            if (!LevelNavigation.Load(index)) Debug.LogWarning("[Levels] Can't load the level: the game has no level loader running (LevelNavigation).");
        }

        /// <summary>Play mode: follow the game when it loads another level.</summary>
        protected virtual void Update()
        {
            if (!Application.isPlaying) { _lastActive = null; return; }
            var lm = LevelManager.Instance;
            var active = lm ? lm.ActiveLevelData : null;
            if (!active || active == _lastActive) return;   // only on a change (a load in progress still shows the old level)
            _lastActive = active;
            if (active == Selected) { Repaint(); return; }
            int i = Array.IndexOf(Levels, active);
            if (i >= 0) Select(i, fromGame: true);
        }

        protected virtual void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(SelectedIndex <= 0))
                    if (GUILayout.Button("<", GUILayout.Width(24))) Select(SelectedIndex - 1);
                int picked = EditorGUILayout.Popup(SelectedIndex, _names);
                if (picked != SelectedIndex) Select(picked);
                using (new EditorGUI.DisabledScope(SelectedIndex < 0 || SelectedIndex >= Levels.Length - 1))
                    if (GUILayout.Button(">", GUILayout.Width(24))) Select(SelectedIndex + 1);
                if (GUILayout.Button("Refresh", GUILayout.Width(60))) RefreshLevels();
            }
            if (!_hasFunnel) EditorGUILayout.HelpBox("No level funnel found: showing every level asset.", MessageType.Info);

            var level = Selected;
            if (!level) { EditorGUILayout.HelpBox(Levels.Length == 0 ? "No levels." : "Pick a level.", MessageType.Info); return; }

            DrawActions(level);

            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.ObjectField("Level asset", level, typeof(LevelData), false);
                if (level.levelJson) EditorGUILayout.ObjectField("Level file", level.levelJson, typeof(TextAsset), false);
            }
            if (Application.isPlaying)
            {
                var lm = LevelManager.Instance;
                EditorGUILayout.LabelField("In game", lm && lm.ActiveLevelData ? (lm.ActiveLevelData == level ? "this level" : lm.ActiveLevelData.name) : "-");
            }

            EditorGUILayout.Space();
            using (var scroll = new EditorGUILayout.ScrollViewScope(_scroll))
            {
                _scroll = scroll.scrollPosition;
                DrawLevelDetails(level);
            }
        }

        void DrawActions(LevelData level)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (Application.isPlaying)
                {
                    if (GUILayout.Button("Load In Game", GUILayout.Width(110))) LoadInGame(level);
                }
                else
                {
                    if (CanPreview)
                    {
                        if (GUILayout.Button("Preview", GUILayout.Width(70))) PreviewLevel(level);
                        if (GUILayout.Button("Clear", GUILayout.Width(50))) ClearPreview();
                        PreviewOnSelect = GUILayout.Toggle(PreviewOnSelect, "Preview on pick", GUILayout.Width(110));
                    }
                    if (GUILayout.Button("Play As Test Level", GUILayout.Width(130))) PlayAsTestLevel(level);
                }
                if (level.levelJson && GUILayout.Button("Open File", GUILayout.Width(80)))
                    EditorUtility.OpenWithDefaultApp(AssetDatabase.GetAssetPath(level.levelJson));
                DrawExtraButtons();
                GUILayout.FlexibleSpace();
            }

            var test = LevelManager.Instance ? LevelManager.Instance.TestLevelData : null;
            if (test && !Application.isPlaying)
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("Test level", test.name);
                    if (GUILayout.Button("Clear Test Level", GUILayout.Width(120))) SetTestLevel(null);
                }
        }

        /// <summary>Sets the open scene's LevelManager test level and enters Play on it.</summary>
        protected void PlayAsTestLevel(LevelData level)
        {
            if (!LevelManager.Instance) { Debug.LogWarning("[Levels] No LevelManager in the open scenes: open the game scene first."); return; }
            EditorPrefs.SetBool("RebootPlayMode_EnableInitialScene", false);   // Reboot play-mode tool: start in the open scene
            LevelManager.Instance.TestLevelData = level;                        // not saved: only this Play session
            EditorApplication.isPlaying = true;
        }

        static void SetTestLevel(LevelData level)
        {
            var lm = LevelManager.Instance;
            if (!lm) return;
            lm.TestLevelData = level;
            EditorUtility.SetDirty(lm);
        }
    }
}
