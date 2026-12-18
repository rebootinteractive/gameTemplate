using System.Collections.Generic;
using UnityEngine;

namespace CorePublic.Levels
{
    /// <summary>
    /// Editor-only Play-mode banner listing the problems of a level JSON file that was just saved, like a web
    /// prototype's error page: the level keeps the last good version until the file is fixed. Shown and hidden by
    /// LevelJsonWatcher; never in builds.
    /// </summary>
    [AddComponentMenu("")]
    public class LevelJsonErrorOverlay : MonoBehaviour
    {
#if UNITY_EDITOR
        static LevelJsonErrorOverlay _instance;
        string _title;
        readonly List<string> _lines = new List<string>();
        GUIStyle _style;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => _instance = null;

        public static void Show(string title, IEnumerable<string> problems)
        {
            if (!Application.isPlaying) return;
            if (_instance == null)
            {
                var go = new GameObject("LevelJsonErrors") { hideFlags = HideFlags.HideAndDontSave };
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<LevelJsonErrorOverlay>();
            }
            _instance._title = title;
            _instance._lines.Clear();
            _instance._lines.AddRange(problems);
        }

        public static void Hide()
        {
            if (_instance != null) Destroy(_instance.gameObject);
            _instance = null;
        }

        void OnGUI()
        {
            if (_style == null)
            {
                var bg = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                bg.SetPixel(0, 0, new Color(0.45f, 0.05f, 0.05f, 0.95f));
                bg.Apply();
                _style = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.UpperLeft, wordWrap = true, richText = true,
                    fontSize = Mathf.Max(14, Screen.height / 50), padding = new RectOffset(16, 16, 12, 12),
                };
                _style.normal.background = bg;
                _style.normal.textColor = Color.white;
            }
            var text = $"<b>{_title}</b>\n" + string.Join("\n", _lines) + "\n<i>The last good version is still playing. Save the file again once it's fixed.</i>";
            var width = Screen.width - 32f;
            var height = _style.CalcHeight(new GUIContent(text), width);
            GUI.Box(new Rect(16, 16, width, height), text, _style);
        }
#endif
    }
}
