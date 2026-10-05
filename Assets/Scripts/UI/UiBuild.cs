using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace SubGame
{
    /// <summary>Tiny helpers for building UI Toolkit trees in code with the SubGame.uss classes.</summary>
    public static class UiBuild
    {
        public static VisualElement Div(VisualElement parent, string classes = null)
        {
            var e = new VisualElement();
            AddClasses(e, classes);
            parent?.Add(e);
            return e;
        }

        public static Label Text(VisualElement parent, string text, string classes = null)
        {
            var l = new Label(text);
            AddClasses(l, classes);
            parent?.Add(l);
            return l;
        }

        public static Button Btn(VisualElement parent, string text, Action onClick, string classes = null)
        {
            var b = new Button { text = text };
            b.AddToClassList("sg-button");
            AddClasses(b, classes);
            b.clicked += () => AudioDirector.PlayUI(SfxId.UiClick);
            if (onClick != null) b.clicked += onClick;
            b.RegisterCallback<PointerEnterEvent>(_ => AudioDirector.PlayUI(SfxId.UiHover, 0.5f));
            parent?.Add(b);
            return b;
        }

        public static VisualElement Bar(VisualElement parent, out VisualElement fill)
        {
            VisualElement bar = Div(parent, "bar");
            fill = Div(bar, "bar__fill");
            return bar;
        }

        public static void SetFill(VisualElement fill, float fraction)
        {
            float pct = fraction < 0f ? 0f : (fraction > 1f ? 100f : fraction * 100f);
            fill.style.width = Length.Percent(pct);
            fill.EnableInClassList("bar__fill--warn", fraction < 0.35f && fraction >= 0.15f);
            fill.EnableInClassList("bar__fill--alarm", fraction < 0.15f);
        }

        public static void Show(VisualElement e, bool visible) => e.EnableInClassList("sg-hidden", !visible);

        private static void AddClasses(VisualElement e, string classes)
        {
            if (string.IsNullOrEmpty(classes)) return;
            foreach (string c in classes.Split(' '))
            {
                if (c.Length > 0) e.AddToClassList(c);
            }
        }
    }

    /// <summary>Caches formatted numbers so HUD readouts never allocate once a value has been seen.</summary>
    public sealed class CachedText
    {
        private readonly Dictionary<int, string> cache = new Dictionary<int, string>();
        private readonly Func<int, string> format;

        public CachedText(Func<int, string> format) => this.format = format;

        public string Get(int value)
        {
            if (!cache.TryGetValue(value, out string s))
            {
                s = format(value);
                if (cache.Count < 4096) cache[value] = s;
            }

            return s;
        }
    }
}
