#if ODIN_INSPECTOR
using CorePublic.ScriptableObjects;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace CorePublic.Editor.Settings
{
    /// <summary>Adds Copy Remote Key to the right-click menu of a settings asset's fields when Odin draws them.</summary>
    [DrawerPriority(DrawerPriorityLevel.WrapperPriority)]
    internal sealed class SettingsKeyOdinMenu<T> : OdinValueDrawer<T>, IDefinesGenericMenuItems
    {
        protected override bool CanDrawValueProperty(InspectorProperty property)
        {
            var root = property.Tree.TargetType;
            return root != null && root.IsDefined(typeof(SettingsTabAttribute), false) &&
                   SettingsTab.IsGlobalType(root) && IsTopLevelField(property);
        }

        protected override void DrawPropertyLayout(GUIContent label) => CallNextDrawer(label);

        public void PopulateGenericMenu(InspectorProperty property, GenericMenu genericMenu)
        {
            var type = property.Tree.TargetType;
            var name = property.Name;
            genericMenu.AddItem(new GUIContent($"Copy Remote Key ({SettingsFields.RemoteKey(type, name)})"), false,
                () => SettingsWindow.CopyRemoteKey(type, name));
        }

        private static bool IsTopLevelField(InspectorProperty property)
        {
            return property.ParentValueProperty == null || property.ParentValueProperty == property.Tree.RootProperty;
        }
    }
}
#endif
