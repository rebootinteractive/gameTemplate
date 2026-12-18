using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace CorePublic.Editor.ServerBuild
{
    /// <summary>
    /// Puts a "Build" button right of the Play / Pause / Step buttons; it starts <see cref="ServerBuild"/>
    /// for all platforms. Unity 6000.0 has no public API for the main toolbar, so the button is added to
    /// the toolbar's UI through reflection. If a Unity version changes that, the button just doesn't show
    /// (one warning in the console) and Reboot > Build On Server still works.
    /// </summary>
    [InitializeOnLoad]
    internal static class ServerBuildToolbar
    {
        private const string ButtonName = "RebootServerBuildButton";
        private const string PlayModeZone = "ToolbarZonePlayMode";

        private static Button _button;
        private static bool _gaveUp;
        private static double _nextTry;

        static ServerBuildToolbar()
        {
            EditorApplication.update -= Update;
            EditorApplication.update += Update;
        }

        private static void Update()
        {
            if (_button != null)
            {
                _button.SetEnabled(!ServerBuild.IsRunning);
                _button.text = ServerBuild.IsRunning ? "Building…" : "Build";
                // A layout change rebuilds the toolbar; add the button again when that happens.
                if (_button.panel != null) return;
                _button = null;
            }

            if (_gaveUp || EditorApplication.timeSinceStartup < _nextTry) return;
            _nextTry = EditorApplication.timeSinceStartup + 1;

            var zone = FindPlayModeZone(out bool apiMissing);
            if (apiMissing)
            {
                _gaveUp = true;
                Debug.LogWarning("[Build on server] This Unity version's toolbar can't take the Build button. " +
                                 "Use Reboot > Build On Server instead.");
                return;
            }

            if (zone == null) return; // The toolbar isn't built yet; try again in a second.

            zone.Q(ButtonName)?.RemoveFromHierarchy();
            _button = new Button(() => ServerBuild.Start("all"))
            {
                name = ButtonName,
                text = "Build",
                tooltip = "Build this branch's pushed commit on the build server (Jenkins), " +
                          "all platforms, force mode. Status in #builds.\n" +
                          "Single platform: Reboot > Build On Server.",
            };
            _button.AddToClassList("unity-toolbar-button");
            _button.AddToClassList("unity-editor-toolbar-element");
            _button.style.marginLeft = 6;
            _button.style.paddingLeft = 6;
            _button.style.paddingRight = 6;
            zone.Add(_button);
        }

        private static VisualElement FindPlayModeZone(out bool apiMissing)
        {
            apiMissing = false;

            var toolbarType = typeof(EditorWindow).Assembly.GetType("UnityEditor.Toolbar") ??
                              AppDomain.CurrentDomain.GetAssemblies()
                                  .Select(a => a.GetType("UnityEditor.Toolbar"))
                                  .FirstOrDefault(t => t != null);
            var rootField = toolbarType?.GetField("m_Root", BindingFlags.NonPublic | BindingFlags.Instance);
            if (rootField == null)
            {
                apiMissing = true;
                return null;
            }

            var toolbar = toolbarType.GetField("get", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                ?.GetValue(null) as Object;
            if (toolbar == null)
                toolbar = Resources.FindObjectsOfTypeAll(toolbarType).FirstOrDefault();
            if (toolbar == null) return null;

            var root = rootField.GetValue(toolbar) as VisualElement;
            return root?.Q(PlayModeZone);
        }
    }
}
