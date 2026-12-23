using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// След клинка на ударах: лента от кончика к гарде, к хвосту сходит на нет. Форма и цвет как в демо анимаций.
    /// Взмах длится 2–3 кадра, поэтому между кадрами клинок доворачиваем по дуге, иначе след выйдет гранёным.
    /// </summary>
    [DefaultExecutionOrder(50)] // после PlayerWeapons: катана уже стоит на своём месте
    [RequireComponent(typeof(PlayerWeapons), typeof(PlayerCombat))]
    public sealed class SwordTrail : MonoBehaviour
    {
        [SerializeField] private Material material;
        [SerializeField, Tooltip("Сколько секунд живёт след")] private float life = 0.11f;
        [SerializeField, Range(0f, 1f), Tooltip("Какую часть клинка закрывает: 1 — до самой гарды")] private float width = 0.72f;
        [SerializeField, Tooltip("Скорость кончика, м/с: с какой след появляется и на какой он во всю ширину")] private Vector2 speeds = new Vector2(9f, 22f);
        [SerializeField, Tooltip("Где на катане гарда и кончик, м от середины рукояти")] private Vector2 blade = new Vector2(0.16f, 0.98f);
        [SerializeField, Tooltip("«Размах»: след длиннее катаны и показывает, докуда она теперь достаёт. На столько метров, если размах вырос вдвое")] private float grow = 2.6f;

        private const float DegreesPerStep = 5f;

        private struct Sample
        {
            public Vector3 position;
            public Quaternion rotation;
            public float time, strength;
            public bool drawn; // рисовать ли отрезок от предыдущего кадра до этого
        }

        private readonly List<Sample> samples = new List<Sample>();
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<int> triangles = new List<int>();
        private Transform sword;
        private PlayerCombat combat;
        private PlayerUpgrades upgrades;
        private Animator animator;
        private Mesh mesh;
        private MeshRenderer view;
        private Vector3 lastTip, lastRoot;
        private float clock;
        private bool wasCutting;

        private void Awake()
        {
            combat = GetComponent<PlayerCombat>();
            upgrades = GetComponent<PlayerUpgrades>();
            animator = GetComponentInChildren<Animator>();
            mesh = new Mesh { name = "SwordTrail" };
            mesh.MarkDynamic();
            var ribbon = new GameObject("SwordTrail");
            ribbon.AddComponent<MeshFilter>().sharedMesh = mesh;
            view = ribbon.AddComponent<MeshRenderer>();
            view.sharedMaterial = material;
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            view.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            view.enabled = false;
        }

        private void Start() => sword = GetComponent<PlayerWeapons>().Sword;

        private void OnDisable()
        {
            samples.Clear();
            if (view != null) view.enabled = false;
        }

        private void OnDestroy()
        {
            if (view != null) Destroy(view.gameObject);
            Destroy(mesh);
        }

        private void LateUpdate()
        {
            // В хитстопе время следа тоже стоит, поэтому он застывает вместе с клинком.
            float dt = Time.deltaTime * animator.speed;
            if (dt <= 0f) return;
            clock += dt;

            // Скорость считаем относительно героини, иначе след тянулся бы и от бега. На «Сквозняке» режет как раз бег.
            Vector3 tip = Point(sword.position, sword.rotation, blade.y), root = transform.position;
            Vector3 moved = combat.RidesBlade ? tip - lastTip : tip - lastTip - (root - lastRoot);
            float speed = moved.magnitude / dt;
            lastTip = tip;
            lastRoot = root;
            samples.Add(new Sample
            {
                position = sword.position,
                rotation = sword.rotation,
                time = clock,
                strength = Mathf.InverseLerp(speeds.x, speeds.y, speed),
                drawn = combat.IsCutting && wasCutting,
            });
            wasCutting = combat.IsCutting;
            while (samples.Count > 2 && clock - samples[1].time > life) samples.RemoveAt(0);
            Draw();
        }

        private static Vector3 Point(Vector3 position, Quaternion rotation, float along) => position + rotation * Vector3.forward * along;

        private void Draw()
        {
            vertices.Clear();
            triangles.Clear();
            // Длиннее становится взмах, а не сама лента: во всю новую длину она закрывала бы толпу сплошной плитой.
            float extra = upgrades != null ? upgrades.Reach - 1f : 0f, end = blade.y + grow * extra, full = (blade.y - blade.x) * (1f + 0.5f * extra);
            for (int i = samples.Count - 1; i > 0; i--)
            {
                Sample near = samples[i], far = samples[i - 1];
                if (!near.drawn || near.strength + far.strength <= 0f) continue;
                int steps = Mathf.Clamp(Mathf.CeilToInt(Quaternion.Angle(near.rotation, far.rotation) / DegreesPerStep), 1, 36);
                for (int k = 0; k <= steps; k++)
                {
                    float t = (float)k / steps;
                    Vector3 position = Vector3.Lerp(near.position, far.position, t);
                    Quaternion rotation = Quaternion.Slerp(near.rotation, far.rotation, t);
                    float age = Mathf.Clamp01((clock - Mathf.Lerp(near.time, far.time, t)) / life);
                    float share = Mathf.Lerp(near.strength, far.strength, t) * width * Mathf.Pow(1f - age, 0.8f);
                    vertices.Add(Point(position, rotation, end));
                    vertices.Add(Point(position, rotation, end - full * share));
                    if (k == 0) continue;
                    int a = vertices.Count - 4;
                    Face(a, a + 1, a + 2);
                    Face(a + 2, a + 1, a + 3);
                }
            }
            mesh.Clear();
            view.enabled = vertices.Count > 0;
            if (!view.enabled) return;
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
        }

        /// <summary>Лента видна с обеих сторон.</summary>
        private void Face(int a, int b, int c)
        {
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
            triangles.Add(c); triangles.Add(b); triangles.Add(a);
        }
    }
}
