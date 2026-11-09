using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SubGame
{
    /// <summary>
    /// The helm's sonar scope, drawn on the dash CRT's tube (playtest pass C, UI-002 and UI-006): heading-up, with range
    /// rings, a bearing ring ticked every 10 degrees, the lubber line at the bow, a north mark, the sweep and its
    /// afterglow, sonar returns that fade after the sweep paints them, the plotted ruin as a diamond once it is in range,
    /// the course bug (a solid triangle outside the ring at the ruin's bearing) and the steering arc: a bold stretch of
    /// the ring from the bow to the bug with chevrons marching the way to turn (2026-10 playtest: the bug alone was easy
    /// to misread). Painter2D into the CRT's render texture, under the text rows; <see cref="HelmDisplay"/> feeds it and
    /// repaints it every frame while it runs.
    /// </summary>
    public sealed class SonarScope : VisualElement
    {
        public struct Return
        {
            /// <summary>Absolute bearing in degrees (clockwise from world +Z).</summary>
            public float Bearing;
            public float Range01;
            /// <summary>Brightness 0..1 (fades with the time since the sweep painted it).</summary>
            public float Strength;
        }

        private const int GlowSlices = 14;
        private const float GlowSpan = 42f;
        private const float SteerDeadband = 5f;
        private const float ChevronSpacing = 14f;

        public Color Ink = new Color32(255, 192, 122, 255);
        /// <summary>The sub's heading in degrees: the scope is heading-up, so world bearings rotate by it.</summary>
        public float Heading;
        /// <summary>The sweep's bearing relative to the bow, degrees.</summary>
        public float Sweep;
        public bool Transmitting;
        /// <summary>0..1 flash of the rings right after a ping.</summary>
        public float Ping;
        /// <summary>Absolute bearing of the plotted ruin, or NaN for none.</summary>
        public float CourseBearing = float.NaN;
        /// <summary>The plotted ruin's range as a fraction of the scope range (drawn only when inside), and how bright
        /// its last paint is.</summary>
        public float CourseRange01 = -1f;
        public float CourseStrength;
        public readonly List<Return> Returns = new List<Return>(256);

        private readonly Label north;
        private readonly List<Return>[] buckets = new List<Return>[6];

        public SonarScope()
        {
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0;
            style.top = 0;
            style.right = 0;
            style.bottom = 0;
            for (int i = 0; i < buckets.Length; i++) buckets[i] = new List<Return>(64);
            north = new Label("N") { pickingMode = PickingMode.Ignore };
            north.style.position = Position.Absolute;
            north.style.unityTextAlign = TextAnchor.MiddleCenter;
            north.style.width = 60;
            north.style.height = 60;
            north.style.marginLeft = -30;
            north.style.marginTop = -30;
            north.style.paddingLeft = 0;
            north.style.paddingRight = 0;
            north.style.paddingTop = 0;
            north.style.paddingBottom = 0;
            north.style.fontSize = 44;
            UiFonts.Use(north, UiFonts.Terminal);
            Add(north);
            generateVisualContent += Draw;
        }

        /// <summary>Call once per frame after setting the fields: moves the north letter and repaints.</summary>
        public void Refresh()
        {
            Rect r = contentRect;
            if (r.width > 1f)
            {
                float radius = Radius(r);
                Vector2 p = Polar(r.center, radius * 1.17f, -Heading);
                north.style.left = p.x;
                north.style.top = p.y;
                north.style.color = new Color(Ink.r, Ink.g, Ink.b, 0.8f);
            }

            MarkDirtyRepaint();
        }

        private static float Radius(Rect r) => Mathf.Min(r.width, r.height) * 0.4f;

        /// <summary>A point at a bearing (degrees clockwise from up) and distance from the centre, in panel pixels (y down).</summary>
        private static Vector2 Polar(Vector2 c, float distance, float bearing)
        {
            float a = bearing * Mathf.Deg2Rad;
            return new Vector2(c.x + Mathf.Sin(a) * distance, c.y - Mathf.Cos(a) * distance);
        }

        private Color InkA(float alpha) => new Color(Ink.r, Ink.g, Ink.b, Mathf.Clamp01(alpha));

        private void Draw(MeshGenerationContext ctx)
        {
            Rect r = contentRect;
            if (r.width < 1f) return;
            Vector2 c = r.center;
            float radius = Radius(r);
            Painter2D p = ctx.painter2D;
            p.lineCap = LineCap.Butt;
            p.lineJoin = LineJoin.Miter;

            // Afterglow behind the sweep, then the rings over it.
            if (Transmitting)
            {
                for (int k = 0; k < GlowSlices; k++)
                {
                    float t0 = k / (float)GlowSlices, t1 = (k + 1) / (float)GlowSlices;
                    float a0 = Sweep - t1 * GlowSpan, a1 = Sweep - t0 * GlowSpan;
                    float fade = 1f - t0;
                    p.fillColor = InkA(0.2f * fade * fade);
                    p.BeginPath();
                    p.MoveTo(c);
                    p.Arc(c, radius, Angle.Degrees(a0 - 90f), Angle.Degrees(a1 - 90f));
                    p.ClosePath();
                    p.Fill();
                }
            }

            float ring = 0.3f + 0.35f * Ping;
            p.lineWidth = 3f;
            for (int i = 1; i <= 3; i++)
            {
                p.strokeColor = InkA(i == 3 ? ring + 0.2f : ring);
                p.BeginPath();
                p.Arc(c, radius * i / 3f, Angle.Degrees(0f), Angle.Degrees(360f));
                p.ClosePath();
                p.Stroke();
            }

            // Bearing ring: minor ticks every 10 degrees, majors every 30, in world bearings (they turn with the boat).
            for (int b = 0; b < 360; b += 10)
            {
                bool major = b % 30 == 0;
                float rel = b - Heading;
                p.lineWidth = major ? 4f : 3f;
                p.strokeColor = InkA(major ? 0.75f : 0.45f);
                p.BeginPath();
                p.MoveTo(Polar(c, radius, rel));
                p.LineTo(Polar(c, radius * (major ? 1.07f : 1.04f), rel));
                p.Stroke();
            }

            // Lubber line: the bow, fixed at the top.
            p.lineWidth = 5f;
            p.strokeColor = InkA(0.95f);
            p.BeginPath();
            p.MoveTo(Polar(c, radius * 0.9f, 0f));
            p.LineTo(Polar(c, radius * 1.1f, 0f));
            p.Stroke();

            // Own boat: a small cross.
            p.lineWidth = 3f;
            p.strokeColor = InkA(0.7f);
            p.BeginPath();
            p.MoveTo(c + new Vector2(-10f, 0f));
            p.LineTo(c + new Vector2(10f, 0f));
            p.MoveTo(c + new Vector2(0f, -12f));
            p.LineTo(c + new Vector2(0f, 8f));
            p.Stroke();

            DrawReturns(p, c, radius);

            if (Transmitting)
            {
                p.lineWidth = 5f;
                p.strokeColor = InkA(0.95f);
                p.BeginPath();
                p.MoveTo(c);
                p.LineTo(Polar(c, radius, Sweep));
                p.Stroke();
            }

            if (!float.IsNaN(CourseBearing))
            {
                float rel = CourseBearing - Heading;
                DrawSteer(p, c, radius, Mathf.DeltaAngle(Heading, CourseBearing));
                // The bug: a solid triangle outside the ring, pointing in.
                p.fillColor = InkA(1f);
                p.BeginPath();
                p.MoveTo(Polar(c, radius * 1.09f, rel));
                p.LineTo(Polar(c, radius * 1.24f, rel - 4.5f));
                p.LineTo(Polar(c, radius * 1.24f, rel + 4.5f));
                p.ClosePath();
                p.Fill();
                if (CourseRange01 >= 0f && CourseRange01 <= 1f && CourseStrength > 0.02f)
                {
                    Vector2 at = Polar(c, radius * CourseRange01, rel);
                    p.lineWidth = 4f;
                    p.strokeColor = InkA(0.25f + 0.75f * CourseStrength);
                    p.BeginPath();
                    p.MoveTo(at + new Vector2(0f, -16f));
                    p.LineTo(at + new Vector2(16f, 0f));
                    p.LineTo(at + new Vector2(0f, 16f));
                    p.LineTo(at + new Vector2(-16f, 0f));
                    p.ClosePath();
                    p.Stroke();
                }
            }
        }

        /// <summary>The steering arc: the ring from the bow round to the course (the short way), pulsing, with chevrons
        /// marching along it toward the bug. Nothing within a few degrees of the course.</summary>
        private void DrawSteer(Painter2D p, Vector2 c, float radius, float rel)
        {
            if (Mathf.Abs(rel) < SteerDeadband) return;
            float now = UnityEngine.Time.time;
            float s = Mathf.Sign(rel);
            p.lineWidth = 14f;
            p.strokeColor = InkA(0.5f + 0.35f * (0.5f + 0.5f * Mathf.Sin(now * 5f)));
            p.BeginPath();
            // Arc angles run clockwise from +X; bearings clockwise from up.
            p.Arc(c, radius, Angle.Degrees(Mathf.Min(0f, rel) - 90f), Angle.Degrees(Mathf.Max(0f, rel) - 90f));
            p.Stroke();

            p.lineWidth = 6f;
            p.strokeColor = InkA(1f);
            p.BeginPath();
            float span = Mathf.Abs(rel);
            for (float k = Mathf.Repeat(now * 1.2f, 1f) * ChevronSpacing; k < span - 4f; k += ChevronSpacing)
            {
                float a = s * k * Mathf.Deg2Rad;
                Vector2 at = Polar(c, radius * 0.93f, s * k);
                Vector2 travel = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * s;   // along the ring, the way to turn
                Vector2 outward = new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
                p.MoveTo(at - travel * 11f + outward * 15f);
                p.LineTo(at + travel * 11f);
                p.LineTo(at - travel * 11f - outward * 15f);
            }

            p.Stroke();
        }

        private void DrawReturns(Painter2D p, Vector2 c, float radius)
        {
            for (int i = 0; i < buckets.Length; i++) buckets[i].Clear();
            for (int i = 0; i < Returns.Count; i++)
            {
                Return ret = Returns[i];
                if (ret.Strength <= 0.04f || ret.Range01 < 0f || ret.Range01 > 1f) continue;
                int bucket = Mathf.Clamp(Mathf.FloorToInt(ret.Strength * buckets.Length), 0, buckets.Length - 1);
                buckets[bucket].Add(ret);
            }

            const float half = 5f;
            for (int i = 0; i < buckets.Length; i++)
            {
                List<Return> list = buckets[i];
                if (list.Count == 0) continue;
                p.fillColor = InkA((i + 0.5f) / buckets.Length * 0.95f);
                p.BeginPath();
                for (int k = 0; k < list.Count; k++)
                {
                    Vector2 at = Polar(c, radius * list[k].Range01, list[k].Bearing - Heading);
                    p.MoveTo(at + new Vector2(-half, -half));
                    p.LineTo(at + new Vector2(half, -half));
                    p.LineTo(at + new Vector2(half, half));
                    p.LineTo(at + new Vector2(-half, half));
                    p.ClosePath();
                }

                p.Fill();
            }
        }
    }
}
