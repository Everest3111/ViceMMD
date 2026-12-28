using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace MmdViewer
{
    // An emote wheel in the style of VRChat's action menu. The look (sizes, colours, cursor) follows Gesture Manager by BlackStartx
    // (MIT, github.com/BlackStartx/VRC-Gesture-Manager). Eight fixed places, the first at the top, as on the ViceMMD wheel.
    public class MmdWheel : VisualElement
    {
        public const int Slots = 8;
        public const float Size = 300f;
        const float InnerRadius = Size / 6f, IconRadius = Size / 3f, Outer = Size / 2f, CursorSize = 50f;

        static readonly Color Main = new Color(0.14f, 0.18f, 0.2f), Border = new Color(0.1f, 0.35f, 0.38f), Selected = new Color(0.07f, 0.55f, 0.58f);
        static readonly Color CentreIdle = new Color(0.06f, 0.27f, 0.29f), CentreSelected = new Color(0.06f, 0.2f, 0.22f), Inner = new Color(0.21f, 0.24f, 0.27f);

        public struct Item
        {
            public string label;
            public Texture2D icon;
            public bool playing;
        }

        class Slot
        {
            public VisualElement holder, icon;
            public Label label;
        }

        readonly Slot[] slots = new Slot[Slots];
        readonly Label page;
        readonly VisualElement cursor;
        IReadOnlyList<Item> items = Array.Empty<Item>();
        int pressed = -1;

        public int Hover { get; private set; } = -1;
        public event Action<int> Picked, PageTurned;

        public MmdWheel()
        {
            style.position = Position.Absolute;
            style.width = style.height = Size;
            generateVisualContent += Draw;
            for (int i = 0; i < Slots; i++)
            {
                var at = Direction(i * 360f / Slots) * IconRadius + Vector2.one * Outer;
                var s = slots[i] = new Slot { holder = Passive(at, 94f), icon = new VisualElement { pickingMode = PickingMode.Ignore }, label = new Label { pickingMode = PickingMode.Ignore } };
                s.holder.style.alignItems = Align.Center;
                s.holder.style.justifyContent = Justify.Center;
                s.holder.style.transitionProperty = new List<StylePropertyName> { "scale" };
                s.holder.style.transitionDuration = new List<TimeValue> { new TimeValue(100, TimeUnit.Millisecond) };
                s.icon.style.width = s.icon.style.height = 68f;
                s.label.style.color = Color.white;
                s.label.style.fontSize = 11f;
                s.label.style.maxWidth = 88f;
                s.label.style.maxHeight = 28f;
                s.label.style.overflow = Overflow.Hidden;
                s.label.style.whiteSpace = WhiteSpace.Normal;
                s.label.style.unityTextAlign = TextAnchor.UpperCenter;
                s.label.style.marginTop = -5f;
                s.holder.Add(s.icon);
                s.holder.Add(s.label);
                Add(s.holder);
            }
            page = new Label { pickingMode = PickingMode.Ignore };
            var middle = Passive(Vector2.one * Outer, InnerRadius * 2f);
            middle.style.alignItems = Align.Center;
            middle.style.justifyContent = Justify.Center;
            page.style.color = new Color(1f, 1f, 1f, 0.75f);
            page.style.unityTextAlign = TextAnchor.MiddleCenter;
            middle.Add(page);
            Add(middle);
            cursor = Passive(Vector2.one * Outer, CursorSize);
            cursor.generateVisualContent += DrawCursor;
            Add(cursor);

            RegisterCallback<PointerMoveEvent>(e => MoveTo(e.localPosition));
            RegisterCallback<PointerLeaveEvent>(e => { pressed = -1; Reset(); });
            RegisterCallback<PointerDownEvent>(e => { MoveTo(e.localPosition); pressed = e.button == 0 ? Hover : -1; e.StopPropagation(); });
            RegisterCallback<PointerUpEvent>(e =>
            {
                int was = pressed;
                pressed = -1;
                MoveTo(e.localPosition);
                if (e.button == 0 && was >= 0 && was == Hover) Picked?.Invoke(was);
                e.StopPropagation();
            });
            RegisterCallback<WheelEvent>(e => { PageTurned?.Invoke(e.delta.y > 0f ? 1 : -1); e.StopPropagation(); });
        }

        static VisualElement Passive(Vector2 centre, float size)
        {
            var v = new VisualElement { pickingMode = PickingMode.Ignore };
            v.style.position = Position.Absolute;
            v.style.width = v.style.height = size;
            v.style.left = centre.x - size / 2f;
            v.style.top = centre.y - size / 2f;
            return v;
        }

        // Clockwise from the top.
        static Vector2 Direction(float degrees) => new Vector2(Mathf.Sin(degrees * Mathf.Deg2Rad), -Mathf.Cos(degrees * Mathf.Deg2Rad));

        public override bool ContainsPoint(Vector2 p) => (p - Vector2.one * Outer).magnitude <= Outer;

        public void Show(IReadOnlyList<Item> shown, string pageText)
        {
            items = shown;
            page.text = pageText;
            for (int i = 0; i < Slots; i++)
            {
                bool used = i < items.Count;
                slots[i].holder.visible = used;
                if (!used) continue;
                slots[i].icon.style.backgroundImage = items[i].icon;
                slots[i].label.text = items[i].label;
            }
            if (Hover >= items.Count) Hover = -1;
            Highlight();
        }

        public static int SlotAt(Vector2 fromCentre, int count)
        {
            if (fromCentre.magnitude < InnerRadius || fromCentre.magnitude > Outer) return -1;
            float angle = Mathf.Repeat(Mathf.Atan2(fromCentre.x, -fromCentre.y) * Mathf.Rad2Deg + 180f / Slots, 360f);
            int slot = Mathf.Min((int)(angle / (360f / Slots)), Slots - 1);
            return slot < count ? slot : -1;
        }

        void MoveTo(Vector2 local)
        {
            var p = local - Vector2.one * Outer;
            var c = Vector2.ClampMagnitude(p, IconRadius);
            cursor.style.left = Outer + c.x - CursorSize / 2f;
            cursor.style.top = Outer + c.y - CursorSize / 2f;
            int slot = SlotAt(p, items.Count);
            if (slot == Hover) return;
            Hover = slot;
            Highlight();
        }

        void Reset()
        {
            cursor.style.left = cursor.style.top = Outer - CursorSize / 2f;
            Hover = -1;
            Highlight();
        }

        void Highlight()
        {
            for (int i = 0; i < Slots; i++) slots[i].holder.style.scale = new Scale(Vector3.one * (i == Hover ? 1.1f : 1f));
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext mgc)
        {
            const int steps = 12;
            var vertices = new Vertex[Slots * (steps + 1) * 2];
            var indices = new ushort[Slots * steps * 6];
            int v = 0, n = 0;
            for (int s = 0; s < Slots; s++)
            {
                Color centre = s == Hover ? CentreSelected : CentreIdle, edge = s == Hover ? Selected : Main;
                Color near = Color.Lerp(centre, edge, InnerRadius / Outer);
                for (int k = 0; k <= steps; k++)
                {
                    var d = Direction((s - 0.5f + (float)k / steps) * 360f / Slots);
                    if (k < steps)
                        foreach (int o in new[] { 0, 1, 3, 0, 3, 2 }) indices[n++] = (ushort)(v + o);
                    vertices[v++] = At(d * InnerRadius, near);
                    vertices[v++] = At(d * Outer, edge);
                }
            }
            var mesh = mgc.Allocate(vertices.Length, indices.Length);
            mesh.SetAllVertices(vertices);
            mesh.SetAllIndices(indices);

            var p = mgc.painter2D;
            var c = Vector2.one * Outer;
            p.lineWidth = 2f;
            p.strokeColor = Border;
            for (int s = 0; s < Slots; s++)
            {
                var d = Direction((s + 0.5f) * 360f / Slots);
                p.BeginPath(); p.MoveTo(c + d * InnerRadius); p.LineTo(c + d * Outer); p.Stroke();
            }
            p.BeginPath(); p.Arc(c, Outer - 1f, 0f, 360f); p.Stroke();
            p.fillColor = Inner;
            p.BeginPath(); p.Arc(c, InnerRadius, 0f, 360f); p.Fill(); p.Stroke();
            p.lineWidth = 4f;
            p.strokeColor = Selected * 1.5f;
            for (int s = 0; s < items.Count && s < Slots; s++)
            {
                if (!items[s].playing) continue;
                p.BeginPath(); p.Arc(c, Outer - 2f, (s - 0.5f) * 360f / Slots - 90f, (s + 0.5f) * 360f / Slots - 90f); p.Stroke();
            }
        }

        static Vertex At(Vector2 fromCentre, Color color) => new Vertex { position = new Vector3(Outer + fromCentre.x, Outer + fromCentre.y, Vertex.nearZ), tint = color };

        static void DrawCursor(MeshGenerationContext mgc)
        {
            var p = mgc.painter2D;
            var c = Vector2.one * (CursorSize / 2f);
            p.lineWidth = 2f;
            p.strokeColor = new Color(Border.r, Border.g, Border.b, 0.5f);
            p.fillColor = new Color(Main.r, Main.g, Main.b, 0.7f);
            p.BeginPath(); p.Arc(c, CursorSize / 2f - 1f, 0f, 360f); p.Fill(); p.Stroke();
            foreach (float size in new[] { CursorSize / 1.5f, CursorSize / 4f }) { p.BeginPath(); p.Arc(c, size / 2f - 1f, 0f, 360f); p.Stroke(); }
        }
    }
}
