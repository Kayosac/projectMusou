using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou
{
    /// <summary>
    /// Свет вылазки: стена вокруг испытания, волна в конце, лучи над местами, ворота выхода и короткий луч над полным источником тока.
    /// Синий — испытание, тот же цвет, что у уровней; белый — выход; голубой, как молния, — ток.
    /// Стена и есть шкала: заполненная часть круга поднимается и горит, пустая лежит низкой каймой. Рисунок в RunLight.shader.
    /// </summary>
    public sealed class RunLights : IDisposable
    {
        public static readonly Color Trial = new Color(0.13f, 0.36f, 0.95f), Exit = Color.white, Current = new Color(0.45f, 0.68f, 1f);

        private const float Glow = 2.2f, ExitGlow = 3f;              // во сколько раз ярче белого листа под этим небом
        private const float Tall = 2.8f, Low = 0.55f, Buried = 1.2f; // стена: высота заполненной части и пустой, и сколько уходит под землю, м
        private const float BeamTall = 90f, BeamWide = 0.55f;        // м, половина ширины
        private const float SourceTall = 16f, SourceWide = 0.4f;     // луч над источником: короче и тоньше, чтобы не путать с испытанием, м
        private const float Sink = 0.45f;                            // за столько уходит в землю стена пройденного, с
        private const int WallPoints = 192 * 6;

        private static readonly int AtId = Shader.PropertyToID("_RunAt"), SideId = Shader.PropertyToID("_RunSide"), UpId = Shader.PropertyToID("_RunUp"), AheadId = Shader.PropertyToID("_RunAhead");
        private static readonly int ColorId = Shader.PropertyToID("_RunColor"), FillId = Shader.PropertyToID("_RunFill");

        private readonly Material material;
        private readonly List<MaterialPropertyBlock> blocks = new List<MaterialPropertyBlock>();
        private readonly Dictionary<ShoreTrial, float> gone = new Dictionary<ShoreTrial, float>(), beams = new Dictionary<ShoreTrial, float>();
        private Light sun;
        private float gateBeam;
        private Vector4 day;
        private int used, sunCheck;

        public RunLights()
        {
            var shader = Resources.Load<Shader>("RunLight");
            if (shader != null) material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            else Debug.LogWarning("[Run] Нет шейдера Assets/Levels/Shore/Resources/RunLight.shader");
        }

        public void Dispose() => CoreUtils.Destroy(material);

        /// <summary>Звать раз в кадр, раньше остального.</summary>
        public void Begin()
        {
            used = 0;
            if ((sun == null || !sun.isActiveAndEnabled) && --sunCheck <= 0)
            {
                sunCheck = 120;
                sun = RenderSettings.sun;
                foreach (Light light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (sun == null && light.type == LightType.Directional && light.isActiveAndEnabled) sun = light;
            }
            day = DayLight.Beam(sun) + DayLight.Sky();
        }

        public void Circle(ShoreTrial trial, bool inside, float dt)
        {
            gone.TryGetValue(trial, out float sunk);
            if (trial.IsOver) gone[trial] = sunk = Mathf.Min(sunk + dt / Sink, 1f);
            if (sunk < 1f)
            {
                float flash = trial is HoldTrial hold ? hold.Flash : 0f, stands = (1f - sunk) * (1f - sunk);
                Wall(trial.Home, trial.At, trial.Radius, trial.Share, Tall * stands, Low * stands, 0.42f, flash, Trial, 1f);
            }
            // Луч нужен, чтобы найти место. Внутри он только мешает.
            if (!beams.TryGetValue(trial, out float shown)) shown = 1f;
            beams[trial] = shown = Mathf.MoveTowards(shown, trial.IsOver || inside ? 0f : 1f, dt / 0.4f);
            if (shown > 0f) Beam(trial.Home, trial.At, Trial, Glow, 0.8f * shown);
        }

        public void Wave(Transform home, Vector3 at, float front, float reach)
        {
            float left = 1f - Mathf.Clamp01(front / Mathf.Max(reach, 0.1f));
            Wall(home, at, front, 1f, Mathf.Lerp(0.8f, 3.6f, left), 0f, 0f, 1f, Trial, Mathf.Clamp01(left * 2.2f));
        }

        /// <summary>Полный источник тока. Пустой света не даёт.</summary>
        public void Source(RunSources.Source source) => Beam(source.Home, source.Home.InverseTransformPoint(source.Heart), Current, ExitGlow, 0.75f, SourceTall, SourceWide);

        /// <param name="age">Сколько секунд назад ворота открылись.</param>
        /// <param name="seen">Игрок их уже нашёл: над ними встаёт луч.</param>
        public void Gate(Transform vault, float age, bool seen, float dt)
        {
            gateBeam = seen ? Mathf.MoveTowards(gateBeam, 1f, dt / 0.7f) : 0f;
            float open = 1f - Mathf.Pow(1f - Mathf.Clamp01(age / 0.7f), 3f);
            Vector3 up = vault.up;
            MaterialPropertyBlock block = Block();
            Vector3 at = vault.TransformPoint(ShoreRun.Gate);
            block.SetVector(AtId, With(at, 2f));
            block.SetVector(SideId, With(vault.right, ShoreRun.GateSize.x * 0.5f * open));
            block.SetVector(UpId, With(up, ShoreRun.GateSize.y));
            block.SetVector(AheadId, With(vault.forward, 0f));
            block.SetVector(ColorId, Lit(Exit, ExitGlow, 1f));
            block.SetVector(FillId, Vector4.zero);
            Draw(block, at, 8f, 6);
            // Луч ставим над крышей: сам он сквозь корпус не виден.
            if (gateBeam > 0f) Beam(vault, new Vector3(ShoreRun.Gate.x, 0f, ShoreRun.Gate.z - 1.2f), Exit, ExitGlow, 0.9f * gateBeam);
        }

        private void Wall(Transform home, Vector3 at, float radius, float share, float tall, float low, float pale, float flash, Color color, float dense)
        {
            MaterialPropertyBlock block = Block();
            Vector3 middle = home.TransformPoint(at);
            block.SetVector(AtId, With(middle, 0f));
            block.SetVector(SideId, With(home.right, radius));
            block.SetVector(UpId, With(home.up, Mathf.Max(tall, 0.05f)));
            block.SetVector(AheadId, With(home.forward, Buried));
            block.SetVector(ColorId, Lit(color, Glow, dense));
            block.SetVector(FillId, new Vector4(share, low, flash, pale));
            Draw(block, middle, radius + 6f, WallPoints);
        }

        private void Beam(Transform home, Vector3 at, Color color, float glow, float dense, float tall = BeamTall, float wide = BeamWide)
        {
            MaterialPropertyBlock block = Block();
            Vector3 foot = home.TransformPoint(at);
            block.SetVector(AtId, With(foot, 1f));
            block.SetVector(SideId, With(home.right, wide));
            block.SetVector(UpId, With(home.up, tall));
            block.SetVector(AheadId, With(home.forward, 0f));
            block.SetVector(ColorId, Lit(color, glow, dense));
            block.SetVector(FillId, Vector4.zero);
            Draw(block, foot + home.up * (tall * 0.5f), tall * 0.5f + 4f, 6);
        }

        private Vector4 Lit(Color color, float glow, float dense)
        {
            Color c = color.linear;
            return new Vector4(c.r * day.x * glow, c.g * day.y * glow, c.b * day.z * glow, dense);
        }

        private static Vector4 With(Vector3 v, float w) => new Vector4(v.x, v.y, v.z, w);

        private MaterialPropertyBlock Block()
        {
            if (used == blocks.Count) blocks.Add(new MaterialPropertyBlock());
            return blocks[used++];
        }

        private void Draw(MaterialPropertyBlock block, Vector3 middle, float reach, int points)
        {
            if (material == null) return;
            var set = new RenderParams(material) { matProps = block, worldBounds = new Bounds(middle, Vector3.one * (reach * 2f)), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderPrimitives(set, MeshTopology.Triangles, points, 1);
        }
    }
}
