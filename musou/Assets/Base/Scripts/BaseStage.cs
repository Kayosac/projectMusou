using System.Collections.Generic;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Сцена базы: нутро сервера, свет, картинка и камера сверху. Стоит далеко в стороне от мира, метры настоящие, верх плат на нулевой высоте.
    /// Корпус, свет и Volume лежат в префабе BaseBook.scene, правятся там. Платы, модули и жителей ставит BaseScreen.
    /// Своей камеры нет: пока база открыта, сюда переезжает игровая и видит только слой базы. Потом возвращается к Cinemachine.
    /// </summary>
    public sealed class BaseStage
    {
        /// <summary>Коробка со своим материалом: для плат и модулей без модели и для огоньков.</summary>
        public sealed class Block
        {
            public Transform Box;
            public Material Paint;

            /// <param name="nits">Свечение тем же цветом.</param>
            public void Set(Color color, float nits = 0f)
            {
                Paint.SetColor(BaseId, color);
                Paint.SetColor(GlowId, color.linear * nits);
            }
        }

        /// <summary>То, что на модели умеет светиться: цвет самого материала не трогаем.</summary>
        public sealed class Shine
        {
            private readonly List<Material> paints = new List<Material>();
            public Shine(IEnumerable<Material> own) => paints.AddRange(own);
            public void Set(Color color, float nits)
            {
                foreach (Material paint in paints) paint.SetColor(GlowId, color.linear * nits);
            }
        }

        public const float Floor = -0.43f;   // дно корпуса, на нём лежат вынутые модули
        public const float Thick = 0.3f;     // толщина платы, у которой нет модели
        private const int Layer = 5;         // UI: игровых вещей на нём нет, поэтому камера базы видит только базу
        private const float Near = 1f, Far = 90f;
        private const float Room = 4.65f;    // докуда платы помещаются, пока корпус не раздвинут, м
        private const float Sway = 0.16f;    // камера чуть едет за мышью: видно, что всё объёмное, м
        private static readonly Vector3 Away = new Vector3(0f, -2000f, 0f);
        private static readonly int BaseId = Shader.PropertyToID("_BaseColor"), GlowId = Shader.PropertyToID("_EmissiveColor");

        private readonly BaseBook book;
        private readonly Transform root;
        private readonly Material source;
        private Camera eye;
        private CinemachineBrain brain;
        private readonly List<Light> days = new List<Light>();
        private float near, far, lens;
        private int mask;
        private Vector3 at;
        private Vector2 sway;
        private float distance;
        private readonly List<(Transform thing, Vector3 rest, float share)> edge = new List<(Transform, Vector3, float)>(); // правый край корпуса и свет: отъезжают, когда плат больше
        private float wide;

        public BaseStage(BaseBook book)
        {
            this.book = book;
            root = new GameObject("База, сцена").transform;
            root.position = Away;
            source = new Material(Shader.Find("Musou/HD Lit")) { name = "База", hideFlags = HideFlags.HideAndDontSave };
            if (book.scene != null) Put(book.scene, root, Vector3.zero);
            else Debug.LogWarning("[Base] В BaseBook не задана сцена: Musou → База → Собрать железо");
            foreach (Transform thing in root.GetComponentsInChildren<Transform>(true))
            {
                float share = thing.name.StartsWith("Right") || thing.name == "Бирюзовый справа" ? 1f : thing.name == "Холодный сзади" ? 0.5f : 0f;
                if (share > 0f) edge.Add((thing, thing.position, share));
            }
            root.gameObject.SetActive(false);
        }

        /// <summary>Раздвигает корпус так, чтобы платы до этого края в нём помещались, м.</summary>
        public void Widen(float right, float soft)
        {
            wide = Mathf.Lerp(wide, Mathf.Max(right - Room, 0f), soft);
            foreach ((Transform thing, Vector3 rest, float share) in edge) if (thing != null) thing.position = rest + Vector3.right * (wide * share);
        }

        public Transform Root => root;

        public void Dispose()
        {
            Leave();
            if (root != null) Object.Destroy(root.gameObject);
            Object.Destroy(source);
        }

        // ───────── Вещи ─────────

        public Transform Put(GameObject model, Transform parent, Vector3 place)
        {
            Transform made = Object.Instantiate(model, parent, false).transform;
            made.name = model.name;
            made.localPosition = place;
            foreach (Transform part in made.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = Layer;
            return made;
        }

        /// <summary>Свечение части модели по её имени. Нет такой — ничего и не засветится.</summary>
        public Shine Glow(Transform model, string part)
        {
            var own = new List<Material>();
            foreach (Renderer look in model.GetComponentsInChildren<Renderer>(true))
            {
                if (look.name != part) continue;
                foreach (Material paint in look.materials)
                {
                    own.Add(paint);
                    look.gameObject.AddComponent<Owned>().Paint = paint;
                }
            }
            return new Shine(own);
        }

        /// <param name="middle">Середина коробки.</param>
        public Block Box(string name, Transform parent, Vector3 middle, Vector3 size, Color color, float gloss = 0.3f)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(box.GetComponent<Collider>()); // мышь считаем сами: физике на базе делать нечего
            box.name = name;
            box.layer = Layer;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = middle;
            box.transform.localScale = size;
            var made = new Block { Box = box.transform, Paint = new Material(source) { hideFlags = HideFlags.HideAndDontSave } };
            made.Paint.SetFloat("_Smoothness", gloss);
            made.Set(color);
            box.GetComponent<MeshRenderer>().sharedMaterial = made.Paint;
            box.AddComponent<Owned>().Paint = made.Paint;
            return made;
        }

        /// <summary>Надпись, которая лежит на плоскости лицом вверх. size — высота строки, м.</summary>
        public TextMeshPro Words(string text, Transform parent, Vector3 place, Vector2 area, float size, Color color, TextAlignmentOptions align, bool bold)
        {
            var made = new GameObject("Надпись").AddComponent<TextMeshPro>();
            made.gameObject.layer = Layer;
            made.transform.SetParent(parent, false);
            made.rectTransform.sizeDelta = area;
            made.transform.localPosition = place;
            made.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            made.fontSize = size * 10f;
            made.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            made.color = color;
            made.alignment = align;
            made.textWrappingMode = TextWrappingModes.NoWrap;
            made.text = text;
            return made;
        }

        /// <summary>Лампа без тени: подсвечивает плату вокруг того, что светится.</summary>
        public Light Lamp(Transform parent, Vector3 place, Color color, float reach)
        {
            var lamp = new GameObject("Лампа").AddComponent<Light>();
            lamp.gameObject.layer = Layer;
            lamp.transform.SetParent(parent, false);
            lamp.transform.localPosition = place;
            lamp.type = LightType.Point;
            lamp.color = color;
            lamp.range = reach;
            lamp.shadows = LightShadows.None;
            return lamp;
        }

        /// <summary>Сноп искр. Живёт по настоящему времени.</summary>
        /// <param name="many">Сколько их: вырубленный модуль 70 или 45, удар ключа 7.</param>
        public void Sparks(Vector3 place, int many)
        {
            var thing = new GameObject("Искры") { layer = Layer };
            thing.SetActive(false);
            thing.transform.SetParent(root, false);
            thing.transform.localPosition = place;
            var fx = thing.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = fx.main;
            main.useUnscaledTime = true;
            main.loop = false;
            main.duration = 0.3f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
            main.gravityModifier = 0.7f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            ParticleSystem.EmissionModule flow = fx.emission;
            flow.rateOverTime = 0f;
            flow.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)many), new ParticleSystem.Burst(0.12f, (short)(many / 3)) });
            ParticleSystem.ShapeModule shape = fx.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = many > 60 ? 0.4f : many > 20 ? 0.2f : 0.04f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            ParticleSystem.SizeOverLifetimeModule wane = fx.sizeOverLifetime;
            wane.enabled = true;
            wane.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            ParticleSystem.CollisionModule floor = fx.collision;
            floor.enabled = false;
            var look = thing.GetComponent<ParticleSystemRenderer>();
            look.renderMode = ParticleSystemRenderMode.Stretch;
            look.velocityScale = 0.045f;
            look.lengthScale = 1.5f;
            var paint = new Material(source) { hideFlags = HideFlags.HideAndDontSave };
            paint.SetColor(BaseId, Color.black);
            paint.SetColor(GlowId, new Color(1f, 0.42f, 0.1f) * 60000f);
            look.sharedMaterial = paint;
            thing.AddComponent<Owned>().Paint = paint;
            thing.SetActive(true);
            fx.Play();
        }

        /// <summary>Убирает материал вместе с вещью.</summary>
        private sealed class Owned : MonoBehaviour
        {
            public Material Paint;
            private void OnDestroy() => Destroy(Paint);
        }

        // ───────── Камера ─────────

        public void Enter()
        {
            if (eye != null) return;
            root.gameObject.SetActive(true);
            eye = Camera.main;
            if (eye == null) return;
            if (eye.TryGetComponent(out brain)) brain.enabled = false;
            (near, far, lens, mask) = (eye.nearClipPlane, eye.farClipPlane, eye.fieldOfView, eye.cullingMask);
            (eye.nearClipPlane, eye.farClipPlane, eye.fieldOfView, eye.cullingMask) = (Near, Far, book.lens, 1 << Layer);
            // Солнце уровня светит на всё вокруг, и на базу тоже.
            days.Clear();
            foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional && light.enabled && !light.transform.IsChildOf(root))
                {
                    light.enabled = false;
                    days.Add(light);
                }
        }

        public void Leave()
        {
            if (root != null) root.gameObject.SetActive(false);
            foreach (Light light in days) if (light != null) light.enabled = true;
            days.Clear();
            if (eye != null) (eye.nearClipPlane, eye.farClipPlane, eye.fieldOfView, eye.cullingMask) = (near, far, lens, mask);
            if (brain != null) brain.enabled = true;
            eye = null;
            brain = null;
        }

        /// <summary>Держит в кадре кусок такой ширины и глубины с серединой в этой точке. Под цифры сверху и кнопки снизу место оставлено.</summary>
        /// <param name="soft">Какую долю пути проехать за кадр, 1 — сразу.</param>
        public void Aim(Vector3 middle, Vector2 size, Vector2 pointer, float soft)
        {
            if (eye == null) return;
            float half = Mathf.Tan(book.lens * 0.5f * Mathf.Deg2Rad), tilt = book.pitch * Mathf.Deg2Rad;
            float wide = size.x / (2f * half * eye.aspect * 0.84f), tall = size.y * Mathf.Sin(tilt) / (2f * half * 0.655f);
            at = Vector3.Lerp(at, middle, soft);
            distance = Mathf.Lerp(distance, Mathf.Max(wide, tall), soft);
            var want = new Vector2(Mathf.Clamp(pointer.x / Mathf.Max(Screen.width, 1) * 2f - 1f, -1f, 1f), Mathf.Clamp(pointer.y / Mathf.Max(Screen.height, 1) * 2f - 1f, -1f, 1f));
            sway = Vector2.Lerp(sway, want, soft * 0.5f);
            Quaternion turn = Quaternion.Euler(book.pitch, 0f, 0f);
            Vector3 aim = root.position + at + turn * new Vector3(0f, distance * half * 0.02f, 0f), from = aim + turn * new Vector3(sway.x * Sway * 3f, sway.y * Sway * 3f, -distance);
            eye.fieldOfView = book.lens;
            eye.transform.SetPositionAndRotation(from, Quaternion.LookRotation(aim - from, turn * Vector3.up));
        }

        // ───────── Мышь ─────────

        public Ray Ray(Vector2 pointer)
        {
            Ray ray = eye != null ? eye.ScreenPointToRay(pointer) : new Ray(root.position + Vector3.up * 5f, Vector3.down);
            return new Ray(ray.origin - root.position, ray.direction);
        }

        /// <summary>Куда смотрит мышь на такой высоте.</summary>
        public Vector3 On(Vector2 pointer, float height)
        {
            Ray ray = Ray(pointer);
            return ray.GetPoint((height - ray.origin.y) / Mathf.Min(ray.direction.y, -0.01f));
        }

        /// <summary>Где на экране эта точка сцены.</summary>
        public Vector2 OnScreen(Vector3 place) => eye != null ? (Vector2)eye.WorldToScreenPoint(root.position + place) : Vector2.zero;

        /// <summary>Куда повернуть надпись, чтобы она смотрела в камеру.</summary>
        public Quaternion Facing => eye != null ? eye.transform.rotation : Quaternion.identity;
    }
}
