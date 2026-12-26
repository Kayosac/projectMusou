using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Musou
{
    /// <summary>Чем светится кнопка, на которой стоит эффект.</summary>
    [Flags]
    public enum UseGlow { None = 0, Volt = 1, Heat = 2, Fire = 4, Wind = 8, Cold = 16, Riot = 32, Steel = 64 }

    /// <summary>
    /// Кнопка нажата, и по героине видно, что на ней стоит: ток, жар, огонь, ветер, мороз, мятеж или сталь на клинке, на пистолете, на ней самой в перекате и прыжке.
    /// Горит при каждом нажатии, задела она кого-то или нет. Что чем светится, говорит сам эффект (Effect.Glow).
    /// Живёт во времени героини.
    /// </summary>
    public sealed partial class GunFx
    {
        private const float Tick = 0.035f;                         // раз во столько секунд новые разряды
        private const float Guard = 0.14f, Point = 0.98f;          // где на катане гарда и кончик, м
        private const float BladeTail = 0.12f, GunTail = 0.24f, BodyTail = 0.2f; // сколько ещё светится после

        private static readonly HumanBodyBones[] Joints =
        {
            HumanBodyBones.Head, HumanBodyBones.Chest, HumanBodyBones.Hips, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm,
            HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot
        };

        private readonly UseGlow[] glows = new UseGlow[4];
        private Transform[] joints;
        private PlayerUpgrades build;
        private PlayerDash dash;
        private PlayerController mover;
        private int first, second;
        private float beat, bladeLeft, gunLeft, bodyLeft;
        private bool strobe, fired, dashed, sprung, nailed, tipped;
        private UseGlow bodyGlow;
        private Vector3 tipOld, bodyOld, tipLast;
        private Vector3[] jointsLast;
        private Vector3? landing;

        private void Listen(PlayerController player)
        {
            mover = player;
            build = player.GetComponent<PlayerUpgrades>();
            dash = player.GetComponent<PlayerDash>();
            joints = Array.ConvertAll(Joints, bone => animator != null && animator.isHuman ? animator.GetBoneTransform(bone) : null);
            joints = Array.FindAll(joints, bone => bone != null);
            jointsLast = Array.ConvertAll(joints, bone => bone.position);
            mover.Landed += OnLanded;
            if (combat != null) combat.Fired += OnFired;
            if (dash != null) dash.Dashed += OnDashed;
        }

        private void Forsake()
        {
            if (mover != null) mover.Landed -= OnLanded;
            if (combat != null) combat.Fired -= OnFired;
            if (dash != null) dash.Dashed -= OnDashed;
        }

        // Кости встанут на свои места только к LateUpdate, поэтому здесь только запоминаем.
        private void OnFired(EnemyBody enemy, Vector3 end) => fired = true;
        private void OnDashed() => dashed = true;
        private void OnLanded(Vector3 at) => landing = at;

        private void Uses(float dt)
        {
            if (build == null || combat == null || dt <= 0f) return;
            Array.Clear(glows, 0, glows.Length);
            foreach (PlayerUpgrades.Upgrade upgrade in build.All)
                if (upgrade.Level > 0) glows[(int)upgrade.Key] |= upgrade.Effect.Glow;

            beat -= dt;
            strobe = beat <= 0f;
            if (strobe) beat = Tick;
            UseBlade(glows[(int)PressKey.Attack], dt);
            UseGun(glows[(int)PressKey.Shot], dt);
            UseBody(glows[(int)PressKey.Dash], glows[(int)PressKey.Jump], dt);
            fired = dashed = false;
            landing = null;
        }

        // ───────── ЛКМ: клинок ─────────

        private void UseBlade(UseGlow glow, float dt)
        {
            Transform sword = weapons != null ? weapons.Sword : null;
            bool cuts = glow != UseGlow.None && sword != null && combat.IsCutting;
            bladeLeft = cuts ? BladeTail : bladeLeft - dt;
            if (glow == UseGlow.None || sword == null || bladeLeft <= 0f)
            {
                tipped = false;
                return;
            }
            Vector3 guard = sword.position + sword.forward * Guard, end = sword.position + sword.forward * Point, middle = (guard + end) * 0.5f;
            float power = Mathf.Clamp01(bladeLeft / BladeTail);
            GunSim sim = system.Sim;
            if (!tipped) tipOld = tipLast = end;
            Vector3 rush = Vector3.ClampMagnitude((end - tipLast) / dt, 16f);
            tipLast = end;
            Vector3 sweep = end - tipOld;
            bool swings = cuts && tipped && sweep.sqrMagnitude > 0.04f && sweep.sqrMagnitude < 16f;
            if ((glow & UseGlow.Heat) != 0)
            {
                sim.Tone = GunSim.Amber;
                sim.Rod(guard, end, 0.05f, power);
                if (strobe)
                    for (int i = 0; i < (swings ? 4 : 1); i++) sim.Shed(Vector3.Lerp(guard, end, Random.Range(0.3f, 1f)), swings ? sweep.normalized : Vector3.up, swings ? 7f : 2f);
                sim.Tone = 0;
            }
            if ((glow & UseGlow.Volt) != 0 && strobe)
            {
                // За остриём остаётся ломаный след.
                if (swings) sim.Cling(tipOld, end, 0.05f, 0.14f);
                sim.Prick(end, 2, 5f);
            }
            if ((glow & UseGlow.Volt) != 0)
            {
                sim.Wrap(guard, end, 0.045f * power, 0.31f, clock, 0.5f);
                sim.Wrap(end, guard, 0.022f * power, 0.77f, clock, 0.5f);
            }
            if ((glow & UseGlow.Fire) != 0)
            {
                // Клинок горит по всей длине, пламя сносит назад по взмаху.
                for (int i = 0; i < 4; i++)
                {
                    float u = 0.22f + 0.25f * i;
                    sim.Torch(Vector3.Lerp(guard, end, u), rush * u, (0.30f + 0.10f * i) * power, clock, 0.17f + 0.23f * i, 0.4f);
                }
                if (strobe) sim.Cinder(Vector3.Lerp(guard, end, Random.value), rush * 0.3f);
            }
            if ((glow & UseGlow.Wind) != 0)
            {
                sim.Rod(guard, end, 0.045f, power, GunSim.Void);
                if (strobe) sim.Gather(end, 0.7f, -0.5f, 0.5f, 4, 0.2f, false);
            }
            if ((glow & (UseGlow.Cold | UseGlow.Riot | UseGlow.Steel)) != 0)
            {
                sim.Rod(guard, end, 0.05f, power, ToneOf(glow));
                if (strobe)
                    for (int i = 0; i < (swings ? 3 : 1); i++)
                    {
                        Vector3 at = Vector3.Lerp(guard, end, Random.Range(0.3f, 1f));
                        sim.Fleck(at, swings ? sweep.normalized : Vector3.up, swings ? 7f : 2f, ToneOf(glow));
                    }
            }
            sim.Hold(middle, 0.7f * power, 5f, ToneOf(glow));
            if (strobe || !tipped) tipOld = end;
            tipped = true;
        }

        // ───────── ПКМ: пистолет ─────────

        /// <summary>
        /// Какого цвета выстрел. По ПКМ с одной молнией или одной воронкой он их цвета целиком, с бомбой янтарный, с огнём обычный.
        /// Выстрелы ног это ЛКМ, роботы стреляют из своего.
        /// </summary>
        private int ToneOf(Shot shot)
        {
            if (weapons == null || shot.gun != weapons.Gun || shot.strike == null) return 0;
            return shot.strike.StartsWith("Gun_") || shot.strike.EndsWith("_Shot") || shot.strike == "Air_Rain" ? ToneOf(glows[(int)PressKey.Shot]) : 0;
        }

        /// <summary>Цвет света: огонь главнее молнии, молния главнее ветра.</summary>
        private static int ToneOf(UseGlow glow) => (glow & UseGlow.Fire) != 0 ? 0 : (glow & UseGlow.Heat) != 0 ? GunSim.Amber : (glow & UseGlow.Volt) != 0 ? GunSim.Volt : (glow & UseGlow.Wind) != 0 ? GunSim.Void : (glow & UseGlow.Cold) != 0 ? GunSim.Frost : (glow & UseGlow.Riot) != 0 ? GunSim.Riot : (glow & UseGlow.Steel) != 0 ? GunSim.Steel : 0;

        private void UseGun(UseGlow glow, float dt)
        {
            Transform gun = weapons != null ? weapons.Gun : null;
            gunLeft -= dt;
            if (glow == UseGlow.None || gun == null) return;
            GunSim sim = system.Sim;
            bool volt = (glow & UseGlow.Volt) != 0, heat = (glow & UseGlow.Heat) != 0, aims = combat.IsAiming;
            Vector3 back = gun.position - gun.forward * 0.08f;
            if (fired)
            {
                gunLeft = GunTail;
                if ((glow & UseGlow.Fire) != 0)
                    for (int i = 0; i < 3; i++) sim.Lick(tip, gun.forward + Random.insideUnitSphere * 0.35f, 0.6f);
                if ((glow & UseGlow.Wind) != 0)
                {
                    // Дуло тянет воздух в себя.
                    sim.Gather(tip + gun.forward * 0.06f, 0.8f, -0.5f, 0.5f, 16, 0.2f, false);
                }
                if ((glow & (UseGlow.Cold | UseGlow.Riot | UseGlow.Steel)) != 0)
                    for (int i = 0; i < 9; i++) sim.Fleck(tip, gun.forward, 9f, ToneOf(glow));
                if (volt)
                {
                    sim.Struck(tip, 0.9f);
                    sim.Prick(tip, 5, 9f);
                }
                if (heat)
                {
                    sim.Tone = GunSim.Amber;
                    for (int i = 0; i < 9; i++) sim.Shed(tip, gun.forward, 9f);
                    sim.Tone = 0;
                }
            }
            float power = Mathf.Clamp01(gunLeft / GunTail);
            if (aims) power = Mathf.Max(power, 0.45f); // пока целится, копится
            if (power <= 0f) return;
            if (heat)
            {
                sim.Tone = GunSim.Amber;
                sim.Rod(back, tip, 0.045f, power);
                if (strobe && Random.value < power) sim.Shed(Vector3.Lerp(back, tip, Random.value), Vector3.up, 1.5f);
                sim.Tone = 0;
            }
            if (volt)
            {
                Vector3 off = gun.up * 0.03f;
                sim.Wrap(back + off, tip - off, 0.03f * power, 0.43f, clock, 0.4f);
                sim.Wrap(tip + off, back - off, 0.018f * power, 0.68f, clock + 0.03f, 0.4f);
                if (gunLeft > 0f && joints.Length > 4) sim.Wrap(tip, joints[4].position, 0.022f * power, 0.19f, clock, 0.4f);
            }
            if ((glow & UseGlow.Fire) != 0) sim.Torch(tip, Vector3.ClampMagnitude((tip - tipWas) / dt, 14f), 0.34f * power, clock, 0.61f, 0.4f);
            if ((glow & UseGlow.Wind) != 0)
            {
                sim.Rod(back, tip, 0.035f, power, GunSim.Void);
                if (strobe) sim.Gather(tip, 0.5f, -0.3f, 0.3f, 2, 0.18f, false);
            }
            if ((glow & (UseGlow.Cold | UseGlow.Riot | UseGlow.Steel)) != 0) sim.Rod(back, tip, 0.04f, power, ToneOf(glow));
            sim.Hold(tip, 0.6f * power, 4f, ToneOf(glow));
        }

        // ───────── Shift и Пробел: она сама ─────────

        private void UseBody(UseGlow roll, UseGlow jump, float dt)
        {
            GunSim sim = system.Sim;
            Vector3 feet = mover.transform.position, hips = feet + Vector3.up * 0.9f;
            bodyLeft -= dt;
            if (dashed && roll != UseGlow.None)
            {
                Ground(roll, feet, 1.2f, 5);
                Charge(roll);
            }
            if (roll != UseGlow.None && ((dash != null && dash.IsDashing) || combat.IsNailing)) Charge(roll);
            bool lands = combat.StrikeName == "Air_Nail_Land";
            if (lands && !nailed && roll != UseGlow.None) Ground(roll & ~(UseGlow.Volt | UseGlow.Wind | UseGlow.Cold), feet, 2.4f, 0); // ток, ветер и мороз сюда же приносят сами эффекты
            nailed = lands;

            if (mover.IsJumping && !sprung && jump != UseGlow.None)
            {
                Ground(jump, feet, 0.9f, 4);
                Charge(jump);
            }
            sprung = mover.IsJumping;
            if (sprung && mover.VerticalSpeed < -7f && jump != UseGlow.None) Charge(jump); // летит вниз и уже заряжена
            if (landing.HasValue && jump != UseGlow.None)
            {
                if ((jump & UseGlow.Volt) != 0) sim.Rim(landing.Value, 1.9f, 0.05f);
                Ground(jump & ~(UseGlow.Volt | UseGlow.Wind | UseGlow.Cold), landing.Value, 2.4f, 0);
                Charge(jump);
            }

            if (bodyLeft <= 0f || joints.Length < 2)
            {
                Remember();
                return;
            }
            float power = Mathf.Clamp01(bodyLeft / BodyTail);
            Vector3 gone = hips - bodyOld;
            bool runs = gone.sqrMagnitude > 0.02f && gone.sqrMagnitude < 9f;
            if (strobe)
            {
                first = Random.Range(0, joints.Length);
                second = (first + Random.Range(1, joints.Length)) % joints.Length;
                Transform one = joints[first];
                Vector3 back = runs ? -gone.normalized : Vector3.up;
                if ((bodyGlow & UseGlow.Volt) != 0)
                {
                    if (runs)
                    {
                        sim.Cling(bodyOld + Random.insideUnitSphere * 0.3f, one.position, 0.08f, 0.26f);
                        sim.Cling(bodyOld + Vector3.up * 0.7f, hips + Vector3.up * 0.7f, 0.055f, 0.22f); // над толпой: внизу след закрывают ноги
                    }
                    sim.Prick(one.position, 3, 4f);
                }
                if ((bodyGlow & UseGlow.Heat) != 0)
                {
                    sim.Tone = GunSim.Amber;
                    if (runs) for (int i = 0; i < 3; i++) sim.Lick(joints[Random.Range(0, joints.Length)].position, back + Random.insideUnitSphere * 0.35f, 0.55f);
                    for (int i = 0; i < 4; i++) sim.Shed(joints[Random.Range(0, joints.Length)].position, back + Vector3.up * 0.4f, 4f);
                    sim.Tone = 0;
                }
                if ((bodyGlow & UseGlow.Wind) != 0)
                    sim.Gather(hips, 1.2f, -0.8f, 0.8f, 7, 0.24f, false);
                if ((bodyGlow & (UseGlow.Cold | UseGlow.Riot | UseGlow.Steel)) != 0)
                    for (int i = 0; i < 5; i++) sim.Fleck(joints[Random.Range(0, joints.Length)].position, back + Vector3.up * 0.4f, 5f, ToneOf(bodyGlow));
                bodyOld = hips;
            }
            if ((bodyGlow & UseGlow.Fire) != 0)
                for (int i = 1; i < joints.Length; i += 2)
                {
                    Vector3 rush = Vector3.ClampMagnitude((joints[i].position - jointsLast[i]) / dt, 14f);
                    sim.Torch(joints[i].position, rush, 0.6f * power, clock, i * 0.21f, 0.7f);
                    if (strobe && i % 4 == 1) sim.Cinder(joints[i].position, rush * 0.3f);
                }
            if ((bodyGlow & UseGlow.Volt) != 0)
            {
                sim.Wrap(joints[first].position, joints[second].position, 0.04f * power, 0.37f, clock, 0.9f);
                sim.Wrap(joints[(first + 4) % joints.Length].position, joints[(second + 2) % joints.Length].position, 0.026f * power, 0.83f, clock, 0.9f);
            }
            Remember();
            sim.Hold(hips, 0.8f * power, 6f, ToneOf(bodyGlow));
        }

        private void Remember()
        {
            for (int i = 0; i < joints.Length; i++) jointsLast[i] = joints[i].position;
        }

        private void Charge(UseGlow glow)
        {
            if (bodyLeft <= 0f) bodyOld = mover.transform.position + Vector3.up * 0.9f;
            bodyGlow = glow;
            bodyLeft = BodyTail;
        }

        /// <summary>След на земле: разряды или языки огня в стороны.</summary>
        private void Ground(UseGlow glow, Vector3 feet, float radius, int arms)
        {
            if ((glow & UseGlow.Volt) != 0) system.Sim.Discharge(feet, radius, arms, 0.045f);
            system.Sim.Tone = (glow & UseGlow.Fire) != 0 ? 0 : GunSim.Amber;
            if ((glow & (UseGlow.Heat | UseGlow.Fire)) != 0) system.Sim.Scorch(feet, radius);
            system.Sim.Tone = 0;
            if ((glow & UseGlow.Cold) != 0) system.Sim.Chill(feet, radius, 12);
            if ((glow & UseGlow.Riot) != 0) system.Sim.Rouse(feet, radius);
            if ((glow & UseGlow.Steel) != 0) system.Sim.Rouse(feet, radius, GunSim.Steel);
            if ((glow & UseGlow.Wind) != 0) system.Sim.Gather(feet + Vector3.up * 0.9f, radius, -0.8f, 0f, 14, 0.26f, false);
        }
    }
}
