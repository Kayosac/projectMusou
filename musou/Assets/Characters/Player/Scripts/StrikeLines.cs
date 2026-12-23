using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Тонкие линии в воздухе. Порезы «Сто порезов» висят до последнего удара и раскрываются все разом,
    /// блик над врагом, который сейчас ударит, гаснет сам. Всё одной сеткой, повёрнутой к камере.
    /// Огонь пистолета (Shot, Burn, Blast) рисует GunFx, отсюда вызовы только передаются.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class StrikeLines : MonoBehaviour
    {
        [SerializeField] private Material material;

        [Header("Порезы")]
        [SerializeField, Tooltip("Толщина, пока висит, м")] private float cutWidth = 0.011f;
        [SerializeField, Tooltip("Толщина в момент, когда раскрылся, м")] private float openWidth = 0.055f;
        [SerializeField, Tooltip("За сколько секунд прочерчивается")] private float drawTime = 0.05f;
        [SerializeField, Tooltip("За сколько секунд гаснет раскрытый")] private float openTime = 0.2f;

        [Header("Блик перед ударом врага")]
        [SerializeField, Tooltip("Размах лучей, м")] private float glint = 1f;
        [SerializeField, Tooltip("Сколько секунд горит")] private float glintTime = 0.24f;

        private const int Most = 400;
        private const float Widest = 0.012f; // толщина на метр расстояния до камеры

        private struct Line
        {
            public Vector3 from, to;
            public float width, age, life;
            public bool hangs; // порез, который ещё ждёт последнего удара
        }

        private readonly List<Line> lines = new List<Line>();
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<int> triangles = new List<int>();
        private Animator animator;
        private Mesh mesh;
        private MeshRenderer view;

        private void Awake()
        {
            animator = GetComponentInChildren<Animator>();
            mesh = new Mesh { name = "StrikeLines" };
            mesh.MarkDynamic();
            var holder = new GameObject("StrikeLines");
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            view = holder.AddComponent<MeshRenderer>();
            view.sharedMaterial = material;
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            view.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            view.enabled = false;
        }

        private void OnDisable()
        {
            lines.Clear();
            if (view != null) view.enabled = false;
        }

        private void OnDestroy()
        {
            if (view != null) Destroy(view.gameObject);
            Destroy(mesh);
        }

        /// <summary>Порез: прочерчивается и висит, пока не позовут Open или Drop.</summary>
        public void Cut(Vector3 from, Vector3 to, float thick = 1f) => Add(new Line { from = from, to = to, width = cutWidth * thick, hangs = true });

        /// <summary>Все висящие порезы раскрываются разом.</summary>
        public void Open() => Release(openWidth, openTime);

        /// <summary>Удар прервали: порезы просто гаснут.</summary>
        public void Drop() => Release(cutWidth, 0.1f);

        /// <summary>Выстрел из точки в точку: вспышка, след пули и попадание.</summary>
        public void Shot(Vector3 muzzle, Vector3 end) => GunFx.Fire(muzzle, end);

        /// <summary>Выстрел из руки в точку. tip — срез ствола в осях пистолета.</summary>
        public void Shot(Transform gun, Vector3 tip, Vector3 end) => GunFx.Fire(gun, tip, end);

        /// <summary>Выстрел туда, куда смотрит ствол, на reach метров.</summary>
        public void Shot(Transform gun, Vector3 tip, float reach) => GunFx.Fire(gun, tip, reach);

        /// <summary>«Занавес»: ствол чиркает по клинку. Звать каждый кадр.</summary>
        public void Scrape() => GunFx.Scrape();

        /// <summary>«Занавес»: на стволе горит огонь. Звать каждый кадр.</summary>
        public void Flame() => GunFx.Flame();

        /// <summary>Взрыв.</summary>
        public void Blast(Vector3 at, float radius) => GunFx.Blast(at, radius);

        /// <summary>Четырёхлучевой блик, развёрнутый к камере: враг сейчас ударит, пора уклоняться.</summary>
        public void Glint(Vector3 at, float size)
        {
            Camera eye = Camera.main;
            Vector3 right = transform.right, up = Vector3.up;
            if (eye != null)
            {
                right = eye.transform.right;
                up = eye.transform.up;
                at -= eye.transform.forward * 0.35f; // чтобы не утонул в кулаке
            }
            float ray = glint * size * 0.5f;
            Ray4(at, right * ray, up * (ray * 0.7f), 0.075f * size);
            Ray4(at, (right + up) * (ray * 0.22f), (right - up) * (ray * 0.22f), 0.05f * size);
        }

        private void Ray4(Vector3 at, Vector3 a, Vector3 b, float width)
        {
            Add(new Line { from = at - a, to = at + a, width = width, life = glintTime });
            Add(new Line { from = at - b, to = at + b, width = width, life = glintTime });
        }

        private void Add(Line line)
        {
            if (lines.Count >= Most) lines.RemoveAt(0);
            lines.Add(line);
        }

        private void Release(float width, float life)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                if (!lines[i].hangs) continue;
                Line line = lines[i];
                line.hangs = false;
                line.width = width;
                line.life = life;
                line.age = 0f;
                lines[i] = line;
            }
        }

        private void LateUpdate()
        {
            if (lines.Count == 0)
            {
                if (view.enabled) view.enabled = false;
                return;
            }
            // В хитстопе линии тоже стоят: последний удар держит их раскрытыми.
            float dt = Time.deltaTime * animator.speed;
            Camera eye = Camera.main;
            Vector3 look = eye != null ? eye.transform.position : transform.position + Vector3.up * 3f;
            vertices.Clear();
            triangles.Clear();
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                Line line = lines[i];
                line.age += dt;
                if (!line.hangs && line.age > line.life)
                {
                    lines.RemoveAt(i);
                    continue;
                }
                lines[i] = line;
                float left = line.hangs ? 1f : 1f - line.age / line.life;
                Vector3 to = line.hangs ? Vector3.Lerp(line.from, line.to, line.age / drawTime) : line.to;
                Draw(line.from, to, line.width * left, look);
            }
            mesh.Clear();
            view.enabled = vertices.Count > 0;
            if (!view.enabled) return;
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
        }

        /// <summary>Длинный ромб, повёрнутый к камере: острый с обоих концов.</summary>
        private void Draw(Vector3 from, Vector3 to, float width, Vector3 look)
        {
            Vector3 middle = (from + to) * 0.5f, side = Vector3.Cross(to - from, look - middle);
            float length = side.magnitude;
            if (length < 0.00001f || width <= 0f) return;
            width = Mathf.Min(width, (look - middle).magnitude * Widest); // у самой камеры линия не должна превращаться в доску
            side *= width * 0.5f / length;
            int a = vertices.Count;
            vertices.Add(from);
            vertices.Add(middle + side);
            vertices.Add(to);
            vertices.Add(middle - side);
            Face(a, a + 1, a + 2);
            Face(a, a + 2, a + 3);
        }

        /// <summary>Линия видна с обеих сторон.</summary>
        private void Face(int a, int b, int c)
        {
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
            triangles.Add(c); triangles.Add(b); triangles.Add(a);
        }
    }
}
