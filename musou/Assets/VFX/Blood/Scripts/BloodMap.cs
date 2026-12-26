using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Musou
{
    /// <summary>
    /// Кровь на земле: одна большая карта вокруг героини. Каждая капля и каждое пятно добавляют в неё немного крови,
    /// соседние сливаются в лужи, лужи в море. Цена не зависит от числа убитых: это всегда одна наклейка HDRP.
    /// Карта закольцована и едет вместе с героиней, дальние края забываются.
    /// </summary>
    public sealed class BloodMap
    {
        private const int Cells = 8;      // карта едет такими кусками
        private const int Coarse = BloodLayJob.Coarse;
        private const int MaxStamps = 8192;
        private const int MaxDrinks = 32;  // столько слоёв «лужи уходят» за кадр, вместе с повторами на швах карты
        /// <summary>С этого значения WetAt это уже лужа.</summary>
        public const float Pool = 0.5f;

        [StructLayout(LayoutKind.Sequential)]
        public struct Stamp
        {
            public Vector4 place; // xy центр в долях карты, z поворот, w вид (−1 стереть)
            public Vector4 size;  // xy полуразмер в долях карты, z сколько, w высота пола
            public Vector4 seed;
        }

        private static readonly int MapId = Shader.PropertyToID("_BloodMap");
        private static readonly int MapInfoId = Shader.PropertyToID("_BloodMapInfo");
        private static readonly int StampsId = Shader.PropertyToID("_Stamps");
        private static readonly int FirstId = Shader.PropertyToID("_First");
        private static readonly int KeepId = Shader.PropertyToID("_Keep");

        private readonly BloodBook book;
        private readonly Material stampMaterial, groundMaterial;
        private readonly RenderTexture map;
        private readonly GraphicsBuffer buffer;
        private readonly CommandBuffer commands = new CommandBuffer { name = "Blood map" };
        private readonly GameObject host;
        private readonly DecalProjector projector;
        /// <summary>Место, откуда кровь уходит прямо сейчас.</summary>
        private struct Drink
        {
            public Vector2 At;
            public float Radius, Left, Time, Seed;
        }

        private readonly List<Stamp> wipes = new List<Stamp>(64), drinks = new List<Stamp>(MaxDrinks);
        private readonly List<Drink> going = new List<Drink>();
        private NativeList<Stamp> stamps;
        private NativeList<BloodDab> fresh, growing;
        private readonly Vector2Int[] owner = new Vector2Int[Cells * Cells];
        private NativeArray<float> coarse;
        private readonly float side;
        private readonly float baseHeight;
        private Vector2Int centre;
        private float dryClock, shownAt;

        public RenderTexture Texture => map;
        /// <summary>Сюда складывают новые пятна, их заберёт ближайший Lay.</summary>
        internal NativeList<BloodDab> Fresh => fresh;

        public BloodMap(BloodBook book, Vector3 at, bool hidden)
        {
            this.book = book;
            side = Mathf.Max(16f, book.mapMeters);
            baseHeight = at.y;
            stampMaterial = new Material(book.stampShader) { hideFlags = HideFlags.HideAndDontSave };
            // Без инстансинга HDRP не рисует наклейки, а роняет весь кадр в чёрный.
            groundMaterial = new Material(book.groundShader) { hideFlags = HideFlags.HideAndDontSave, enableInstancing = true };
            int pixels = Mathf.Clamp(book.mapPixels, 256, 8192);
            map = new RenderTexture(pixels, pixels, 0, RenderTextureFormat.RGHalf, RenderTextureReadWrite.Linear)
            {
                name = "Blood map", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave,
            };
            map.Create();
            stamps = new NativeList<Stamp>(MaxStamps, Allocator.Persistent);
            fresh = new NativeList<BloodDab>(2048, Allocator.Persistent);
            growing = new NativeList<BloodDab>(512, Allocator.Persistent);
            coarse = new NativeArray<float>(Coarse * Coarse, Allocator.Persistent);
            buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, MaxStamps, Marshal.SizeOf<Stamp>());

            host = new GameObject("Кровь на земле") { hideFlags = Flags(hidden) };
            host.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // проектор светит вдоль своей оси Z
            projector = host.AddComponent<DecalProjector>();
            projector.material = groundMaterial;
            projector.pivot = Vector3.zero;
            projector.size = new Vector3(side, side, 40f);
            projector.drawDistance = 1000f;
            projector.fadeScale = 1f;
            projector.enabled = false; // пока на земле сухо, наклейка не стоит ничего
            Clear();
            Follow(at, true);
        }

        /// <summary>
        /// В игре проекторы держим без DontSave. URP заводит учёт наклеек заново при каждой пересборке рендерера и ищет готовые обычным
        /// поиском по сцене, а объекты с DontSave он не находит: наклейка, включённая до первого кадра, молча пропадает.
        /// </summary>
        internal static HideFlags Flags(bool hidden) => hidden ? HideFlags.HideAndDontSave : Application.isPlaying ? HideFlags.None : HideFlags.DontSave;

        public void Dispose()
        {
            commands.Release();
            stamps.Dispose();
            fresh.Dispose();
            growing.Dispose();
            coarse.Dispose();
            buffer.Release();
            map.Release();
            Kill(map);
            Kill(stampMaterial);
            Kill(groundMaterial);
            if (host != null) Kill(host);
        }

        private static void Kill(Object what)
        {
            if (Application.isPlaying) Object.Destroy(what);
            else Object.DestroyImmediate(what);
        }

        /// <summary>Дождаться фоновой задачи, которая может складывать сюда пятна.</summary>
        internal System.Action Settle;

        public void Clear()
        {
            Settle?.Invoke();
            stamps.Clear();
            wipes.Clear();
            going.Clear();
            growing.Clear();
            fresh.Clear();
            for (int i = 0; i < coarse.Length; i++) coarse[i] = 0f;
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = map;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = before;
        }

        /// <summary>Сколько крови под этой точкой: 0 сухо, от 0,5 лужа.</summary>
        public float WetAt(Vector3 at) => coarse[BloodLayJob.Index(math.frac(new float2(at.x, at.z) / side))];

        /// <summary>Середины всех луж не дальше radius от места, с шагом грубой карты. Высоту берёт у самого места.</summary>
        public void Pools(Vector3 at, float radius, List<Vector3> into)
        {
            const float Half = 0.5f;
            float cell = side / Coarse;
            int reach = Mathf.CeilToInt(radius / cell), x0 = Mathf.FloorToInt(at.x / cell), z0 = Mathf.FloorToInt(at.z / cell);
            for (int z = z0 - reach; z <= z0 + reach; z++)
            for (int x = x0 - reach; x <= x0 + reach; x++)
            {
                var spot = new Vector3((x + Half) * cell, at.y, (z + Half) * cell);
                if ((spot - at).sqrMagnitude <= radius * radius && WetAt(spot) >= Pool) into.Add(spot);
            }
        }

        /// <summary>Лужи вокруг места уходят за столько секунд. Для вопроса «мокро ли» их нет сразу.</summary>
        public void DrinkUp(Vector3 at, float radius, float seconds)
        {
            Settle?.Invoke();
            going.Add(new Drink { At = new Vector2(at.x, at.z), Radius = radius, Left = Mathf.Max(seconds, 0.01f), Time = Mathf.Max(seconds, 0.01f), Seed = UnityEngine.Random.value });
            float cell = side / Coarse;
            int reach = Mathf.CeilToInt(radius / cell);
            for (int z = -reach; z <= reach; z++)
            for (int x = -reach; x <= reach; x++)
                if (x * x + z * z <= reach * reach) coarse[BloodLayJob.Index(math.frac(new float2(at.x + x * cell, at.z + z * cell) / side))] = 0f;
            for (int i = growing.Length - 1; i >= 0; i--) // ещё не натёкшие тоже
                if (math.distancesq(growing[i].at.xz, new float2(at.x, at.z)) < radius * radius) growing.RemoveAtSwapBack(i);
        }

        /// <summary>Слои этого кадра для всех уходящих луж.</summary>
        private void Sip(float dt)
        {
            drinks.Clear();
            for (int i = going.Count - 1; i >= 0; i--)
            {
                Drink drink = going[i];
                float step = Mathf.Min(dt, drink.Left);
                drink.Left -= step;
                // Море бывает в десятки раз глубже лужи, поэтому к концу остаётся тысячная доля.
                float keep = Mathf.Exp(-6.9f * step / drink.Time), half = drink.Radius / 0.77f / side; // 0,77 — где в шейдере середина рваного края
                float2 place = math.frac(new float2(drink.At.x, drink.At.y) / side);
                int dx = place.x < half ? 1 : place.x > 1f - half ? -1 : 0, dy = place.y < half ? 1 : place.y > 1f - half ? -1 : 0;
                for (int k = 0; k < 4; k++)
                {
                    bool right = (k & 1) != 0, up = (k & 2) != 0;
                    if (right && dx == 0 || up && dy == 0 || drinks.Count >= MaxDrinks) continue;
                    drinks.Add(new Stamp
                    {
                        place = new Vector4(place.x + (right ? dx : 0), place.y + (up ? dy : 0), 0f, 0f), size = new Vector4(half, half, keep, 0f), seed = new Vector4(drink.Seed, 0f, 0f, 0f),
                    });
                }
                if (drink.Left <= 0f) going.RemoveAt(i);
                else going[i] = drink;
            }
        }

        /// <summary>Карта едет за героиней рывками по 1/8 стороны. Куски, которые ушли с одного края, чистыми появляются на другом.</summary>
        public void Follow(Vector3 at, bool force = false)
        {
            float step = side / Cells;
            var now = new Vector2Int(Mathf.RoundToInt(at.x / step), Mathf.RoundToInt(at.z / step));
            // Наклейка высотой 40 м: мелкие подскоки героини её не касаются.
            if (force || now != centre || Mathf.Abs(at.y - shownAt) > 2f)
            {
                shownAt = at.y;
                host.transform.position = new Vector3(now.x * step, at.y, now.y * step);
            }
            if (!force && now == centre) return;
            centre = now;
            for (int y = -Cells / 2; y < Cells / 2; y++)
            for (int x = -Cells / 2; x < Cells / 2; x++)
            {
                var cell = new Vector2Int(now.x + x, now.y + y);
                int i = Mod(cell.x), j = Mod(cell.y), index = j * Cells + i;
                if (owner[index] == cell && !force) continue;
                owner[index] = cell;
                wipes.Add(new Stamp
                {
                    place = new Vector4((i + 0.5f) / Cells, (j + 0.5f) / Cells, 0f, -1f),
                    size = new Vector4(0.5f / Cells, 0.5f / Cells, 0f, 0f),
                });
                const int n = Coarse / Cells;
                for (int b = 0; b < n; b++)
                for (int a = 0; a < n; a++) coarse[(j * n + b) * Coarse + i * n + a] = 0f;
            }
        }

        private static int Mod(int a) => ((a % Cells) + Cells) % Cells;

        /// <summary>Готовит слои этого кадра в фоне. Когда закончит, зовём Paint.</summary>
        internal JobHandle Lay(float dt, JobHandle after) => new BloodLayJob
        {
            fresh = fresh, growing = growing, stamps = stamps, coarse = coarse, middle = new float2(centre.x, centre.y) * (side / Cells), side = side, height = baseHeight, dt = dt, max = MaxStamps - Cells * Cells - MaxDrinks,
        }.Schedule(after);

        public void Paint(float dt)
        {
            bool dries = false;
            if (book.dry > 0f)
            {
                dryClock += dt;
                dries = dryClock > 0.25f;
            }
            Sip(dt);
            if (stamps.Length == 0 && wipes.Count == 0 && drinks.Count == 0 && !dries) return;

            if (stamps.Length > 0 && !projector.enabled) projector.enabled = true;
            int wiped = Mathf.Min(wipes.Count, Cells * Cells), first = wiped + drinks.Count, total = first + stamps.Length;
            if (wiped > 0) buffer.SetData(wipes, 0, 0, wiped);
            if (first > wiped) buffer.SetData(drinks, 0, wiped, drinks.Count);
            if (total > first) buffer.SetData(stamps.AsArray(), 0, first, stamps.Length);
            commands.Clear();
            commands.SetRenderTarget(map);
            commands.SetGlobalBuffer(StampsId, buffer);
            commands.SetGlobalFloat(FirstId, 0f);
            if (wiped > 0) commands.DrawProcedural(Matrix4x4.identity, stampMaterial, 1, MeshTopology.Triangles, wiped * 6);
            if (first > wiped)
            {
                commands.SetGlobalFloat(FirstId, wiped);
                commands.DrawProcedural(Matrix4x4.identity, stampMaterial, 3, MeshTopology.Triangles, (first - wiped) * 6);
            }
            if (dries)
            {
                float keep = Mathf.Pow(0.5f, dryClock / book.dry);
                commands.SetGlobalFloat(KeepId, keep);
                commands.DrawProcedural(Matrix4x4.identity, stampMaterial, 2, MeshTopology.Triangles, 6);
                for (int i = 0; i < coarse.Length; i++) coarse[i] *= keep;
                dryClock = 0f;
            }
            if (total > first)
            {
                commands.SetGlobalFloat(FirstId, first);
                commands.DrawProcedural(Matrix4x4.identity, stampMaterial, 0, MeshTopology.Triangles, (total - first) * 6);
            }
            Graphics.ExecuteCommandBuffer(commands);
            stamps.Clear();
            wipes.Clear();
        }

        /// <summary>Цвета и карта для наклейки. Зовём каждый кадр, чтобы ручки в книге работали на ходу.</summary>
        public void Dress()
        {
            groundMaterial.SetTexture(MapId, map);
            groundMaterial.SetVector(MapInfoId, new Vector4(1f / side, 1f / map.width, baseHeight, book.drip));
            Color c = book.color.linear;
            groundMaterial.SetVector("_Color", new Vector4(c.r, c.g, c.b, book.wet));
        }
    }
}
