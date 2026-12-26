using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Плата, которая лежит на карте у ворот хранилища, пока её не забрали. Подбежала — подобрала. Модель та же, что на базе, только меньше.
    /// Стоит в координатах острова и уходит вместе с картой. Ставит и спрашивает её ShoreRun.
    /// </summary>
    public sealed class BaseFind
    {
        // Сбоку от ворот, в координатах хранилища: бежать к выходу не мешает, но мимо не пройти. Контейнеры туда не достают, см. ShoreVault.Dress.
        private static readonly Vector3 Place = new Vector3(6.6f, 0f, 3.6f);
        private const float Scale = 0.3f;              // плата шириной 5,9 на базе здесь меньше двух метров
        private const float Reach = 2f, High = 2.5f;   // с какого расстояния подбирает, м
        private const float Bright = 90000f, Lumen = 60000f;
        private const float Tall = 4.5f, Wide = 0.35f;   // столб голограммы над ней: видно через толпу, м
        private static readonly Color Alive = new Color(0.25f, 0.95f, 0.8f);
        private static readonly int GlowId = Shader.PropertyToID("_EmissiveColor");

        private readonly List<Material> paints = new List<Material>();
        private readonly Transform thing;
        private readonly Light lamp;
        private readonly Material beam;
        private float clock;

        public BaseBook.Board Board { get; }
        public Vector3 At => thing.position;

        public BaseFind(BaseBook.Board board, Transform vault)
        {
            Board = board;
            thing = new GameObject("Плата: " + board.title).transform;
            thing.SetParent(vault, false);
            thing.localPosition = Place;
            Vector3 up = vault.up;
            if (Physics.Raycast(thing.position + up * 3f, -up, out RaycastHit hit, 8f, 1, QueryTriggerInteraction.Ignore)) thing.position = hit.point;
            // Лежит на камнях одним краем выше: так её видно с земли, а не с ребра.
            thing.localRotation = Quaternion.Euler(-24f, -16f, 0f);
            thing.position += up * (board.size.y * 0.5f * Scale * Mathf.Sin(24f * Mathf.Deg2Rad) + 0.12f);
            if (board.model != null)
            {
                Transform model = Object.Instantiate(board.model, thing, false).transform;
                model.localScale *= Scale;
                foreach (Renderer look in model.GetComponentsInChildren<Renderer>(true))
                    if (look.name.StartsWith("Ring") || look.name.StartsWith("Track")) paints.AddRange(look.materials);
            }
            lamp = new GameObject("Свет").AddComponent<Light>();
            lamp.transform.SetParent(thing, false);
            lamp.transform.localPosition = Vector3.up * 0.9f;
            lamp.type = LightType.Point;
            lamp.color = Alive;
            lamp.range = 6f;
            lamp.shadows = LightShadows.None;
            var shader = Shader.Find("Musou/Hologram");
            if (shader != null)
            {
                GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.DestroyImmediate(post.GetComponent<Collider>());
                post.name = "Столб";
                post.transform.SetParent(vault, false);
                post.transform.localPosition = thing.localPosition + Vector3.up * (Tall * 0.5f);
                post.transform.localScale = new Vector3(Wide * 2f, Tall * 0.5f, Wide * 2f);
                post.transform.SetParent(thing, true);
                beam = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                beam.SetColor("_Tint", Alive);
                beam.SetFloat("_Tone", 0.12f);
                beam.SetFloat("_Solid", 0.1f);
                beam.SetFloat("_From", -9f);
                beam.SetFloat("_To", 9f);
                var look = post.GetComponent<MeshRenderer>();
                look.sharedMaterial = beam;
                look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Tick(0f);
        }

        public void Tick(float dt)
        {
            clock += dt;
            float beat = 0.45f + 0.55f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(clock * 2.6f), 2f);
            foreach (Material paint in paints) paint.SetColor(GlowId, Alive.linear * (Bright * beat));
            lamp.intensity = Lumen * beat;
            if (beam == null) return;
            beam.SetFloat("_Clock", clock);
            beam.SetFloat("_Foot", thing.position.y);
            beam.SetFloat("_Power", 0.5f + 0.5f * beat);
        }

        public bool Touches(Vector3 hero)
        {
            Vector3 off = thing.parent.InverseTransformPoint(hero) - thing.localPosition;
            return new Vector2(off.x, off.z).magnitude < Reach && Mathf.Abs(off.y) < High;
        }

        public void Dispose()
        {
            foreach (Material paint in paints) Object.Destroy(paint);
            Object.Destroy(beam);
            if (thing != null) Object.Destroy(thing.gameObject);
        }
    }
}
