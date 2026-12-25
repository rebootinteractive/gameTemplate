#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && ENABLE_LEGACY_INPUT_MANAGER
using CorePublic.Managers;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CorePublic.Levels
{
    /// <summary>
    /// Level keys for fast level work in Play mode (Editor and development builds): R plays the level on screen again,
    /// Left / Right arrow load the previous / next level in the funnel, also from the win and lose screens. Shows
    /// "Level 4 · file" for a moment after each jump. Ignored while typing in a text field.
    /// Needs the game's ILevelLoader (LevelNavigation). No scene setup: it makes its own object each Play session.
    /// </summary>
    public class LevelShortcuts : MonoBehaviour
    {
        const float LabelSeconds = 1.5f;
        static LevelShortcuts _instance;
        string _label;
        float _labelUntil;
        GUIStyle _style;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => _instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (_instance) return;
            var go = new GameObject("[LevelShortcuts]");   // DontDestroyOnLoad: gone when Play stops, so one per session
            DontDestroyOnLoad(go);
            go.AddComponent<LevelShortcuts>();
        }

        void Awake()
        {
            if (_instance && _instance != this) { Destroy(gameObject); return; }
            _instance = this;
        }

        void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        void Update()
        {
            if (_instance != this || !LevelNavigation.CanLoad || IsTyping()) return;
            bool done = false;
            if (Input.GetKeyDown(KeyCode.R)) done = LevelNavigation.Restart();
            else if (Input.GetKeyDown(KeyCode.RightArrow)) done = LevelNavigation.Step(+1);
            else if (Input.GetKeyDown(KeyCode.LeftArrow)) done = LevelNavigation.Step(-1);
            if (!done) return;

            int index = LevelNavigation.Counter;   // the level just asked for (it loads over the next frames)
            var data = LevelManager.Instance.FunnelLibrary.GetLevel(Mathf.Min(index, LevelNavigation.LevelCount - 1));
            _label = data && data.levelJson ? $"Level {index + 1} · {data.levelJson.name}" : $"Level {index + 1}";
            _labelUntil = Time.unscaledTime + LabelSeconds;
            Debug.Log($"[LevelShortcuts] {_label}");
        }

        /// <summary>A text field (TextMesh Pro or legacy UI) has the focus, so the keys belong to it.</summary>
        static bool IsTyping()
        {
            var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            if (!selected) return false;
            if (selected.TryGetComponent(out TMP_InputField tmp)) return tmp.isFocused;
            return selected.TryGetComponent(out InputField legacy) && legacy.isFocused;
        }

        void OnGUI()
        {
            if (_instance != this || _label == null || Time.unscaledTime > _labelUntil) return;
            _style ??= new GUIStyle(GUI.skin.box) { fontSize = Mathf.RoundToInt(Screen.height * 0.03f), alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            var size = _style.CalcSize(new GUIContent(_label)) + new Vector2(30, 16);
            GUI.Box(new Rect((Screen.width - size.x) / 2f, Screen.height * 0.12f, size.x, size.y), _label, _style);
        }
    }
}
#endif
