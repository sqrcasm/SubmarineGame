using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SubGame
{
    /// <summary>
    /// A stamped iron plate holding a column of rows (playtest pass C): actions, sliders (stamped groove, brass knob,
    /// 10% notches), on/off switches and choices. One focus model serves keys, pad and mouse: W/S or the d-pad move,
    /// A/D adjust, Enter/Space/E or the pad's south button activate, hovering focuses, clicking activates and dragging a
    /// groove sets it. The focused row's description shows under the rows.
    /// </summary>
    public sealed class PlateMenu
    {
        public abstract class Row
        {
            public string Label;
            public string Description;
            public Func<bool> Enabled;
            internal VisualElement Element;
            public bool IsEnabled => Enabled == null || Enabled();
            internal abstract void Build(PlateMenu menu, VisualElement parent);
            internal virtual void Refresh() { }
            internal virtual void Activate() { }
            internal virtual void Adjust(int dir) { }
            internal virtual void PointerAt(float x01) { }
        }

        public sealed class ActionRow : Row
        {
            public Action OnSelect;
            private Label label;

            internal override void Build(PlateMenu menu, VisualElement parent)
            {
                Element = UiBuild.Div(parent, "item");
                UiBuild.Div(Element, "item__bar");
                label = UiBuild.Text(Element, Label, "item__label");
            }

            internal override void Refresh()
            {
                label.text = Label;
                Element.EnableInClassList("item--disabled", !IsEnabled);
            }

            internal override void Activate()
            {
                if (!IsEnabled)
                {
                    AudioDirector.PlayUI(SfxId.UiDeny);
                    return;
                }

                AudioDirector.PlayUI(SfxId.UiClick);
                OnSelect?.Invoke();
            }
        }

        public sealed class SliderRow : Row
        {
            public Func<float> Get;
            public Action<float> Set;
            public float Min, Max = 1f, Step = 0.05f;
            public Func<float, string> Format;
            private VisualElement knob;
            private Label value;

            internal override void Build(PlateMenu menu, VisualElement parent)
            {
                Element = UiBuild.Div(parent, "setting");
                UiBuild.Text(Element, Label, "setting__name");
                VisualElement groove = UiBuild.Div(Element, "groove");
                UiBuild.Div(groove, "groove__track");
                for (int i = 0; i <= 10; i++)
                {
                    VisualElement tick = UiBuild.Div(groove, i % 5 == 0 ? "groove__tick groove__tick--major" : "groove__tick");
                    tick.style.left = Mathf.Round(i * 29.8f);
                }

                knob = UiBuild.Div(groove, "groove__knob");
                value = UiBuild.Text(Element, string.Empty, "value");
                groove.RegisterCallback<PointerDownEvent>(e =>
                {
                    menu.Focus(this);
                    PointerAt(e.localPosition.x / 300f);
                    groove.CapturePointer(e.pointerId);
                });
                groove.RegisterCallback<PointerMoveEvent>(e =>
                {
                    if (groove.HasPointerCapture(e.pointerId)) PointerAt(e.localPosition.x / 300f);
                });
                groove.RegisterCallback<PointerUpEvent>(e => groove.ReleasePointer(e.pointerId));
            }

            internal override void Refresh()
            {
                float v = Get();
                float t = Mathf.InverseLerp(Min, Max, v);
                knob.style.left = Mathf.Round(t * 300f);
                value.text = Format != null ? Format(v) : Mathf.RoundToInt(t * 100f).ToString("000") + " %";
            }

            internal override void Adjust(int dir)
            {
                float v = Mathf.Clamp(Get() + dir * Step * (Max - Min), Min, Max);
                Set(Mathf.Round((v - Min) / ((Max - Min) * Step)) * (Max - Min) * Step + Min);
                AudioDirector.PlayUI(SfxId.UiHover, 0.6f);
            }

            internal override void PointerAt(float x01)
            {
                float t = Mathf.Clamp01(x01);
                float steps = Mathf.Round(t / Step) * Step;
                Set(Mathf.Lerp(Min, Max, steps));
            }
        }

        public sealed class ToggleRow : Row
        {
            public Func<bool> Get;
            public Action<bool> Set;
            private Label on, off;

            internal override void Build(PlateMenu menu, VisualElement parent)
            {
                Element = UiBuild.Div(parent, "setting");
                UiBuild.Text(Element, Label, "setting__name");
                VisualElement sw = UiBuild.Div(Element, "switch");
                on = UiBuild.Text(sw, "ON", "switch__seg");
                off = UiBuild.Text(sw, "OFF", "switch__seg");
                on.RegisterCallback<PointerDownEvent>(_ => { menu.Focus(this); Set(true); AudioDirector.PlayUI(SfxId.UiClick); });
                off.RegisterCallback<PointerDownEvent>(_ => { menu.Focus(this); Set(false); AudioDirector.PlayUI(SfxId.UiClick); });
            }

            internal override void Refresh()
            {
                bool v = Get();
                on.EnableInClassList("switch__seg--on", v);
                off.EnableInClassList("switch__seg--on", !v);
            }

            internal override void Activate()
            {
                Set(!Get());
                AudioDirector.PlayUI(SfxId.UiClick);
            }

            internal override void Adjust(int dir) => Activate();
        }

        public sealed class ChoiceRow : Row
        {
            public string[] Options;
            public Func<int> Get;
            public Action<int> Set;
            private Label[] segs;

            internal override void Build(PlateMenu menu, VisualElement parent)
            {
                Element = UiBuild.Div(parent, "setting");
                UiBuild.Text(Element, Label, "setting__name");
                VisualElement sw = UiBuild.Div(Element, "switch");
                segs = new Label[Options.Length];
                for (int i = 0; i < Options.Length; i++)
                {
                    int index = i;
                    segs[i] = UiBuild.Text(sw, Options[i], "switch__seg");
                    segs[i].RegisterCallback<PointerDownEvent>(_ => { menu.Focus(this); Set(index); AudioDirector.PlayUI(SfxId.UiClick); });
                }
            }

            internal override void Refresh()
            {
                int v = Get();
                for (int i = 0; i < segs.Length; i++) segs[i].EnableInClassList("switch__seg--on", i == v);
            }

            internal override void Activate() => Adjust(1);

            internal override void Adjust(int dir)
            {
                Set((Get() + dir + Options.Length) % Options.Length);
                AudioDirector.PlayUI(SfxId.UiClick);
            }
        }

        private readonly VisualElement rowsRoot;
        private readonly Label description;
        private readonly List<Row> rows = new List<Row>();
        private int focus;

        public PlateMenu(VisualElement rowsParent, Label descriptionLabel)
        {
            rowsRoot = rowsParent;
            description = descriptionLabel;
        }

        public int Focused => focus;

        public void SetRows(IEnumerable<Row> newRows, int focusIndex = 0)
        {
            rowsRoot.Clear();
            rows.Clear();
            foreach (Row r in newRows)
            {
                rows.Add(r);
                r.Build(this, rowsRoot);
                Row captured = r;
                // Focus follows the mouse only when it moves: a resting pointer must not steal the keyboard's focus
                // when the plate opens, rebuilds a row or the screen changes size (it used to, and Enter then hit the
                // row under the cursor).
                r.Element.RegisterCallback<PointerMoveEvent>(e => { if (e.deltaPosition.sqrMagnitude > 0.01f) Focus(captured); });
                if (r is ActionRow) r.Element.RegisterCallback<PointerDownEvent>(e => { if (e.button == 0) { Focus(captured); captured.Activate(); } });
            }

            focus = Mathf.Clamp(focusIndex, 0, Mathf.Max(0, rows.Count - 1));
            Refresh();
        }

        public void Focus(Row row)
        {
            int i = rows.IndexOf(row);
            if (i < 0 || i == focus) return;
            focus = i;
            AudioDirector.PlayUI(SfxId.UiHover, 0.5f);
            Refresh();
        }

        public void Refresh()
        {
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                r.Refresh();
                r.Element.EnableInClassList(r is ActionRow ? "item--focus" : "setting--focus", i == focus);
            }

            if (description != null)
            {
                string d = focus < rows.Count ? rows[focus].Description : null;
                description.text = d ?? string.Empty;
                UiBuild.Show(description, !string.IsNullOrEmpty(d));
            }
        }

        public void Move(int dir)
        {
            if (rows.Count == 0) return;
            focus = (focus + dir + rows.Count) % rows.Count;
            AudioDirector.PlayUI(SfxId.UiHover, 0.5f);
            Refresh();
        }

        public void Adjust(int dir)
        {
            if (focus < rows.Count) rows[focus].Adjust(dir);
            Refresh();
        }

        public void Activate()
        {
            if (focus < rows.Count) rows[focus].Activate();
            Refresh();
        }
    }
}
