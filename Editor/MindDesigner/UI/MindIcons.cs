using System;
using System.Collections.Generic;
using Greeny.AI.GOAP;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.MindDesigning
{
    /// <summary>
    /// The pictograms on action cards, drawn as vectors on a 24 x 24 grid. A strategy class picks one with
    /// <see cref="GoapInfoAttribute.Icon"/>; a project can add its own with <see cref="Register"/>.
    /// </summary>
    public static class MindIcons
    {
        private const string Fallback = "gear";

        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        private static readonly Dictionary<string, Action<Pen>> s_icons = new()
        {
            ["attack"] = p => { p.Circle(12, 12, 7); p.Line(12, 2, 12, 8); p.Line(12, 16, 12, 22); p.Line(2, 12, 8, 12); p.Line(16, 12, 22, 12); p.Dot(12, 12, 1.6f); },
            ["run"] = p => { Runner(p); p.Line(2, 9, 5, 9); p.Line(1, 13, 5, 13); },
            ["flee"] = p => { p.Line(4, 3, 4, 21, 13, 21); p.Line(4, 3, 13, 3); p.Line(9, 12, 21, 12); p.Line(17, 8, 21, 12, 17, 16); },
            ["back-away"] = p => { p.Dot(18, 8, 2.4f); p.Dot(20, 15, 1.4f); p.Line(13, 12, 3, 12); p.Line(7, 8, 3, 12, 7, 16); },
            ["search"] = p => { p.Circle(10, 10, 6.5f); p.Line(15, 15, 21, 21); },
            ["group"] = p => { Person(p, 7, 8); Person(p, 17, 8); Person(p, 12, 6); },
            ["shout"] = p => { p.Shape(3, 10, 8, 10, 15, 5, 15, 19, 8, 14, 3, 14); p.Line(18, 9, 21, 7); p.Line(18, 12, 22, 12); p.Line(18, 15, 21, 17); },
            ["body"] = p => { p.Circle(5, 14, 2.5f); p.Line(9, 14, 21, 14); p.Line(11, 14, 14, 18); p.Line(2, 20, 22, 20); p.Line(12, 4, 12, 8); p.Line(10, 6, 14, 6); },
            ["route"] = p => { p.Dot(5, 19, 2.2f); p.Dot(19, 5, 2.2f); p.Line(5, 16, 5, 11, 12, 11); p.Line(12, 13, 19, 13, 19, 8); },
            ["wander"] = p => { p.Arc(8, 8, 4, 180, 360); p.Arc(16, 8, 4, 180, 0, true); p.Line(20, 8, 20, 16); p.Line(16.5f, 13, 20, 17, 23.5f, 13); p.Line(4, 8, 4, 18); },
            ["wait"] = p => { p.Circle(12, 12, 8.5f); p.Line(12, 7, 12, 12, 16, 14); },
            ["help"] = p => { p.Circle(12, 12, 8.5f); p.Line(12, 7.5f, 12, 16.5f); p.Line(7.5f, 12, 16.5f, 12); },
            ["task"] = p => { p.Line(6, 5, 18, 5, 18, 21, 6, 21, 6, 5); p.Line(10, 3, 14, 3); p.Line(9, 13, 11, 15.5f, 15.5f, 10); },
            ["drop"] = p => { p.Shape(12, 3, 17, 11, 18, 15, 16, 19, 12, 21, 8, 19, 6, 15, 7, 11); },
            ["extinguish"] = p => { p.Line(8, 9, 15, 9, 15, 21, 8, 21, 8, 9); p.Line(11.5f, 9, 11.5f, 5); p.Line(8, 5, 16, 5); p.Line(8, 5, 5, 9); p.Dot(19, 5, 1); p.Dot(21, 8, 1); p.Dot(20, 2.5f, 1); },
            ["fetch"] = p => { p.Line(3, 8, 20, 8, 20, 12, 11, 12, 9, 18, 4, 18, 6, 12, 3, 12, 3, 8); },
            ["return"] = p => { p.Line(8, 4, 3, 9, 8, 14); p.Line(3, 9, 15, 9); p.Arc(15, 14, 5, -90, 90); p.Line(15, 19, 8, 19); },
            ["talk"] = p => { p.Line(3, 4, 21, 4, 21, 16, 12, 16, 7, 21, 7, 16, 3, 16, 3, 4); p.Dot(8, 10, 1.2f); p.Dot(12, 10, 1.2f); p.Dot(16, 10, 1.2f); },
            ["carry"] = p => { p.Line(5, 3, 19, 3, 19, 12, 5, 12, 5, 3); p.Line(5, 7, 19, 7); p.Line(2, 14, 7, 19, 17, 19, 22, 14); },
            ["clean"] = p => { p.Line(18, 2, 11, 12); p.Shape(8, 11, 14, 15, 11, 21, 3, 19); p.Dot(18, 16, 1.2f); p.Dot(20, 20, 1.2f); p.Dot(16, 20, 1); },
            ["eat"] = p => { p.Line(7, 3, 7, 21); p.Line(4, 3, 4, 8, 10, 8, 10, 3); p.Line(17, 21, 17, 3); p.Arc(17, 8, 5, 90, 270, true); },
            [Fallback] = p =>
            {
                p.Circle(12, 12, 3.2f);
                p.Circle(12, 12, 7);
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4f;
                    p.Line(12 + Mathf.Cos(a) * 7, 12 + Mathf.Sin(a) * 7, 12 + Mathf.Cos(a) * 10, 12 + Mathf.Sin(a) * 10);
                }
            }
        };

        public static void Register(string p_key, Action<Pen> p_draw) => s_icons[p_key] = p_draw;

        public static string KeyOf(AgentActionSO p_action) =>
            p_action.strategy != null ? GoapInfoAttribute.Of(p_action.strategy.GetType())?.Icon ?? Fallback : Fallback;

        internal static Action<Pen> Get(string p_key) => s_icons.TryGetValue(p_key ?? Fallback, out Action<Pen> draw) ? draw : s_icons[Fallback];

        private static void Runner(Pen p)
        {
            p.Dot(16, 4, 2.2f);
            p.Line(14, 8, 11, 14, 15, 17, 13, 22);
            p.Line(11, 14, 9, 18, 4, 18);
            p.Line(8, 11, 10, 8, 14, 8, 17, 12, 21, 11);
        }

        private static void Person(Pen p, float x, float y)
        {
            p.Dot(x, y, 2.2f);
            p.Arc(x, y + 9, 4, 180, 360);
        }

        /// <summary>Draws on the 24 x 24 grid.</summary>
        public sealed class Pen
        {
            private readonly Painter2D _painter;
            private readonly Vector2 _origin;
            private readonly float _scale;

            internal Pen(Painter2D p_painter, Rect p_rect, Color p_color)
            {
                _painter = p_painter;
                _scale = Mathf.Min(p_rect.width, p_rect.height) / 24f;
                _origin = p_rect.center - Vector2.one * (12f * _scale);
                _painter.strokeColor = _painter.fillColor = p_color;
                _painter.lineWidth = 1.8f * _scale;
                _painter.lineCap = LineCap.Round;
                _painter.lineJoin = LineJoin.Round;
            }

            private Vector2 At(float x, float y) => _origin + new Vector2(x, y) * _scale;

            private void Path(float[] p_xy)
            {
                _painter.BeginPath();
                _painter.MoveTo(At(p_xy[0], p_xy[1]));
                for (int i = 2; i < p_xy.Length; i += 2) _painter.LineTo(At(p_xy[i], p_xy[i + 1]));
            }

            public void Line(params float[] p_xy) { Path(p_xy); _painter.Stroke(); }
            public void Shape(params float[] p_xy) { Path(p_xy); _painter.ClosePath(); _painter.Fill(); }

            public void Arc(float x, float y, float r, float p_from, float p_to, bool p_counter = false)
            {
                _painter.BeginPath();
                _painter.Arc(At(x, y), r * _scale, p_from, p_to, p_counter ? ArcDirection.CounterClockwise : ArcDirection.Clockwise);
                _painter.Stroke();
            }

            public void Circle(float x, float y, float r) => Arc(x, y, r, 0f, 360f);

            public void Dot(float x, float y, float r)
            {
                _painter.BeginPath();
                _painter.Arc(At(x, y), r * _scale, 0f, 360f);
                _painter.Fill();
            }
        }
    }

    /// <summary>One pictogram, in the element's text colour.</summary>
    public sealed class MindIcon : VisualElement
    {
        private readonly string _key;

        public MindIcon(string p_key)
        {
            _key = p_key;
            pickingMode = PickingMode.Ignore;
            AddToClassList("md-icon");
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext p_context)
        {
            if (contentRect.width < 2f || float.IsNaN(contentRect.width)) return;
            MindIcons.Get(_key)(new MindIcons.Pen(p_context.painter2D, contentRect, resolvedStyle.color));
        }
    }
}
