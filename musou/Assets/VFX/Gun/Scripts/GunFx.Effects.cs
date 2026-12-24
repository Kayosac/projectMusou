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
        private static readonly int ShockId = Shader.PropertyToID("_Shock");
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
            public float ripe = -1f, beat;      // жар: каждый кадр заново, beat — фаза мигания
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
            instance.system.Sim.Struck(to, 1f);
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

        /// <summary>Тело раскаляется изнутри, ripe от 0 до 1. Звать каждый кадр.</summary>
        public static void Fuse(EnemyBody enemy, float ripe)
        {
            if (instance == null || enemy == null) return;
            Body body = instance.Know(enemy);
            body.ripe = Mathf.Clamp01(ripe);
        }

        /// <summary>Тело рвануло. way — куда летело.</summary>
        public static void Burst(Vector3 chest, Vector3 floor, float radius, Vector3 way)
        {
            if (instance != null) instance.system.Sim.Burst(chest, floor, radius, way, instance.system.Lit(chest));
        }

        // ───────── Кадр ─────────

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
                float volt = 0f, heat = 0f, white = 0f;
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
                    white = Mathf.InverseLerp(0.86f, 1f, ripe);
                    Transform chest = body.limbs[1] != null ? body.limbs[1] : enemy.transform;
                    system.Sim.Fuse(chest.position, ripe, pulse, dt);
                }
                else body.beat = 0f;
                body.ripe = -1f;
                bool lit = volt > 0f || heat > 0f;
                if (lit || body.shown) Paint(body, new Vector4(volt, heat, white, Mathf.Floor(clock * 16f)), lit);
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

        private void Paint(Body body, Vector4 shock, bool on)
        {
            paint ??= new MaterialPropertyBlock();
            paint.SetVector(ShockId, shock);
            foreach (Renderer skin in body.skins)
                if (skin != null) skin.SetPropertyBlock(on ? paint : null);
            body.shown = on;
        }
    }
}
