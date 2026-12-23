using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Плоская фигура интерфейса с гладким краем. Обычный Image на наклоне идёт лесенкой, а здесь по краю лежит кромка в один пиксель.
    /// Без контура это прямоугольник, у которого можно срезать правый нижний угол: общий почерк всех плашек и шкал.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class UiShape : MaskableGraphic
    {
        private static readonly Vector2[] corners = new Vector2[4];

        private Vector2[] outline;
        private float slant;
        private Texture picture;
        private Rect window;

        public override Texture mainTexture => picture != null ? picture : s_WhiteTexture;

        /// <summary>На сколько срез уводит нижний правый угол влево.</summary>
        public float Slant
        {
            get => slant;
            set
            {
                if (Mathf.Approximately(slant, value)) return;
                slant = value;
                SetVerticesDirty();
            }
        }

        /// <summary>Свой контур: точки по кругу, считая от опорной точки. Из середины контура должны быть видны все его точки.</summary>
        public void Outline(params Vector2[] points)
        {
            outline = points;
            SetVerticesDirty();
        }

        /// <summary>Картинка вместо заливки. place — где она лежала бы целиком, в тех же единицах, что контур.</summary>
        public void Show(Texture image, Rect place)
        {
            picture = image;
            window = place;
            SetAllDirty();
        }

        public static UiShape Make(string title, Transform parent, Color color, float slant = 0f)
        {
            var shape = new GameObject(title, typeof(RectTransform)).AddComponent<UiShape>();
            shape.rectTransform.SetParent(parent, false);
            shape.color = color;
            shape.raycastTarget = false;
            shape.slant = slant;
            return shape;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Vector2[] around = outline;
            if (around == null)
            {
                Rect box = rectTransform.rect;
                corners[0] = new Vector2(box.xMin, box.yMax);
                corners[1] = new Vector2(box.xMax, box.yMax);
                corners[2] = new Vector2(box.xMax - slant, box.yMin);
                corners[3] = new Vector2(box.xMin, box.yMin);
                around = corners;
            }

            int count = around.Length;
            float turn = 0f;
            Vector2 middle = Vector2.zero;
            for (int i = 0; i < count; i++)
            {
                Vector2 a = around[i], b = around[(i + 1) % count];
                turn += a.x * b.y - b.x * a.y;
                middle += a;
            }
            middle /= count;
            float side = turn > 0f ? 1f : -1f;
            float half = 0.5f / Mathf.Max(Mathf.Abs(transform.lossyScale.x), 0.01f); // полпикселя внутрь и полпикселя наружу

            Add(mesh, middle, 1f);
            for (int i = 0; i < count; i++)
            {
                Vector2 at = around[i];
                Vector2 before = (at - around[(i + count - 1) % count]).normalized, after = (around[(i + 1) % count] - at).normalized;
                Vector2 one = new Vector2(before.y, -before.x) * side, two = new Vector2(after.y, -after.x) * side;
                Vector2 push = (one + two) / Mathf.Max(1f + Vector2.Dot(one, two), 0.3f) * half;
                Add(mesh, at - push, 1f);
                Add(mesh, at + push, 0f);
            }
            for (int i = 0; i < count; i++)
            {
                int inner = 1 + i * 2, next = 1 + (i + 1) % count * 2;
                mesh.AddTriangle(0, inner, next);
                mesh.AddTriangle(inner, inner + 1, next + 1);
                mesh.AddTriangle(inner, next + 1, next);
            }
        }

        private void Add(VertexHelper mesh, Vector2 at, float alpha)
        {
            Color ink = color;
            ink.a *= alpha;
            Vector2 uv = window.width > 0f ? new Vector2((at.x - window.x) / window.width, (at.y - window.y) / window.height) : Vector2.zero;
            mesh.AddVert(at, ink, uv);
        }
    }
}
