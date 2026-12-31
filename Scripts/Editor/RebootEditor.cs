using CorePublic.Managers;
using CorePublic.SaveSystem;
using CorePublic.ScriptableObjects;
using UnityEditor;
using UnityEngine;

namespace CorePublic.Editor
{
    public static class RebootEditor
    {
        [MenuItem("Tools/Revert to Prefab %r")]
        public static void Revert()
        {
            GameObject[] selection = Selection.gameObjects;

            if (selection.Length > 0)
            {
                for (int i = 0; i < selection.Length; i++)
                {
                    GameObject obj = selection[i] as GameObject;
                    PrefabUtility.RevertObjectOverride(obj, InteractionMode.UserAction);
                }
            }
            else
            {
                Debug.Log("Cannot revert to prefab - nothing selected");
            }
        }

        [MenuItem("Reboot/Edit Settings")]
        public static void EditSettings()
        {
            var settings = RebootSettings.Instance;

            EditorUtility.FocusProjectWindow();
            Selection.activeObject = settings;
        }

        [MenuItem("Reboot/Clear Save Data %#c")]
        public static void ClearSaveData()
        {
            CoreManager.ClearSaveData();
        }

        [MenuItem("Reboot/Clear Shop Data")]
        public static void ClearShopData()
        {
            SaveStore.ClearPurchases();
            Debug.Log("Shop data cleared!");
        }


        [MenuItem("Reboot/Increase Time Scale %#RIGHT")]
        public static void IncreaseTimeScale()
        {
            float delta = 1;
            if (Time.timeScale < 1)
                delta = .1f;

            Time.timeScale += delta;
            Time.fixedDeltaTime = .02f * Time.timeScale;
            Debug.Log("Time scale increased to " + Time.timeScale);
        }

        [MenuItem("Reboot/Decrease Time Scale %#LEFT")]
        public static void DecreaseTimeScale()
        {
            float delta = 1;
            if (Time.timeScale <= 1)
                delta = .1f;

            Time.timeScale -= delta;
            Time.fixedDeltaTime = .02f * Time.timeScale;
            Debug.Log("Time scale decreased to " + Time.timeScale);
        }

        [MenuItem("Reboot/Switch Fast Mode %#x")]
        public static void SwitchEditorFastStartMode()
        {
            if (EditorSettings.enterPlayModeOptions == EnterPlayModeOptions.None)
            {
                EditorSettings.enterPlayModeOptionsEnabled = true;
                EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload |
                                                      EnterPlayModeOptions.DisableSceneReload;


            }
            else
            {
                EditorSettings.enterPlayModeOptionsEnabled = false;
                EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.None;

            }

            Debug.Log("Editor fast mode enabled: " + EditorSettings.enterPlayModeOptionsEnabled);
        }

        [MenuItem("Reboot/Switch Fast Mode %#x", true)]
        public static bool SwitchEditorFastStartMode_Validate()
        {
            bool isEnabled = EditorSettings.enterPlayModeOptions != EnterPlayModeOptions.None;
            Menu.SetChecked("Reboot/Switch Fast Mode", isEnabled);
            return true;
        }

        public static bool IsFastModeEnabled()
        {
            return EditorSettings.enterPlayModeOptions != EnterPlayModeOptions.None;
        }
    }


}