using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou
{
    /// <summary>Материалы и простые детали блокаута: коробки, трубы, машины, вода. Всё ставится детьми Parent, в его координатах.</summary>
    public sealed class ShoreKit
    {
        public readonly Material Rock, Concrete, Metal, Dark, Asphalt, Paint, Rust, Lamp, Water, Foam;
        // Морское дно и траулеры.
        public readonly Material Sand, Hull, Keel, Cabin, Deck, Yellow, Orange, Net, Warm;
        public Transform Parent;

        private static readonly Color[] CarColors = { new Color(0.62f, 0.62f, 0.6f), new Color(0.12f, 0.13f, 0.15f), new Color(0.35f, 0.07f, 0.06f), new Color(0.16f, 0.22f, 0.3f), new Color(0.75f, 0.74f, 0.7f) };
        private readonly List<Object> made = new List<Object>();
        private readonly Material[] cars = new Material[CarColors.Length];
        private readonly Material source;

        public ShoreKit(Material source)
        {
            this.source = source;
            Rock = Make(Color.white, 0.2f, Tones());
            Concrete = Make(new Color(0.5f, 0.5f, 0.49f), 0.15f);
            Metal = Make(new Color(0.3f, 0.32f, 0.34f), 0.45f);
            Dark = Make(new Color(0.03f, 0.03f, 0.035f), 0.3f);
            Asphalt = Make(new Color(0.1f, 0.1f, 0.11f), 0.25f);
            Paint = Make(new Color(0.72f, 0.72f, 0.7f), 0.3f);
            Rust = Make(new Color(0.34f, 0.13f, 0.08f), 0.2f);
            Lamp = Make(new Color(0.9f, 0.04f, 0.03f), 0.3f);
            Lamp.SetColor("_EmissiveColor", new Color(16000f, 260f, 160f));
            Water = Make(new Color(0.13f, 0.17f, 0.19f), 0.86f);
            Foam = Make(Color.white, 0.35f, Streams());
            Sand = Make(new Color(0.27f, 0.255f, 0.24f), 0.42f);
            Hull = Make(new Color(0.16f, 0.2f, 0.23f), 0.45f);
            Keel = Make(new Color(0.52f, 0.2f, 0.16f), 0.3f);
            Cabin = Make(new Color(0.8f, 0.76f, 0.68f), 0.35f);
            Deck = Make(new Color(0.4f, 0.375f, 0.345f), 0.25f);
            Yellow = Make(new Color(0.82f, 0.56f, 0.13f), 0.4f);
            Orange = Make(new Color(0.88f, 0.36f, 0.14f), 0.45f);
            Net = Make(new Color(0.15f, 0.27f, 0.22f), 0.15f);
            Warm = Make(new Color(0.9f, 0.62f, 0.32f), 0.3f);
            Warm.SetColor("_EmissiveColor", new Color(9000f, 5200f, 2100f));
            for (int i = 0; i < cars.Length; i++) cars[i] = Make(CarColors[i], 0.55f);
        }

        public void Dispose()
        {
            foreach (Object thing in made)
            {
                if (Application.isPlaying) Object.Destroy(thing);
                else Object.DestroyImmediate(thing); // площадка строится и без Play
            }
            made.Clear();
        }

        /// <summary>Столбы острова: картинка и коллайдер.</summary>
        public void Pour(ShoreSlab slab, Transform home, bool solid)
        {
            Parent = home;
            foreach (ShoreMesh block in slab.Look()) Shape("Столбы", block, Rock);
            if (solid) home.gameObject.AddComponent<MeshCollider>().sharedMesh = Bake(slab.Body(), "Столбы, коллайдер");
        }

        // ───────── Детали ─────────

        public GameObject Box(string name, Vector3 center, Vector3 size, float yaw, Material material, bool solid = true)
        {
            GameObject box = Primitive(PrimitiveType.Cube, name, material, solid);
            box.transform.localPosition = center;
            box.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            box.transform.localScale = size;
            return box;
        }

        /// <param name="foot">Середина низа.</param>
        public void Tube(string name, Vector3 foot, float radius, float height, Material material, bool solid = true)
        {
            GameObject tube = Primitive(PrimitiveType.Cylinder, name, material, false);
            tube.transform.localPosition = foot + Vector3.up * (height * 0.5f);
            tube.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            if (!solid) return;
            var body = tube.AddComponent<MeshCollider>();
            body.sharedMesh = tube.GetComponent<MeshFilter>().sharedMesh;
            body.convex = true;
        }

        public GameObject Ball(string name, Vector3 center, float radius, Material material)
        {
            GameObject ball = Primitive(PrimitiveType.Sphere, name, material, false);
            ball.transform.localPosition = center;
            ball.transform.localScale = Vector3.one * (radius * 2f);
            return ball;
        }

        /// <summary>Твёрдая доска от одной точки до другой: по ней бегут. Точки лежат посередине верха.</summary>
        public void Plank(string name, Vector3 from, Vector3 to, float width, float thick, Material material, Vector3 up)
        {
            GameObject plank = Primitive(PrimitiveType.Cube, name, material, true);
            Quaternion turn = Quaternion.LookRotation(to - from, up);
            plank.transform.localPosition = (from + to) * 0.5f - turn * Vector3.up * (thick * 0.5f);
            plank.transform.localRotation = turn;
            plank.transform.localScale = new Vector3(width, thick, Vector3.Distance(from, to));
        }

        /// <summary>Делает форму твёрдой, при нужде по другой сетке.</summary>
        public void Solid(GameObject thing, ShoreMesh body = null)
        {
            thing.AddComponent<MeshCollider>().sharedMesh = body == null ? thing.GetComponent<MeshFilter>().sharedMesh : Bake(body, thing.name + ", коллайдер");
        }

        public void Disc(string name, Vector3 center, float radius, Material material) => Tube(name, center - Vector3.up * 0.04f, radius, 0.04f, material, false);

        /// <summary>Тонкая балка без коллайдера.</summary>
        public void Beam(string name, Vector3 from, Vector3 to, float thickness, Material material)
        {
            GameObject beam = Primitive(PrimitiveType.Cube, name, material, false);
            beam.transform.localPosition = (from + to) * 0.5f;
            beam.transform.localRotation = Quaternion.LookRotation(to - from);
            beam.transform.localScale = new Vector3(thickness, thickness, Vector3.Distance(from, to));
        }

        /// <summary>Лежачий восьмигранник, верх плоский: по нему можно бежать.</summary>
        public void Prism(string name, Vector3 from, Vector3 to, float apothem, Material material, bool solid)
        {
            GameObject prism = Shape(name, PrismMesh(Vector3.Distance(from, to), apothem), material);
            prism.transform.localPosition = from;
            prism.transform.localRotation = Quaternion.LookRotation(to - from);
            if (!solid) return;
            var body = prism.AddComponent<MeshCollider>();
            body.sharedMesh = prism.GetComponent<MeshFilter>().sharedMesh;
            body.convex = true;
        }

        public void Car(Vector3 at, float yaw, int number)
        {
            Material paint = cars[number % cars.Length];
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            bool van = number % 5 == 3;
            Box("Машина", at + Vector3.up * 0.62f, new Vector3(1.8f, 0.75f, 4.4f), yaw, paint);
            Box("Машина", at + turn * new Vector3(0f, van ? 1.45f : 1.3f, van ? 0.25f : -0.25f), new Vector3(1.6f, van ? 0.95f : 0.62f, van ? 3.7f : 2.2f), yaw, van ? paint : Dark);
            for (int i = 0; i < 4; i++)
                Box("Колесо", at + turn * new Vector3((i & 1) == 0 ? -0.82f : 0.82f, 0.32f, i < 2 ? -1.4f : 1.4f), new Vector3(0.24f, 0.62f, 0.62f), yaw, Dark, false);
        }

        /// <summary>Падающая вода: полотно, которое смотрит на восток.</summary>
        /// <param name="top">Середина верхнего края.</param>
        public void Falls(string name, Vector3 top, float width, float height, float yaw)
        {
            var mesh = new ShoreMesh();
            float half = width * 0.5f, drop = 0f, forward = 0f;
            for (int i = 0; i < 6; i++)
            {
                float nextDrop = height * (i + 1) / 6f, nextForward = 1.6f * Mathf.Sqrt((i + 1) / 6f);
                mesh.Quad(new Vector3(nextForward, -nextDrop, -half), new Vector3(forward, -drop, -half), new Vector3(forward, -drop, half), new Vector3(nextForward, -nextDrop, half),
                    new Vector2(0f, -nextDrop / 12f), new Vector2(0f, -drop / 12f), new Vector2(width / 14f, -drop / 12f), new Vector2(width / 14f, -nextDrop / 12f));
                drop = nextDrop;
                forward = nextForward;
            }
            GameObject falls = Shape(name, mesh, Foam);
            falls.transform.localPosition = top;
            falls.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }

        public GameObject Shape(string name, ShoreMesh shape, Material material, bool shadow = true)
        {
            var thing = new GameObject(name);
            thing.transform.SetParent(Parent, false);
            thing.AddComponent<MeshFilter>().sharedMesh = Bake(shape, name);
            var look = thing.AddComponent<MeshRenderer>();
            look.sharedMaterial = material;
            look.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return thing;
        }

        public Mesh Bake(ShoreMesh shape, string name)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(shape.Points);
            mesh.SetNormals(shape.Normals);
            mesh.SetUVs(0, shape.Uvs);
            mesh.SetTriangles(shape.Triangles, 0);
            mesh.RecalculateBounds();
            made.Add(mesh);
            return mesh;
        }

        /// <summary>Столб вдоль оси Z.</summary>
        public static ShoreMesh PrismMesh(float length, float apothem)
        {
            var mesh = new ShoreMesh();
            float radius = apothem / Mathf.Cos(22.5f * Mathf.Deg2Rad);
            Vector3 Rim(int k, float z)
            {
                float angle = (k * 45f + 22.5f) * Mathf.Deg2Rad;
                return new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, z);
            }
            for (int k = 0; k < 8; k++)
            {
                Vector3 a = Rim(k, 0f), b = Rim(k + 1, 0f), c = Rim(k + 1, length), d = Rim(k, length);
                float v = k == 1 ? ShoreMesh.Top : ShoreMesh.Side;
                mesh.Quad(a, b, c, d, 0.5f, v, v);
                mesh.Triangle(Vector3.zero, b, a, 0.5f, ShoreMesh.Side);
                mesh.Triangle(new Vector3(0f, 0f, length), d, c, 0.5f, ShoreMesh.Side);
            }
            return mesh;
        }

        private GameObject Primitive(PrimitiveType type, string name, Material material, bool solid)
        {
            GameObject thing = GameObject.CreatePrimitive(type);
            thing.name = name;
            thing.transform.SetParent(Parent, false);
            thing.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (!solid) Object.DestroyImmediate(thing.GetComponent<Collider>());
            return thing;
        }

        // ───────── Материалы ─────────

        private Material Make(Color color, float smooth, Texture2D map = null)
        {
            var material = new Material(source) { hideFlags = HideFlags.DontSave };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smooth);
            if (map != null) material.SetTexture("_BaseColorMap", map);
            made.Add(material);
            return material;
        }

        /// <summary>
        /// Тона камня: по горизонтали столбы разные, по вертикали глубина грани, фаска и верх.
        /// Перекрасить весь берег можно здесь.
        /// </summary>
        private Texture2D Tones()
        {
            const int width = 32, height = 64;
            var map = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    float v = (y + 0.5f) / height, own = (ShoreNoise.Hash(x, 1, 5) - 0.5f) * 0.09f;
                    float tone = v < 0.57f ? Mathf.Lerp(0.13f, 0.4f, Mathf.Pow(v / ShoreMesh.Side, 0.8f)) : v < 0.76f ? 0.68f : 0.52f;
                    tone = Mathf.Clamp01(tone + own);
                    map.SetPixel(x, y, new Color(tone * 0.98f, tone, tone * 1.02f));
                }
            map.Apply(false, true);
            made.Add(map);
            return map;
        }

        /// <summary>Струи: длинные вертикальные полосы белого по тёмному, бесшовные.</summary>
        private Texture2D Streams()
        {
            const int size = 128;
            var map = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float wide = Tiled(x / 9f, y / 64f, 14, 2, 71), thin = Tiled(x / 3f, y / 32f, 42, 4, 72);
                    float foam = Mathf.Clamp01(0.3f + 0.75f * wide * wide + 0.35f * (thin - 0.5f));
                    map.SetPixel(x, y, Color.Lerp(new Color(0.34f, 0.4f, 0.43f), new Color(0.9f, 0.93f, 0.94f), foam));
                }
            map.Apply(true, true);
            made.Add(map);
            return map;
        }

        private static float Tiled(float x, float y, int periodX, int periodY, int seed)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = Mathf.SmoothStep(0f, 1f, x - ix), fy = Mathf.SmoothStep(0f, 1f, y - iy);
            float At(int px, int py) => ShoreNoise.Hash(px % periodX, py % periodY, seed);
            return Mathf.Lerp(Mathf.Lerp(At(ix, iy), At(ix + 1, iy), fx), Mathf.Lerp(At(ix, iy + 1), At(ix + 1, iy + 1), fx), fy);
        }
    }
}
