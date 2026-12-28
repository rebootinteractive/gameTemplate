using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace CorePublic.Debugging
{
    /// <summary>
    /// The live numbers a developer or tester reads on screen while playing. Any system adds its own line from its own
    /// code, e.g. in a [RuntimeInitializeOnLoadMethod(BeforeSceneLoad)] method:
    /// <code>DebugStats.Add("Lives", () => LifeManager.Instance ? LifeManager.Instance.LifeCount.ToString() : null);</code>
    /// Nothing is shown, or read, until <see cref="Visible"/> is switched on; the game's debug panel does that.
    /// </summary>
    public static class DebugStats
    {
        private struct Stat
        {
            public string Name;
            public Func<string> Value;
        }

        private static readonly List<Stat> Stats = new List<Stat>();
        private static DebugStatsText _text;

        // Enter Play Mode reloads are off: statics survive between Play sessions.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Stats.Clear();
            TextColor = Color.white;
            _text = null;
            CoreDebugStats.Register();   // here, so core's lines always come before the game's
        }

        /// <summary>Colour of the text; it always has a black outline.</summary>
        public static Color TextColor { get; set; } = Color.white;

        /// <summary>Shows or hides the text. Hidden costs nothing: the object doesn't exist.</summary>
        public static bool Visible
        {
            get => _text;
            set
            {
                if (value == Visible) return;
                if (value)
                {
                    _text = DebugStatsText.Create();
                }
                else
                {
                    UnityEngine.Object.Destroy(_text.gameObject);
                    _text = null;
                }
            }
        }

        /// <summary>
        /// Adds a line, or replaces the one with the same name. Lines are shown in the order they were added.
        /// The line is left out while <paramref name="value"/> returns null or empty (e.g. its manager isn't loaded).
        /// </summary>
        public static void Add(string name, Func<string> value)
        {
            var stat = new Stat { Name = name, Value = value };
            int index = Stats.FindIndex(s => s.Name == name);
            if (index >= 0) Stats[index] = stat;
            else Stats.Add(stat);
        }

        public static void Remove(string name) => Stats.RemoveAll(s => s.Name == name);

        internal static void Write(StringBuilder text)
        {
            foreach (var stat in Stats)
            {
                string value;
                try
                {
                    value = stat.Value();
                }
                catch (Exception e)
                {
                    // One broken line must not hide the others.
                    value = e.GetType().Name;
                }

                if (!string.IsNullOrEmpty(value)) text.Append('\n').Append(stat.Name).Append(": ").Append(value);
            }
        }
    }
}
