using System.Collections.Generic;
using System.IO;
using Musou.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Musou.EditorTools
{
    /// <summary>
    /// Собирает сцену-витрину: всё, чего в URP нет и что дописано в Assets/Rendering, стоит рядом и видно с одного места.
    /// Кожа и просвет в «ушах», волосы, светящаяся панель и трубка с тенями, объёмный туман с лучами, контактные тени.
    /// </summary>
    public static class HdGallery
    {
        private const string Folder = "Assets/Rendering/Gallery", ScenePath = Folder + "/Gallery.unity", LookPath = Folder + "/GalleryLook.asset";

        [MenuItem("Musou/URP/Собрать витрину")]
        public static void Build()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(LookPath);
            if (profile == null)
            {
                AssetDatabase.CopyAsset("Assets/Levels/Shore/ShoreLook.asset", LookPath);
                profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(LookPath);
            }
            if (profile.TryGet(out HdSky sky)) sky.exposure.Override(6.2f);
            if (profile.TryGet(out ExposureVolume exposure)) exposure.fixedExposure.Override(7f);
            if (profile.TryGet(out HdFog fog))
            {
                fog.enabled.Override(true);
                fog.volumetric.Override(true);
                fog.meanFreePath.Override(24f);
                fog.baseHeight.Override(0f);
                fog.maximumHeight.Override(12f);
                fog.maxDistance.Override(200f);
                fog.depth.Override(40f);
                fog.anisotropy.Override(0.55f);
            }
            HdSkin skin = profile.TryGet(out HdSkin old) ? old : Add<HdSkin>(profile);
            skin.enabled.Override(true);
            foreach (VolumeComponent part in profile.components) EditorUtility.SetDirty(part);
            EditorUtility.SetDirty(profile);

            var volume = new GameObject("Свет и цвет").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;

            var sun = new GameObject("Солнце").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.intensity = 900f;
            sun.color = new Color(1f, 0.86f, 0.7f);
            sun.transform.rotation = Quaternion.Euler(28f, 152f, 0f);
            sun.gameObject.AddComponent<HdSun>().angle = 1.5f;
            RenderSettings.sun = sun;
            RenderSettings.skybox = AssetDatabase.LoadAssetAtPath<Material>("Assets/Settings/Urp/MusouSky.mat");
            RenderSettings.ambientMode = AmbientMode.Custom;

            Material grey = Mat("Grey", "Musou/HD Lit", m => m.SetColor("_BaseColor", new Color(0.55f, 0.55f, 0.55f))), gloss = Mat("Gloss", "Musou/HD Lit", m =>
            {
                m.SetColor("_BaseColor", new Color(0.18f, 0.18f, 0.2f));
                m.SetFloat("_Smoothness", 0.82f);
            });
            Material flesh = Mat("Skin", "Musou/HD Skin", m =>
            {
                m.SetColor("_BaseColor", new Color(0.86f, 0.64f, 0.55f));
                m.SetFloat("_Smoothness", 0.55f);
                m.SetFloat("_Thickness", 9f);
            }), plain = Mat("Skin Off", "Musou/HD Lit", m =>
            {
                m.SetColor("_BaseColor", new Color(0.86f, 0.64f, 0.55f));
                m.SetFloat("_Smoothness", 0.55f);
            });
            Material hair = Mat("Hair", "Musou/HD Hair", m =>
            {
                m.SetColor("_BaseColor", new Color(0.32f, 0.16f, 0.09f));
                m.SetFloat("_Smoothness", 0.72f);
                m.SetFloat("_DoubleSidedEnable", 1f);
                m.SetFloat("_CullMode", 0f);
                m.EnableKeyword("_DOUBLESIDED_ON");
                m.SetFloat("_HairAcross", 0f);
            });

            Box("Пол", new Vector3(0f, -0.1f, 4f), new Vector3(24f, 0.2f, 20f), gloss);
            Box("Стена", new Vector3(0f, 2f, 9f), new Vector3(24f, 4.4f, 0.3f), grey);
            for (int i = 0; i < 7; i++) Box("Столб " + i, new Vector3(-9f + i * 1.1f, 2f, 7.2f), new Vector3(0.35f, 4f, 0.35f), grey); // сквозь них лучи

            Head("Кожа", new Vector3(-1.1f, 1.2f, 1.6f), flesh);
            Head("Та же без рассеивания", new Vector3(0.1f, 1.2f, 1.6f), plain);
            var lock1 = new GameObject("Волосы", typeof(MeshFilter), typeof(MeshRenderer));
            lock1.GetComponent<MeshFilter>().sharedMesh = Strands();
            lock1.GetComponent<MeshRenderer>().sharedMaterial = hair;
            lock1.transform.position = new Vector3(1.4f, 1.65f, 1.7f);

            HdAreaLight panel = Area("Панель", new Vector3(4.2f, 1.5f, 4.6f), Quaternion.Euler(0f, 205f, 0f), new Vector2(1.6f, 1f), new Color(0.45f, 0.7f, 1f), 5200f);
            Glow(panel, 1f);
            HdAreaLight tube = Area("Трубка", new Vector3(-3.4f, 1.1f, 3.4f), Quaternion.Euler(0f, 160f, 90f), new Vector2(1.8f, 0f), new Color(1f, 0.35f, 0.25f), 2400f);
            tube.shape = HdAreaLight.Shape.Tube;
            Glow(tube, 1f);
            for (int i = 0; i < 5; i++) Box("Прут " + i, new Vector3(3.0f + i * 0.22f, 0.5f, 3.2f + i * 0.12f), new Vector3(0.05f, 1f, 0.05f), grey);
            for (int i = 0; i < 6; i++) Box("Мелочь " + i, new Vector3(-0.6f + i * 0.28f, 0.03f, 0.6f), new Vector3(0.12f, 0.06f, 0.12f), grey).transform.rotation = Quaternion.Euler(0f, i * 23f, 0f);

            var bulb = new GameObject("Лампа").AddComponent<Light>();
            bulb.type = LightType.Point;
            bulb.intensity = 160f;
            bulb.range = 9f;
            bulb.color = new Color(1f, 0.75f, 0.4f);
            bulb.shadows = LightShadows.Soft;
            bulb.transform.position = new Vector3(1.6f, 2.6f, 5.6f);
            HdLamp lamp = bulb.gameObject.AddComponent<HdLamp>();
            lamp.radius = 0.12f;
            lamp.contact = true;
            lamp.fog = 2f;
            HdMist mist = new GameObject("Облако").AddComponent<HdMist>();
            mist.ball = true;
            mist.size = new Vector3(4f, 2f, 4f);
            mist.meanFreePath = 3f;
            mist.transform.position = new Vector3(6.4f, 0.8f, 6.6f);

            var camera = new GameObject("Камера", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            camera.tag = "MainCamera";
            camera.transform.SetPositionAndRotation(new Vector3(0.4f, 1.55f, -2.6f), Quaternion.Euler(3f, 2f, 0f));
            camera.fieldOfView = 50f;
            camera.nearClipPlane = 0.1f;
            UniversalAdditionalCameraData own = camera.GetUniversalAdditionalCameraData();
            own.renderPostProcessing = true;
            own.antialiasing = AntialiasingMode.TemporalAntiAliasing;
            own.dithering = true;

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[URP] витрина: " + ScenePath);
        }

        private static T Add<T>(VolumeProfile profile) where T : VolumeComponent
        {
            T made = profile.Add<T>(false);
            made.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(made, profile);
            return made;
        }

        private static Material Mat(string name, string shader, System.Action<Material> setup)
        {
            string path = Folder + "/" + name + ".mat";
            var made = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (made == null)
            {
                made = new Material(Shader.Find(shader)) { name = name };
                AssetDatabase.CreateAsset(made, path);
            }
            setup(made);
            EditorUtility.SetDirty(made);
            return made;
        }

        private static GameObject Box(string name, Vector3 at, Vector3 size, Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.position = at;
            box.transform.localScale = size;
            box.GetComponent<Renderer>().sharedMaterial = material;
            return box;
        }

        /// <summary>Голова из шара с носом и тонкими ушами: на них видно и мягкую границу света, и просвет.</summary>
        private static void Head(string name, Vector3 at, Material material)
        {
            var head = new GameObject(name).transform;
            head.position = at;
            Ball(head, Vector3.zero, new Vector3(0.62f, 0.78f, 0.7f), material);
            Ball(head, new Vector3(0f, -0.02f, -0.36f), new Vector3(0.1f, 0.2f, 0.16f), material);
            Ball(head, new Vector3(-0.33f, 0f, 0.02f), new Vector3(0.03f, 0.2f, 0.14f), material).localRotation = Quaternion.Euler(0f, -28f, 0f);
            Ball(head, new Vector3(0.33f, 0f, 0.02f), new Vector3(0.03f, 0.2f, 0.14f), material).localRotation = Quaternion.Euler(0f, 28f, 0f);
            Ball(head, new Vector3(0f, -0.5f, 0.05f), new Vector3(0.3f, 0.5f, 0.3f), material);
        }

        private static Transform Ball(Transform parent, Vector3 at, Vector3 size, Material material)
        {
            Transform ball = GameObject.CreatePrimitive(PrimitiveType.Sphere).transform;
            ball.SetParent(parent, false);
            ball.localPosition = at;
            ball.localScale = size;
            ball.GetComponent<Renderer>().sharedMaterial = material;
            return ball;
        }

        private static HdAreaLight Area(string name, Vector3 at, Quaternion turn, Vector2 size, Color colour, float lumens)
        {
            var light = new GameObject(name).AddComponent<HdAreaLight>();
            light.transform.SetPositionAndRotation(at, turn);
            light.size = size;
            light.colour = colour;
            light.lumens = lumens;
            light.range = 14f;
            return light;
        }

        /// <summary>Сама светящаяся поверхность, той же яркости, что и её свет.</summary>
        private static void Glow(HdAreaLight light, float share)
        {
            Vector4 nits = light.Luminance * share;
            bool tube = light.shape == HdAreaLight.Shape.Tube;
            Material material = Mat("Glow " + (tube ? "Tube" : "Panel"), "Musou/HD Lit", m =>
            {
                m.SetColor("_BaseColor", Color.black);
                m.SetColor("_EmissiveColor", tube ? new Color(nits.x, nits.y, nits.z) * 4f : new Color(nits.x, nits.y, nits.z));
            });
            GameObject body = GameObject.CreatePrimitive(tube ? PrimitiveType.Capsule : PrimitiveType.Quad);
            body.name = "Сама поверхность";
            body.transform.SetParent(light.transform, false);
            body.transform.localRotation = tube ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.Euler(0f, 180f, 0f);
            body.transform.localScale = tube ? new Vector3(0.05f, light.size.x * 0.5f, 0.05f) : new Vector3(light.size.x, light.size.y, 1f);
            var view = body.GetComponent<Renderer>();
            view.sharedMaterial = material;
            view.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>Прядь из полос. Касательная каждой вершины идёт вдоль волоса, по ней и ложатся блики.</summary>
        private static Mesh Strands()
        {
            const string path = Folder + "/Strands.asset";
            var made = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (made != null) return made;
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            var along = new List<Vector4>();
            var uv = new List<Vector2>();
            var faces = new List<int>();
            Random.InitState(7);
            const int steps = 14;
            for (int s = 0; s < 420; s++)
            {
                float turn = Random.Range(-1.9f, 1.9f), out1 = Random.Range(0.3f, 0.36f), wave = Random.value * 6f, wide = Random.Range(0.006f, 0.014f);
                var side = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn));
                Vector3 Point(float t) => new Vector3(-Mathf.Sin(turn) * 0.02f, 0f, -Mathf.Cos(turn) * 0.02f) + new Vector3(Mathf.Sin(turn), 0f, -Mathf.Cos(turn)) * (out1 * Mathf.Sqrt(Mathf.Min(t * 5f, 1f)) + 0.03f * t) + Vector3.down * (t * t * 0.4f + t * 0.75f) + side * (Mathf.Sin(t * 5f + wave) * 0.018f);
                int from = points.Count;
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    Vector3 at = Point(t), way = (Point(t + 0.02f) - Point(t - 0.02f)).normalized, normal = Vector3.Cross(side, way).normalized;
                    if (Vector3.Dot(normal, new Vector3(at.x, 0f, at.z)) < 0f) normal = -normal;
                    for (int k = -1; k <= 1; k += 2)
                    {
                        points.Add(at + side * (wide * k * (1f - t * 0.8f)));
                        normals.Add((normal + side * (k * 0.25f)).normalized);
                        along.Add(new Vector4(way.x, way.y, way.z, 1f));
                        uv.Add(new Vector2(k * 0.5f + 0.5f, t));
                    }
                    if (i == 0) continue;
                    int a = from + i * 2;
                    faces.AddRange(new[] { a - 2, a, a - 1, a - 1, a, a + 1 });
                }
            }
            made = new Mesh { name = "Strands", indexFormat = IndexFormat.UInt32 };
            made.SetVertices(points);
            made.SetNormals(normals);
            made.SetTangents(along);
            made.SetUVs(0, uv);
            made.SetTriangles(faces, 0);
            made.RecalculateBounds();
            AssetDatabase.CreateAsset(made, path);
            return made;
        }
    }
}
