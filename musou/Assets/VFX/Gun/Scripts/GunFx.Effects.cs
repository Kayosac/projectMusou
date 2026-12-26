using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Вид молнии и бомбы. Разряды и взрыв рисует тот же огонь, а ток по телу и жар изнутри рисует шейдер врага (_Shock в EnemyFlesh.hlsl).
    /// Зовут их Lightning и Bomb. Живут во времени мира.
    /// </summary>
    public sealed partial class GunFx
    {
        private static readonly int ShockId = Shader.PropertyToID("_Shock"), PuffId = Shader.PropertyToID("_Puff");
        private static readonly HumanBodyBones[] Limbs =
        {
            HumanBodyBones.Head, HumanBodyBones.Chest, HumanBodyBones.LeftHand, HumanBodyBones.RightHand, HumanBodyBones.Hips, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot
        };

        /// <summary>Тело, на котором сейчас что-то видно. Враги ходят по кругу из запаса, поэтому кости и рендеры ищем один раз.</summary>
        private sealed class Body
        {
            public Renderer[] skins;
            public readonly Transform[] limbs = new Transform[Limbs.Length];
            public float left, total, crawl;    // ток
            public float ripe = -1f, beat, bloat;      // жар: каждый кадр заново, beat — фаза мигания
            public float pulled;                // тащит воронка
            public float burnt = -1f;           // обгорает: 0…1 чернота ползёт по телу, дальше тлеет
            public float picture;
            public float cold, turn;            // мороз и мятеж, 0…1
            public Vector4 spell;
            public bool shown;
        }

        private readonly Dictionary<EnemyBody, Body> known = new Dictionary<EnemyBody, Body>();
        private readonly List<EnemyBody> busy = new List<EnemyBody>();
        private MaterialPropertyBlock paint;

        // ───────── Снаружи ─────────

        /// <summary>Кончик клинка. Катаны в руке нет — грудь героини.</summary>
        public static Vector3 Blade
        {
            get
            {
                if (instance == null || instance.combat == null) return Vector3.zero;
                PlayerWeapons arms = instance.weapons;
                return arms != null && arms.Sword != null && !arms.SwordAway ? arms.Sword.position + arms.Sword.forward * 0.9f : instance.combat.transform.position + Vector3.up * 1.2f;
            }
        }

        /// <summary>Кончик ствола.</summary>
        public static Vector3 Barrel => instance != null && instance.weapons != null && instance.weapons.Gun != null ? instance.weapons.Gun.position + instance.weapons.Gun.rotation * PlayerCombat.Muzzle : Blade;

        /// <summary>Молния скачет из точки в точку.</summary>
        public static void Hop(Vector3 from, Vector3 to, float thick, float rise)
        {
            if (instance == null) return;
            instance.system.Sim.Hop(from, to, thick, rise);
            instance.system.Sim.Struck(to, Close(to, 0.4f));
        }

        /// <summary>Разряд по земле.</summary>
        public static void Discharge(Vector3 floor, float radius, int arms, float thick)
        {
            if (instance != null) instance.system.Sim.Discharge(floor, radius, arms, thick);
        }

        /// <summary>По телу seconds секунд бежит ток.</summary>
        public static void Shock(EnemyBody enemy, float seconds)
        {
            if (instance == null || enemy == null) return;
            Body body = instance.Know(enemy);
            body.left = body.total = Mathf.Max(seconds, 0.05f);
            body.crawl = 0f;
        }

        /// <summary>Тело раскаляется изнутри и пухнет, ripe от 0 до 1, bloat насколько сильно. Звать каждый кадр.</summary>
        public static void Fuse(EnemyBody enemy, float ripe, float bloat)
        {
            if (instance == null || enemy == null) return;
            Body body = instance.Know(enemy);
            body.ripe = Mathf.Clamp01(ripe);
            body.bloat = bloat;
        }

        /// <summary>Воронка тащит это тело: с него срывает пыль и уносит в ядро. Звать каждый кадр, пока пыль успевает долететь.</summary>
        public static void Tow(EnemyBody enemy, Vector3 chest, Vector3 core, bool sheds)
        {
            if (instance == null || enemy == null) return;
            instance.Know(enemy).pulled = 0.12f;
            if (sheds) instance.tows.Add((chest, core));
        }

        /// <summary>Воронка: throat — где её горло, core — радиус ядра в нём, wide и tall — раструб, dust — сколько в ней пыли, seconds — сколько тянет.</summary>
        public static void Well(Vector3 throat, float core, float wide, float tall, int dust, float seconds)
        {
            if (instance == null) return;
            float near = Close(throat, 0.55f);
            instance.system.Sim.Well(throat, core * near, wide * near, tall * near, dust, seconds);
        }

        /// <summary>Ядро схлопнулось.</summary>
        public static void Snap(Vector3 at, float size)
        {
            if (instance != null) instance.system.Sim.Snap(at, size * Close(at, 0.5f));
        }

        /// <summary>
        /// Враг вспыхнул: горит seconds секунд, обугливается и чёрным падает. from — от кого перекинулось, пусто — загорелся сам.
        /// bright — со светом и заревом. Когда горят десятки, хватает нескольких таких: иначе всё тонет в зареве.
        /// </summary>
        public static void Inflame(EnemyBody enemy, float seconds, bool bright, Vector3? from)
        {
            if (instance == null || enemy == null) return;
            instance.Light(enemy.transform, seconds, bright);
            instance.Know(enemy).burnt = 0f;
            Vector3 chest = enemy.transform.position + Vector3.up * (1.2f * enemy.transform.localScale.y);
            if (from.HasValue) instance.system.Sim.Leap(from.Value, chest);
            else instance.system.Sim.Kindle(chest, 0.45f * Close(chest, 0.5f));
        }

        /// <summary>Пламя на земле. Звать каждый кадр.</summary>
        public static void Blaze(Vector3 at, float height, float seed, bool bright)
        {
            if (instance != null) instance.blazes.Add((at, height, seed, bright));
        }

        /// <summary>Тело рвануло. way — куда летело.</summary>
        public static void Burst(Vector3 chest, Vector3 floor, float radius, Vector3 way)
        {
            if (instance != null) instance.system.Sim.Burst(chest, floor, radius * Close(chest, 0.5f), way, instance.system.Lit(chest));
        }

        /// <summary>У самой камеры всё мельче, до least: иначе один взрыв закрывает весь экран.</summary>
        private static float Close(Vector3 at, float least)
        {
            Camera eye = Camera.main;
            return eye == null ? 1f : Mathf.Lerp(least, 1f, Mathf.InverseLerp(2.5f, 8f, Vector3.Distance(eye.transform.position, at)));
        }

        // ───────── Кадр ─────────

        private readonly List<(Vector3 from, Vector3 to)> tows = new List<(Vector3, Vector3)>();
        private readonly List<(Vector3 at, float height, float seed, bool bright)> blazes = new List<(Vector3, float, float, bool)>();

        /// <summary>То, что эффекты попросили нарисовать на этот кадр. На паузе они молчат, и прежнее остаётся.</summary>
        private void Blazes(float dt)
        {
            GunSim sim = system.Sim;
            float often = dt * Mathf.Min(16f, 300f / Mathf.Max(tows.Count, 1)); // тел много — с каждого меньше
            foreach ((Vector3 from, Vector3 to) in tows)
                if (Random.value < often) sim.Draw(from + Vector3.up * 0.45f + Random.insideUnitSphere * 0.35f, to, Random.Range(0.2f, 0.3f), 0f, true); // с плеч и голов: ниже закрывают соседи
            foreach ((Vector3 at, float height, float seed, bool bright) in blazes)
            {
                sim.Torch(at, Vector3.zero, height * Close(at, 0.6f), clock, seed, 0.3f);
                if (bright) sim.Hold(at + Vector3.up * (height * 0.6f), 0.7f * (0.8f + 0.2f * Mathf.Sin(clock * 31f + seed * 20f)), 6f, 0);
                if (Random.value < dt * 5f) sim.Cinder(at + Vector3.up * (height * 0.5f), Vector3.zero);
            }
            if (dt <= 0f) return;
            tows.Clear();
            blazes.Clear();
        }

        /// <summary>Толпа прячет того, кто закрыл героиню от камеры, и оставляет от него тень. Огню на пустом месте гореть нельзя.</summary>
        private bool Hidden(EnemyBody enemy)
        {
            if (!known.TryGetValue(enemy, out Body body)) return false;
            foreach (SkinnedMeshRenderer skin in body.skins)
                if (skin != null && skin.enabled && skin.gameObject.activeInHierarchy && skin.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) return false;
            return body.skins.Length > 0;
        }

        private Body Know(EnemyBody enemy)
        {
            if (!known.TryGetValue(enemy, out Body body))
            {
                known[enemy] = body = new Body { skins = enemy.GetComponentsInChildren<SkinnedMeshRenderer>(true) };
                var bones = enemy.GetComponentInChildren<Animator>(true);
                for (int i = 0; i < Limbs.Length; i++) body.limbs[i] = bones != null && bones.isHuman ? bones.GetBoneTransform(Limbs[i]) : enemy.transform;
            }
            if (!busy.Contains(enemy)) busy.Add(enemy);
            return body;
        }

        private void Bodies(float dt)
        {
            for (int i = busy.Count - 1; i >= 0; i--)
            {
                EnemyBody enemy = busy[i];
                if (!known.TryGetValue(enemy, out Body body)) continue;
                bool here = enemy != null && enemy.isActiveAndEnabled && !enemy.IsGone;
                body.left = here ? body.left - dt : 0f;
                body.pulled = here ? body.pulled - dt : 0f;
                if (!here) body.burnt = -1f;
                else if (body.burnt >= 0f) body.burnt += dt / 0.7f;
                float volt = 0f, heat = 0f, white = 0f;
                Vector4 puff = Vector4.zero;
                if (body.left > 0f)
                {
                    volt = Mathf.Clamp01(body.left / (body.total * 0.35f));
                    Crackle(body, dt);
                }
                if (here && body.ripe >= 0f)
                {
                    // Мигает всё чаще, а в последний миг белеет целиком.
                    float ripe = body.ripe, pulse = 0.5f + 0.5f * Mathf.Cos(body.beat);
                    body.beat += dt * Mathf.Lerp(26f, 100f, ripe);
                    heat = (0.25f + 0.75f * ripe) * Mathf.Lerp(0.55f + 0.45f * pulse, 1f, ripe * ripe);
                    white = Mathf.InverseLerp(0.88f, 1f, ripe);
                    puff = new Vector4(ripe, pulse, body.bloat, 0f);
                    Transform chest = body.limbs[1] != null ? body.limbs[1] : enemy.transform;
                    system.Sim.Fuse(chest.position, ripe, pulse, dt);
                }
                else body.beat = 0f;
                body.ripe = -1f;
                if (body.pulled > 0f && volt <= 0f) volt = -0.22f; // минус значит цвет воронки
                if (body.burnt >= 0f) puff.w = body.burnt + 0.001f;
                Vector4 spell = Spell(enemy, body, here, dt);
                bool spelled = spell != Vector4.zero || (here && (enemy.IsIced || enemy.Rebels)), glows = volt != 0f || heat > 0f || spell != body.spell, lit = glows || spelled || body.burnt >= 0f;
                body.spell = spell;
                float picture = Mathf.Floor(clock * 16f);
                // Обгоревшие лежат долго, а меняются редко: перекрашиваем раз в рисунок.
                bool same = lit && !glows && body.shown && body.picture == picture;
                body.picture = picture;
                if ((lit || body.shown) && !same) Paint(body, new Vector4(volt, heat, white, picture), puff, spell, lit);
                if (!lit) busy.RemoveAt(i);
            }
        }

        private void Crackle(Body body, float dt)
        {
            body.crawl -= dt;
            if (body.crawl > 0f) return;
            body.crawl = 0.05f;
            for (int i = 0; i < 2; i++)
            {
                int from = Random.Range(0, body.limbs.Length), to = (from + Random.Range(1, body.limbs.Length)) % body.limbs.Length;
                if (body.limbs[from] == null || body.limbs[to] == null) continue;
                system.Sim.Crawl(body.limbs[from].position + Random.insideUnitSphere * 0.15f, body.limbs[to].position + Random.insideUnitSphere * 0.15f);
            }
        }

        private void Paint(Body body, Vector4 shock, Vector4 puff, Vector4 spell, bool on)
        {
            paint ??= new MaterialPropertyBlock();
            paint.SetVector(ShockId, shock);
            paint.SetVector(PuffId, puff);
            paint.SetVector(SpellId, spell);
            foreach (Renderer skin in body.skins)
                if (skin != null) skin.SetPropertyBlock(on ? paint : null);
            body.shown = on;
        }
    }
}
