using UnityEngine;
using UnityEngine.UIElements;

namespace Clonos.UI
{
    /// <summary>Line icon drawn on a 24 x 24 grid in the element's USS colour, so no textures are needed.</summary>
    [UxmlElement]
    public partial class ClonosIcon : VisualElement
    {
        string icon = "";

        [UxmlAttribute("icon")]
        public string Icon
        {
            get => icon;
            set { icon = value; MarkDirtyRepaint(); }
        }

        public ClonosIcon()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("icon");
            generateVisualContent += Draw;
            RegisterCallback<CustomStyleResolvedEvent>(_ => MarkDirtyRepaint());
        }

        void Draw(MeshGenerationContext context)
        {
            var size = Mathf.Min(contentRect.width, contentRect.height);
            if (size <= 0f) return;
            var p = context.painter2D;
            var k = size / 24f;
            var origin = contentRect.center - new Vector2(size, size) / 2f;
            Vector2 V(float x, float y) => origin + new Vector2(x, y) * k;
            p.strokeColor = resolvedStyle.color;
            p.fillColor = resolvedStyle.color;
            p.lineWidth = 1.8f * k;
            p.lineJoin = LineJoin.Round;
            p.lineCap = LineCap.Round;

            void Line(params float[] xy)
            {
                p.BeginPath();
                p.MoveTo(V(xy[0], xy[1]));
                for (var i = 2; i < xy.Length; i += 2) p.LineTo(V(xy[i], xy[i + 1]));
                p.Stroke();
            }
            void Circle(float x, float y, float r, float from = 0f, float to = 360f)
            {
                p.BeginPath();
                p.Arc(V(x, y), r * k, from, to);
                p.Stroke();
            }
            void Cube() { Line(12, 3, 20, 7.5f, 20, 16.5f, 12, 21, 4, 16.5f, 4, 7.5f, 12, 3); Line(4, 7.5f, 12, 12, 20, 7.5f); Line(12, 12, 12, 21); }

            switch (icon)
            {
                case "back": Line(20, 12, 4, 12); Line(10, 6, 4, 12, 10, 18); break;
                case "tank":
                    Line(5, 6, 5, 19); Line(19, 6, 19, 19);
                    Line(5, 6, 8, 3.5f, 16, 3.5f, 19, 6, 16, 8.5f, 8, 8.5f, 5, 6);
                    Line(5, 19, 8, 21, 16, 21, 19, 19); Line(5, 12.5f, 8, 14.5f, 16, 14.5f, 19, 12.5f); break;
                case "gear":
                    Circle(12, 12, 6); Circle(12, 12, 2.4f);
                    for (var a = 0; a < 8; a++)
                    {
                        var d = new Vector2(Mathf.Cos(a * Mathf.PI / 4f), Mathf.Sin(a * Mathf.PI / 4f));
                        Line(12 + d.x * 6.5f, 12 + d.y * 6.5f, 12 + d.x * 9.5f, 12 + d.y * 9.5f);
                    }
                    break;
                case "layers":
                    Line(12, 3, 21, 8, 12, 13, 3, 8, 12, 3); Line(3, 12.5f, 12, 17.5f, 21, 12.5f); Line(3, 16.5f, 12, 21.5f, 21, 16.5f); break;
                case "rotate":
                    Circle(12, 12, 8, 200, 340); Circle(12, 12, 8, 20, 160);
                    Line(19.5f, 4.5f, 19.5f, 9.3f, 14.8f, 9.3f); Line(4.5f, 19.5f, 4.5f, 14.7f, 9.2f, 14.7f); break;
                case "zoom": Circle(10, 10, 6.5f); Line(15, 15, 21, 21); Line(10, 7, 10, 13); Line(7, 10, 13, 10); break;
                case "target": Circle(12, 12, 7); Circle(12, 12, 1.5f); Line(12, 2, 12, 6); Line(12, 18, 12, 22); Line(2, 12, 6, 12); Line(18, 12, 22, 12); break;
                case "reset":
                case "ccw": Circle(12, 13, 7.5f, 230, 140); Line(4, 4.5f, 5.3f, 10, 10.8f, 8.7f); break;
                case "cw": Circle(12, 13, 7.5f, 40, 310); Line(20, 4.5f, 18.7f, 10, 13.2f, 8.7f); break;
                case "lock": Line(5, 11, 19, 11, 19, 21, 5, 21, 5, 11); Line(8, 11, 8, 7.5f); Circle(12, 7.5f, 4, 180, 360); Line(16, 7.5f, 16, 11); Circle(12, 16, 1); break;
                case "unlock": Line(5, 11, 19, 11, 19, 21, 5, 21, 5, 11); Line(8, 11, 8, 7.5f); Circle(12, 7.5f, 4, 180, 350); Circle(12, 16, 1); break;
                case "cube": Cube(); break;
                case "blueprint": Cube(); Line(8, 9.75f, 8, 18.75f); Line(16, 9.75f, 16, 18.75f); break;
                case "xray":
                    float[] c = { 12, 3, 20, 7.5f, 20, 16.5f, 12, 21, 4, 16.5f, 4, 7.5f, 12, 3 };
                    for (var i = 0; i + 3 < c.Length; i += 2)
                    {
                        var a = new Vector2(c[i], c[i + 1]);
                        var b = new Vector2(c[i + 2], c[i + 3]);
                        for (var s = 0; s < 3; s++)
                        {
                            var u = Vector2.Lerp(a, b, s / 3f);
                            var w = Vector2.Lerp(a, b, s / 3f + 0.17f);
                            Line(u.x, u.y, w.x, w.y);
                        }
                    }
                    Circle(12, 12, 1.5f); break;
                case "flow": Line(5, 3, 5, 21, 19, 21, 19, 3); Line(5, 13, 8.5f, 11.5f, 12, 13, 15.5f, 14.5f, 19, 13); Line(9, 17, 15, 17); break;
                case "tag": Line(3, 3, 12, 3, 21, 12, 12, 21, 3, 12, 3, 3); Circle(8, 8, 1.5f); break;
                case "drop": Line(12, 3, 17.5f, 11); Line(12, 3, 6.5f, 11); Circle(12, 14.5f, 6.5f, 327, 213); break;
                case "thermometer": Line(10, 14.5f, 10, 4.5f, 14, 4.5f, 14, 14.5f); Circle(12, 17.5f, 3.6f); Line(12, 9, 12, 17); break;
                case "gauge": Circle(12, 12, 9); Line(12, 12, 16, 8); Circle(12, 12, 1); break;
                case "up": Line(6, 15, 12, 9, 18, 15); break;
                case "down": Line(6, 9, 12, 15, 18, 9); break;
                case "right": Line(9, 6, 15, 12, 9, 18); break;
                case "close": Line(6, 6, 18, 18); Line(18, 6, 6, 18); break;
                case "plus": Line(12, 5, 12, 19); Line(5, 12, 19, 12); break;
                case "minus": Line(5, 12, 19, 12); break;
            }
        }
    }
}
