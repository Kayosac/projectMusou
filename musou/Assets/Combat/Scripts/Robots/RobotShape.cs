using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou
{
    /// <summary>
    /// Временный вид роботов: простые белые тела с розовым глазом, это цвет Сиори, она ими управляет. Настоящую модель класть
    /// в PlayerRobots на префабе. Передом она смотрит по Z, а внутри нужны пустышки с этими именами: у пулемёта «Ствол»
    /// (его дёргает отдача) и «Дуло» (откуда летят пули), у пилы «Диск» (крутится вокруг своей Y).
    /// </summary>
    public sealed class RobotShape
    {
        public const string Barrel = "Ствол", Muzzle = "Дуло", Disc = "Диск";

        private readonly List<Object> made = new List<Object>();
        private Material shell, dark, steel, eye;
        private Mesh teeth;

        /// <summary>Пустышка с этим именем внутри робота. Нет такой — null.</summary>
        public static Transform Find(Transform body, string name)
        {
            foreach (Transform part in body.GetComponentsInChildren<Transform>(true))
                if (part.name == name) return part;
            return null;
        }

        public void Dispose()
        {
            foreach (Object thing in made) CoreUtils.Destroy(thing);
            made.Clear();
        }

        public Transform Gun(GameObject model)
        {
            Transform body = new GameObject("Робот: пулемёт").transform;
            if (Dress(body, model)) return body;
            Paint();
            Part(PrimitiveType.Sphere, body, Vector3.zero, new Vector3(0.30f, 0.25f, 0.36f), shell);
            Part(PrimitiveType.Sphere, body, new Vector3(0f, 0.06f, 0.13f), new Vector3(0.11f, 0.11f, 0.11f), eye);
            Part(PrimitiveType.Cube, body, new Vector3(-0.165f, 0.02f, -0.06f), new Vector3(0.035f, 0.15f, 0.21f), dark);
            Part(PrimitiveType.Cube, body, new Vector3(0.165f, 0.02f, -0.06f), new Vector3(0.035f, 0.15f, 0.21f), dark);
            Transform barrel = new GameObject(Barrel).transform;
            barrel.SetParent(body, false);
            barrel.localPosition = new Vector3(0f, -0.09f, 0.1f);
            Part(PrimitiveType.Cylinder, barrel, new Vector3(0f, 0f, 0.16f), new Vector3(0.07f, 0.17f, 0.07f), dark).localRotation = Quaternion.Euler(90f, 0f, 0f);
            Transform muzzle = new GameObject(Muzzle).transform;
            muzzle.SetParent(barrel, false);
            muzzle.localPosition = new Vector3(0f, 0f, 0.34f);
            return body;
        }

        public Transform Saw(GameObject model)
        {
            Transform body = new GameObject("Робот: пила").transform;
            if (!Dress(body, model))
            {
                Paint();
                Part(PrimitiveType.Sphere, body, new Vector3(0f, 0.09f, 0f), new Vector3(0.36f, 0.22f, 0.36f), shell);
                Part(PrimitiveType.Sphere, body, new Vector3(0f, 0.12f, 0.13f), new Vector3(0.11f, 0.11f, 0.11f), eye);
                Transform disc = new GameObject(Disc, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                disc.SetParent(body, false);
                disc.localPosition = new Vector3(0f, -0.03f, 0f);
                disc.GetComponent<MeshFilter>().sharedMesh = Teeth();
                disc.GetComponent<MeshRenderer>().sharedMaterial = steel;
            }
            else Paint();
            var edge = new GameObject("След").transform;
            edge.SetParent(body, false);
            edge.localPosition = new Vector3(0f, -0.03f, 0f);
            var tail = edge.gameObject.AddComponent<TrailRenderer>();
            tail.sharedMaterial = steel;
            tail.time = 0.14f;
            tail.minVertexDistance = 0.08f;
            tail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(1f, 0f));
            tail.shadowCastingMode = ShadowCastingMode.Off;
            return body;
        }

        private static bool Dress(Transform body, GameObject model)
        {
            if (model == null) return false;
            foreach (Collider solid in Object.Instantiate(model, body, false).GetComponentsInChildren<Collider>()) solid.enabled = false; // иначе за него цеплялась бы камера
            return true;
        }

        private void Paint()
        {
            if (shell != null) return;
            shell = Lit(new Color(0.86f, 0.86f, 0.88f), 0f);
            dark = Lit(new Color(0.10f, 0.10f, 0.12f), 0f);
            steel = Glow(new Color(0.92f, 0.94f, 1f));
            eye = Glow(new Color(2.6f, 0.75f, 1.5f));
        }

        private Material Lit(Color color, float metal)
        {
            var look = new Material(Shader.Find("Musou/HD Lit"));
            look.SetColor("_BaseColor", color);
            look.SetFloat("_Metallic", metal);
            look.SetFloat("_Smoothness", 0.35f);
            made.Add(look);
            return look;
        }

        private Material Glow(Color color)
        {
            var look = new Material(Shader.Find("Musou/HD Unlit"));
            look.SetColor("_UnlitColor", color);
            made.Add(look);
            return look;
        }

        private static Transform Part(PrimitiveType kind, Transform parent, Vector3 at, Vector3 size, Material look)
        {
            GameObject part = GameObject.CreatePrimitive(kind);
            var solid = part.GetComponent<Collider>();
            solid.enabled = false; // Destroy сработает только в конце кадра
            Object.Destroy(solid);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = at;
            part.transform.localScale = size;
            part.GetComponent<Renderer>().sharedMaterial = look;
            return part.transform;
        }

        /// <summary>Плоский диск с косыми зубьями, виден с обеих сторон. Лежит в плоскости XZ.</summary>
        private Mesh Teeth()
        {
            if (teeth != null) return teeth;
            const int count = 14;
            const float outer = 0.5f, inner = 0.4f, half = 0.012f;
            var points = new List<Vector3>();
            var faces = new List<int>();
            for (int side = 0; side < 2; side++)
            {
                float y = side == 0 ? half : -half;
                int first = points.Count;
                points.Add(new Vector3(0f, y, 0f));
                for (int i = 0; i < count; i++)
                {
                    float a = Mathf.PI * 2f * i / count, b = a + Mathf.PI * 2f / count * 0.75f;
                    points.Add(new Vector3(Mathf.Cos(a) * outer, y, Mathf.Sin(a) * outer));
                    points.Add(new Vector3(Mathf.Cos(b) * inner, y, Mathf.Sin(b) * inner));
                }
                for (int i = 0; i < count * 2; i++)
                {
                    int a = first + 1 + i, b = first + 1 + (i + 1) % (count * 2);
                    faces.Add(first);
                    faces.Add(side == 0 ? b : a);
                    faces.Add(side == 0 ? a : b);
                }
            }
            teeth = new Mesh { name = "Пила", vertices = points.ToArray(), triangles = faces.ToArray() };
            teeth.RecalculateNormals();
            teeth.RecalculateBounds();
            made.Add(teeth);
            return teeth;
        }
    }
}
