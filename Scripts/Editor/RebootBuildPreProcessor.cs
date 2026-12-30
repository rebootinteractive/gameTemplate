using CorePublic.ScriptableObjects;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CorePublic.Editor
{
    public class RebootBuildPreProcessor : IPreprocessBuildWithReport
    {
        public int callbackOrder { get; }

        public void OnPreprocessBuild(BuildReport report)
        {
            var rebootSettings = RebootSettings.Instance;
            if (!rebootSettings)
            {
                throw new BuildFailedException("Reboot Settings does not exist!");
            }

            bool passedCheck = rebootSettings.ReadyToBuild(out string errorLog);
            if (!passedCheck)
            {
                throw new BuildFailedException(errorLog);
            }

            rebootSettings.SetBuiltNumber(BuildNumber(report.summary.platform));
            // Runs once the build is over, also when it failed, so the number never ends up in a commit.
            EditorApplication.delayCall += () => rebootSettings.SetBuiltNumber("");
        }

        private static string BuildNumber(BuildTarget platform)
        {
            switch (platform)
            {
                case BuildTarget.iOS: return PlayerSettings.iOS.buildNumber;
                case BuildTarget.Android: return PlayerSettings.Android.bundleVersionCode.ToString();
                default: return "";
            }
        }
    }
}