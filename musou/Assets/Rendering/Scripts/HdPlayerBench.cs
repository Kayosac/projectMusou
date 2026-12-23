using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou.Rendering
{
    /// <summary>
    /// Замер скорости собранной игры без окна: запустить с -batchmode -musoubench путь_к_отчёту. Рисует в картинку нужного размера, гоняет варианты по кругу и закрывается.
    /// Без этого ключа ничего не делает.
    /// </summary>
    public sealed class HdPlayerBench : MonoBehaviour
    {
        private static string path;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-musoubench");
            if (at < 0 || at + 1 >= args.Length) return;
            path = args[at + 1];
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            DontDestroyOnLoad(new GameObject("Musou Player Bench").AddComponent<HdPlayerBench>().gameObject);
        }

        private readonly struct Way
        {
            public readonly string name;
            public readonly int width, height;
            public readonly float share;
            public readonly HdUpscaler upscaler;
            public readonly Action<bool> set;

            public Way(string name, int width, int height, float share, HdUpscaler upscaler = HdUpscaler.Stp, Action<bool> set = null)
            {
                this.name = name;
                this.width = width;
                this.height = height;
                this.share = share;
                this.upscaler = upscaler;
                this.set = set;
            }
        }

        /// <summary>Кадр 1440p до замеров, рядом с отчётом.</summary>
        private IEnumerator Look(Camera camera, string name)
        {
            var target = new RenderTexture(2560, 1440, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture before = camera.targetTexture;
            camera.targetTexture = target;
            HdResolution.Forced = 1f;
            for (int k = 0; k < 20; k++)
            {
                camera.Render();
                yield return null;
            }
            Save(target, Path.ChangeExtension(path, null) + "_look_" + name + ".png");
            camera.targetTexture = before;
            target.Release();
        }

        private IEnumerator Start()
        {
            Camera camera = Camera.main;
            foreach (PlayerVitals vitals in FindObjectsByType<PlayerVitals>()) vitals.Mortal = false;
            var volume = new GameObject("Musou Bench Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100000f;
            volume.enabled = false;
            var bloom = volume.profile.Add<UnityEngine.Rendering.Universal.Bloom>();
            var blur = volume.profile.Add<UnityEngine.Rendering.Universal.MotionBlur>();
            var data = camera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            int mask = camera.cullingMask;
            Light sun = FindObjectsByType<Light>().First(l => l.type == LightType.Directional);
            LightShadows shadows = sun.shadows;

            Action<bool> Part<T>(VolumeParameter<T> parameter, T value) => off =>
            {
                volume.enabled = off;
                parameter.overrideState = off;
                parameter.value = value;
            };

            Way[] ways =
            {
                new Way("1080p честно", 1920, 1080, 1f),
                new Way("1440p честно", 2560, 1440, 1f),
                new Way("4K честно", 3840, 2160, 1f),
                new Way("4K, 0,67 STP", 3840, 2160, 0.667f),
                new Way("4K, 0,59 STP", 3840, 2160, 0.59f),
                new Way("4K, 0,5 STP", 3840, 2160, 0.5f),
                new Way("4K, 0,59 MetalFX", 3840, 2160, 0.59f, HdUpscaler.MetalFx),
                new Way("4K, 0,5 MetalFX", 3840, 2160, 0.5f, HdUpscaler.MetalFx),
                new Way("4K, 0,5 STP, цвет 32 бита", 3840, 2160, 0.5f, HdUpscaler.Stp, off => UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset.hdrColorBufferPrecision = off ? UnityEngine.Rendering.Universal.HDRColorBufferPrecision._32Bits : UnityEngine.Rendering.Universal.HDRColorBufferPrecision._64Bits),
                new Way("4K честно, цвет 32 бита", 3840, 2160, 1f, HdUpscaler.Stp, off => UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset.hdrColorBufferPrecision = off ? UnityEngine.Rendering.Universal.HDRColorBufferPrecision._32Bits : UnityEngine.Rendering.Universal.HDRColorBufferPrecision._64Bits),
                new Way("4K, 0,5 STP, без свечения", 3840, 2160, 0.5f, HdUpscaler.Stp, Part(bloom.intensity, 0f)),
                new Way("4K, 0,5 STP, без размытия движения", 3840, 2160, 0.5f, HdUpscaler.Stp, Part(blur.intensity, 0f)),
                new Way("4K, 0,5 STP, без постобработки", 3840, 2160, 0.5f, HdUpscaler.Stp, off => data.renderPostProcessing = !off),
                new Way("4K, 0,5 STP, без теней солнца", 3840, 2160, 0.5f, HdUpscaler.Stp, off => sun.shadows = off ? LightShadows.None : shadows),
                new Way("4K, 0,5 STP, пустой кадр", 3840, 2160, 0.5f, HdUpscaler.Stp, off => camera.cullingMask = off ? 0 : mask),
                new Way("4K честно, пустой кадр", 3840, 2160, 1f, HdUpscaler.Stp, off => camera.cullingMask = off ? 0 : mask),
            };
            var found = ways.Select(_ => new List<(float whole, float cpu)>()).ToArray();
            var targets = new Dictionary<(int, int), RenderTexture>();
            yield return new WaitForSecondsRealtime(14f);

            // На земле и на героине должно быть всё, что бывает в бою: лужи, следы, чернота. Заодно видно, не выпал ли шейдер из сборки.
            yield return Look(camera, "1_до");
            Transform hero = FindObjectsByType<PlayerVitals>().First().transform;
            BloodMove move = BloodFx.Book != null ? BloodFx.Book.Find("Katana_4", 0) : null;
            Debug.Log("[Bench] книга " + (BloodFx.Book != null) + ", удар " + (move != null) + ", добивание " + (move != null && move.kill != null) + ", рана " + (move != null && move.wound != null));
            if (move != null)
                for (int i = 0; i < 10; i++) BloodFx.Play(move.kill != null ? move.kill : move.wound, hero.position + Quaternion.Euler(0f, i * 36f, 0f) * Vector3.forward * 2.5f + Vector3.up * 1.4f, Quaternion.Euler(0f, i * 36f, 0f) * Vector3.forward);
            for (float wait = 0f; wait < 3f; wait += Time.unscaledDeltaTime) yield return null;
            Debug.Log("[Bench] мокро под ней " + BloodFx.WetAt(hero.position) + ", рядом " + BloodFx.WetAt(hero.position + Vector3.forward * 3f));
            foreach (Renderer part in hero.GetComponentsInChildren<Renderer>())
                Debug.Log($"[Bench] {part.name} включён {part.enabled} виден {part.isVisible} слой {part.gameObject.layer} где {part.bounds.center} материалы {string.Join(", ", part.sharedMaterials.Select(m => m == null ? "нет" : m.shader.name + " " + m.shader.isSupported + " [" + string.Join(" ", m.shaderKeywords) + "]"))}");
            yield return Look(camera, "2_кровь");
            foreach (PlayerFade fade in FindObjectsByType<PlayerFade>()) typeof(PlayerFade).GetField("preview", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(fade, 0.3f);
            for (float wait = 0f; wait < 3f; wait += Time.unscaledDeltaTime) yield return null;
            yield return Look(camera, "3_чернота");

            for (int round = 0; round < 9; round++)
            {
                for (int i = 0; i < ways.Length; i++)
                {
                    Way way = ways[i];
                    if (!targets.TryGetValue((way.width, way.height), out RenderTexture target)) targets[(way.width, way.height)] = target = new RenderTexture(way.width, way.height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    camera.targetTexture = target;
                    HdResolution.Forced = way.share;
                    HdFeature.SetUpscaler(way.upscaler);
                    way.set?.Invoke(true);
                    // Без окна камера сама не рисует. Рисуем пачку и ждём, пока видеокарта всё доделает: делим время на число кадров.
                    for (int k = 0; k < 10; k++)
                    {
                        camera.Render();
                        yield return null;
                    }
                    Finish(target);
                    float began = Time.realtimeSinceStartup;
                    for (int k = 0; k < Frames; k++)
                    {
                        camera.Render();
                        yield return null;
                    }
                    float sent = Time.realtimeSinceStartup;
                    Finish(target);
                    float done = Time.realtimeSinceStartup;
                    way.set?.Invoke(false);
                    found[i].Add(((done - began) / Frames, (sent - began) / Frames));
                }
                Report(ways, found, round + 1);
                if (round == 0) foreach (Way way in ways.Take(8))
                {
                    camera.targetTexture = targets[(way.width, way.height)];
                    HdResolution.Forced = way.share;
                    HdFeature.SetUpscaler(way.upscaler);
                    for (int k = 0; k < 40; k++)
                    {
                        camera.Render();
                        yield return null;
                    }
                    Save(camera.targetTexture, Path.ChangeExtension(path, null) + "_" + way.height + "_" + (way.share * 100f).ToString("0") + "_" + way.upscaler + ".png");
                }
            }
            Application.Quit();
        }

        private const int Frames = 60;

        private static void Finish(RenderTexture target) => AsyncGPUReadback.Request(target, 0, 0, 1, 0, 1, 0, 1, TextureFormat.RGBA32).WaitForCompletion();

        private static void Report(Way[] ways, List<(float whole, float cpu)>[] found, int rounds)
        {
            var text = new StringBuilder(DateTime.Now.ToString("dd.MM HH:mm") + ", сборка, " + SystemInfo.graphicsDeviceName + ", кругов " + rounds + ". Два самых тихих окна из всех.\n");
            for (int i = 0; i < ways.Length; i++)
            {
                float[] best = found[i].Select(f => f.whole).OrderBy(t => t).Take(2).ToArray();
                float mean = best.Average(), typical = found[i].Select(f => f.whole).OrderBy(t => t).ElementAt(found[i].Count / 2);
                text.AppendLine($"{ways[i].name,-38} {1f / mean,5:0} к/с ({mean * 1000f:0.00} мс), обычно {1f / typical:0} к/с, процессор не дольше {found[i].Min(f => f.cpu) * 1000f:0.00} мс");
            }
            File.WriteAllText(path, text.ToString());
        }

        private static void Save(RenderTexture target, string to)
        {
            RenderTexture.active = target;
            var picture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            RenderTexture.active = null;
            File.WriteAllBytes(to, picture.EncodeToPNG());
            Destroy(picture);
        }
    }
}
