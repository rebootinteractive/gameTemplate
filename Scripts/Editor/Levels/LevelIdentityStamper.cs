using CorePublic.ScriptableObjects;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CorePublic.Editor.Levels
{
    /// <summary>
    /// Keeps every LevelData's stable key (<see cref="LevelData.LevelGuid"/>, the asset's GUID) and prefab content hash
    /// written into the asset, so builds can read them: after each script reload, when level assets are imported or
    /// moved, and before each build (which also saves them).
    /// </summary>
    public class LevelIdentityStamper : AssetPostprocessor, IPreprocessBuildWithReport
    {
        public int callbackOrder => -100;

        [InitializeOnLoadMethod]
        static void AfterReload()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += () => StampAll(save: false);
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            bool any = false;
            foreach (var path in imported) any |= Stamp(path);
            foreach (var path in moved) any |= Stamp(path);
            if (any) AssetDatabase.SaveAssets();
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            int changed = StampAll(save: true);
            if (changed > 0) Debug.Log($"[Levels] Stamped the level id or content hash of {changed} level asset(s) before the build.");
        }

        /// <summary>Stamps every LevelData in the project. Returns how many changed.</summary>
        public static int StampAll(bool save)
        {
            int changed = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(LevelData)))
            {
                var level = AssetDatabase.LoadAssetAtPath<LevelData>(AssetDatabase.GUIDToAssetPath(guid));
                if (level && level.StampIdentity()) changed++;
            }

            if (changed > 0 && save) AssetDatabase.SaveAssets();
            return changed;
        }

        static bool Stamp(string path)
        {
            if (!path.EndsWith(".asset")) return false;
            var level = AssetDatabase.LoadAssetAtPath<LevelData>(path);
            return level && level.StampIdentity();
        }
    }
}
