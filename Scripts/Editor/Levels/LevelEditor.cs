using System;
using System.Collections.Generic;
using System.Linq;
using CorePublic.Levels;
using CorePublic.Managers;
using CorePublic.ScriptableObjects;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CorePublic.Editor.Levels
{
    /// <summary>
    /// The level page (Reboot > Levels > Level Editor). On its own it is a level picker for the current funnel:
    /// dropdown and &lt; / &gt; in funnel order, the level's asset and JSON file, Set as Selected (the saved level counter,
    /// so the next Play starts there) and Play. In Play mode picking
    /// a level loads it in the running game (LevelNavigation), and the window follows the game's own level changes
    /// (level keys, win / next level, hot reload, debug jumps).
    ///
    /// Outside Play it shows the level in the open game scene (EditorLevelLoader: the game listens to its events and
    /// builds the level), by itself on a pick with Auto-load on.
    ///
    /// A game makes the window its own by subclassing (any editor assembly): override DrawLevelDetails for stats or
    /// fields, OnLevelSelected, DrawExtraButtons and WindowTitle. The menu opens the game's subclass when there is one.
    /// </summary>
    public class LevelEditor : EditorWindow
    {
        const string Menu = "Reboot/Levels/Level Editor";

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
            _names = Levels.Select((l, i) => !l ? $"{i + 1}  (missing)" : l.levelJson ? (l.name == LevelJsonTools.NumberedName(i, l.levelJson.name) ? $"{i + 1}  {l.levelJson.name}" : $"{i + 1}  {l.name}  ·  {l.levelJson.name}") : $"{i + 1}  {l.name}").ToArray();
            if (SelectedIndex >= Levels.Length) SelectedIndex = Levels.Length - 1;
        }

        static LevelFunnel CurrentFunnelQuiet() => LevelNavigation.EditorCurrentFunnel();

        /// <summary>Picks a level. fromGame: the game already shows it, so it isn't loaded again.</summary>
        protected void Select(int index, bool fromGame = false)
        {
            if (index < 0 || index >= Levels.Length) return;
            SelectedIndex = index;
            var level = Levels[index];
            EditorPrefs.SetString(PrefKey("Selected"), level ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(level)) : "");
            OnLevelSelected(level);
            if (Application.isPlaying) EditorLevelLoader.SetAfterPlay(level);
            if (!fromGame)
            {
                if (Application.isPlaying) LoadInGame(level);
                else if (EditorLevelLoader.AutoLoad) EditorLevelLoader.Load(level);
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
            if (!Application.isPlaying) DrawSceneLevel(level);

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

        /// <summary>Outside Play: the level in the open game scene, or what is missing to show one.</summary>
        void DrawSceneLevel(LevelData level)
        {
            bool isListening = EditorLevelLoader.HasListener || level.LevelPrefab;
            bool isOpen = EditorLevelLoader.IsGameSceneOpen;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!isListening || !isOpen))
                    if (GUILayout.Button(new GUIContent("Load in Scene", "Shows this level in the open game scene, without Play."), GUILayout.Width(110)))
                        EditorLevelLoader.Load(level);
                var shown = EditorLevelLoader.Level;
                using (new EditorGUI.DisabledScope(!shown))
                    if (GUILayout.Button("Clear", GUILayout.Width(50))) EditorLevelLoader.Clear();
                EditorLevelLoader.AutoLoad = GUILayout.Toggle(EditorLevelLoader.AutoLoad,
                    new GUIContent("Auto-load", "Loads a level in the scene when you pick it, when its file is saved and when Play stops. Off: only with Load in Scene."), GUILayout.Width(80));
                GUILayout.Label(!shown ? "In scene: -" : shown == level ? "In scene: this level" : $"In scene: {shown.name}");
                GUILayout.FlexibleSpace();
            }

            if (!isListening)
                EditorGUILayout.HelpBox("No game code builds levels outside Play, so this level can't be shown in the scene. Subscribe to EditorLevelLoader.LoadLevel and ClearLevel in an [InitializeOnLoad] editor class.", MessageType.Warning);
            if (isOpen) return;
            EditorGUILayout.HelpBox("The game scene isn't open, so levels can't be shown in it.", MessageType.Info);
            if (!GUILayout.Button("Open Game Scene", GUILayout.Width(130))) return;
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(EditorLevelLoader.GameScenePath);
                EditorLevelLoader.Load(level);
            }
            GUIUtility.ExitGUI();   // the open scene changed in the middle of drawing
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
                    using (new EditorGUI.DisabledScope(!_hasFunnel))
                    {
                        if (GUILayout.Button(new GUIContent("Set as Selected", "Makes this the saved level counter: the next Play (game scene or boot scene) starts on it."), GUILayout.Width(110)))
                            LevelNavigation.EditorSetAsSelected(level);
                        if (GUILayout.Button(new GUIContent("Play", "Set as Selected, then enter Play in the open scene."), GUILayout.Width(50)))
                            LevelNavigation.EditorPlay(level);
                    }
                }
                if (level.levelJson && GUILayout.Button("Open File", GUILayout.Width(80)))
                    EditorUtility.OpenWithDefaultApp(AssetDatabase.GetAssetPath(level.levelJson));
                DrawExtraButtons();
                GUILayout.FlexibleSpace();
            }

            if (!Application.isPlaying && _hasFunnel)
            {
                int counter = CoreManager.GameLevel;
                string name = counter >= 0 && counter < Levels.Length && Levels[counter] ? Levels[counter].name : "past the funnel's end (repeating levels)";
                EditorGUILayout.LabelField("Selected level", $"{counter + 1}  {name}");
            }
        }
    }
}
