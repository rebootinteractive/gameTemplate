using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace CorePublic.Debugging
{
    /// <summary>
    /// The text <see cref="DebugStats"/> shows in the bottom right corner: FPS, then every added line. Builds itself, so
    /// no scene or prefab needs it, and never takes a touch.
    /// </summary>
    internal class DebugStatsText : MonoBehaviour
    {
        private const float RefreshSeconds = 0.5f;
        private const int FontSize = 28;
        private const float Margin = 16f;
        private const int SortingOrder = 99;   // above the game's UI, under the debug panel
        private static readonly Vector2 ReferenceResolution = new Vector2(1080, 1920);

        private readonly StringBuilder _builder = new StringBuilder();
        private Text _text;
        private int _frames;
        private float _seconds;

        public static DebugStatsText Create()
        {
            var go = new GameObject("[DebugStats]");
            DontDestroyOnLoad(go);
            return go.AddComponent<DebugStatsText>();
        }

        private void Awake()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;

            _text = new GameObject("Text").AddComponent<Text>();
            _text.transform.SetParent(transform, false);
            _text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _text.fontSize = FontSize;
            _text.alignment = TextAnchor.LowerRight;
            _text.horizontalOverflow = HorizontalWrapMode.Overflow;
            _text.verticalOverflow = VerticalWrapMode.Overflow;
            _text.raycastTarget = false;
            _text.gameObject.AddComponent<Outline>().effectColor = Color.black;   // readable on a light game too

            var rect = _text.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 0);
            rect.anchoredPosition = new Vector2(-Margin, Margin);
            Refresh("-");
        }

        private void Update()
        {
            _text.color = DebugStats.TextColor;   // Text ignores a value it already has
            _frames++;
            _seconds += Time.unscaledDeltaTime;
            if (_seconds < RefreshSeconds) return;

            float fps = _frames / _seconds;
            Refresh($"{fps:0}  ({1000f / fps:0.0} ms)");
            _frames = 0;
            _seconds = 0;
        }

        private void Refresh(string fps)
        {
            _builder.Clear().Append("FPS: ").Append(fps);
            DebugStats.Write(_builder);
            _text.text = _builder.ToString();
        }
    }
}
