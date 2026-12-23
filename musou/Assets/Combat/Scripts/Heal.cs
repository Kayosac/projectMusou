using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Хилка. Падает только с убитого крупного врага и лежит, пока её не подберут. Рядом с раненой героиней сама летит к ней,
    /// а у здоровой остаётся лежать. Вид временный: белый шарик.
    /// </summary>
    public sealed class Heal : MonoBehaviour
    {
        private const float Size = 0.3f, Height = 0.9f, Bob = 0.1f; // м
        private const float Pull = 3.5f, Take = 0.9f;               // с такого расстояния летит к ней и с такого подобрана, м
        private const float Calm = 0.45f;                           // столько секунд просто падает, чтобы её успели заметить

        private static readonly List<Heal> all = new List<Heal>();
        private static Material look;

        private PlayerVitals hero;
        private Vector3 place, last; // место в координатах куска, на котором лежит; где героиня была в прошлом кадре
        private float age, speed;
        private bool drawn;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget() => all.Clear();

        /// <summary>Уронить хилку. feet — место на земле.</summary>
        public static void Drop(Vector3 feet)
        {
            var body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var solid = body.GetComponent<Collider>();
            solid.enabled = false; // Destroy сработает только в конце кадра
            Destroy(solid);
            body.name = "Хилка";
            if (look == null)
            {
                look = new Material(Shader.Find("Musou/HD Unlit"));
                look.SetColor("_UnlitColor", new Color(1.6f, 1.6f, 1.6f));
            }
            body.GetComponent<Renderer>().sharedMaterial = look;
            body.transform.localScale = Vector3.one * Size;
            // На живом берегу куски плывут: лежит на своём и уезжает вместе с ним.
            var space = FindFirstObjectByType<ShoreSpace>();
            if (space != null && space.isActiveAndEnabled && space.Current != null) body.transform.SetParent(space.Current.Home, true);
            body.AddComponent<Heal>().Lie(feet);
        }

        /// <summary>Убрать все: началась новая вылазка.</summary>
        public static void Clear()
        {
            foreach (Heal heal in all) if (heal != null) Destroy(heal.gameObject);
            all.Clear();
        }

        private void Lie(Vector3 feet)
        {
            all.Add(this);
            hero = FindFirstObjectByType<PlayerVitals>();
            if (hero != null) last = hero.transform.position;
            place = transform.parent != null ? transform.parent.InverseTransformPoint(feet) : feet;
            Settle();
        }

        private void OnDestroy() => all.Remove(this);

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || hero == null) return;
            age += dt;
            Vector3 feet = hero.transform.position, from = last;
            last = feet;
            bool wants = age >= Calm && !hero.IsDead && hero.Health < 1f;
            if (!wants) drawn = false;
            else if (!drawn && Near(from, feet) <= Pull)
            {
                drawn = true;
                speed = 6f;
            }

            if (drawn)
            {
                // Догоняет её и на «Пуле».
                speed += 60f * dt;
                transform.position = Vector3.MoveTowards(transform.position, feet + Vector3.up, speed * dt);
            }
            else Settle();
            if (wants && Near(from, feet) <= Take && hero.TakeHeal()) Destroy(gameObject);
        }

        /// <summary>Подпрыгивает из тела и повисает над землёй.</summary>
        private void Settle()
        {
            float u = Mathf.Clamp01(age / Calm), hop = Height * u * (2f - u) + 0.5f * Mathf.Sin(Mathf.PI * u);
            Vector3 up = transform.parent != null ? transform.parent.up : Vector3.up, ground = transform.parent != null ? transform.parent.TransformPoint(place) : place;
            transform.position = ground + up * (hop + Bob * Mathf.Sin(age * 2.6f) * u);
        }

        /// <summary>Насколько близко героиня прошла за кадр: на 20 м/с между кадрами треть метра и больше.</summary>
        private float Near(Vector3 from, Vector3 to)
        {
            Vector3 at = transform.position - Vector3.up, path = to - from;
            float square = path.sqrMagnitude;
            // Длинный скачок это перенос героини, а не бег.
            Vector3 near = square < 0.000001f || square > 25f ? to : from + path * Mathf.Clamp01(Vector3.Dot(at - from, path) / square);
            return Vector3.Distance(at, near);
        }
    }
}
