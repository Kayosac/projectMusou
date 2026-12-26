using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Вид льда и мятежа. Кто заморожен и кто переметнулся, видно по самому врагу (IsIced и Rebels), поэтому звать нужно один раз: дальше тело ведёт Spell.
    /// Корку и перекрашенные наросты рисует шейдер врага, свойство _Spell. Живут во времени мира.
    /// </summary>
    public sealed partial class GunFx
    {
        private const float Freezes = 0.2f, Melts = 0.3f, Turns = 0.32f, Fades = 0.35f; // за сколько секунд схватывается, тает, переметнулся, погас
        private const float CallSpeed = 34f;                                         // зов летит, м/с

        private static readonly int SpellId = Shader.PropertyToID("_Spell");

        /// <summary>Мороз пошёл от этого нажатия.</summary>
        public static void Chill(Press press)
        {
            if (instance == null) return;
            GunSim sim = instance.system.Sim;
            if (press.IsStrip)
                for (int i = 0; i < 5; i++) sim.Chill(press.Spot(i, 5), 1.1f, 5);
            else sim.Chill(press.At, press.Key == PressKey.Jump ? 2.6f : 1.5f, press.Key == PressKey.Jump ? 24 : 12);
        }

        /// <summary>Заморожен. false — у этой модели нет шейдера врагов, вид придётся дать самому.</summary>
        public static bool Frost(EnemyBody enemy) => instance != null && enemy != null && instance.Takes(enemy, out _);

        /// <summary>Переметнулся: к нему летит зов из from, и от груди расходится другой цвет. false — у этой модели нет шейдера врагов.</summary>
        public static bool Rally(EnemyBody enemy, Vector3 from)
        {
            if (instance == null || enemy == null || !instance.Takes(enemy, out Body body)) return false;
            Vector3 chest = enemy.transform.position + Vector3.up * (1.2f * enemy.transform.localScale.y);
            float far = Vector3.Distance(from, chest), wait = far > 0.8f ? Mathf.Clamp(far / CallSpeed, 0.07f, 0.22f) : 0f;
            if (wait > 0f) instance.system.Sim.Call(from, chest, wait);
            body.turn = -wait / Turns;
            return true;
        }

        /// <summary>Мятежник ударил сюда.</summary>
        public static void Slap(Vector3 at, Vector3 way)
        {
            if (instance != null) instance.system.Sim.Slap(at, way, Close(at, 0.5f));
        }

        /// <summary>Запомнить, в какой позе он стоит: удар сейчас его развернёт. Дальше Smash сломает его из этой позы.</summary>
        public static void Grip(EnemyBody enemy)
        {
            if (instance != null && enemy != null) instance.breaker.Grip(enemy, instance.Know(enemy).skins);
        }

        /// <summary>
        /// Замёрзший ломается на куски. Звать до урона и до того, как тело уберут: поза берётся в этот миг.
        /// rank — который по счёту в этом нажатии: свет у первых.
        /// </summary>
        public static void Smash(EnemyBody enemy, Vector3 way, int rank)
        {
            if (instance == null || enemy == null) return;
            Vector3 foot = enemy.transform.position;
            float floor = Physics.Raycast(foot + Vector3.up * 0.5f, Vector3.down, out RaycastHit ground, 14f, 1, QueryTriggerInteraction.Ignore) ? ground.point.y : foot.y;
            instance.breaker.Break(enemy, instance.Know(enemy).skins, way, floor, rank < 16 ? 1f : 1.4f); // разбились десятки: обломки не должны лежать ковром
            instance.system.Sim.Crush(foot + Vector3.up * enemy.transform.localScale.y, way, rank);
        }

        // ───────── Шипы ─────────

        /// <summary>Шипы этого кадра. Звать каждый кадр мира до первого Thorn, даже если шипов нет: прежние исчезнут.</summary>
        public static void Thorns() { if (instance != null) instance.thorns.Begin(); }

        /// <summary>Шип стоит здесь. Звать каждый кадр, см. BloodThorns.Add.</summary>
        public static void Thorn(Vector3 foot, Vector3 way, Vector3 bend, float tall, float wide, float grown, float melt, float heat, float floor, float seed, bool twig, bool fine)
        {
            if (instance != null) instance.thorns.Add(foot, way, bend, tall, wide, grown, melt, heat, floor, seed, twig, fine);
        }

        /// <summary>Шип пробил тело. rank — который по счёту: свет у первых.</summary>
        public static void Pierce(Vector3 at, Vector3 way, int rank)
        {
            if (instance != null) instance.system.Sim.Pierce(at, way, rank);
        }

        /// <summary>Лужи ударили вверх: общий красный свет от пола.</summary>
        public static void Gush(Vector3 floor, float radius)
        {
            if (instance != null) instance.system.Sim.Gush(floor, radius);
        }

        // ───────── Сюрикены ─────────

        /// <summary>Сюрикен летит здесь, а за ним белый след. Звать каждый кадр, см. Shurikens.Add.</summary>
        public static void Shuriken(Vector3[] way, Vector3 axis, float spin, float radius, float wide)
        {
            if (instance != null) instance.shurikens.Add(way, axis, spin, radius, wide);
        }

        /// <summary>Срезал: тонкий белый росчерк по ходу и искры.</summary>
        public static void Slice(Vector3 at, Vector3 along)
        {
            if (instance != null) instance.system.Sim.Slice(at, along, Close(at, 0.6f));
        }

        // ───────── Ядро ─────────

        /// <summary>Материал раскалённого добела тела. null — шейдера в настройках нет.</summary>
        public static Material HotBody(Color color)
        {
            Shader shader = instance != null ? instance.look.hotBody : null;
            if (shader == null) return null;
            var hot = new Material(shader) { hideFlags = HideFlags.DontSave };
            hot.SetColor("_UnlitColor", color);
            return hot;
        }

        /// <summary>Белый след по этим точкам, Shurikens.Points штук: xyz место, w ширина. Звать каждый кадр.</summary>
        public static void Tail(Vector4[] way)
        {
            if (instance != null) instance.shurikens.Tail(way);
        }

        /// <summary>Белый свет, который едет вместе с ядром. Звать каждый кадр.</summary>
        public static void Beam(Vector3 at, float power, float range)
        {
            if (instance != null) instance.system.Sim.Hold(at, power, range, GunSim.Steel);
        }

        /// <summary>Ядро задело: искры вслед. rank — какой по счёту с нажатия: дальше первых десяти только искра.</summary>
        public static void Knock(Vector3 at, Vector3 way, int rank)
        {
            if (instance != null) instance.system.Sim.Knock(at, way, rank, Close(at, 0.6f));
        }

        /// <summary>Ядро сорвалось с места или врезалось: вспышка, искры и свет.</summary>
        public static void Crash(Vector3 at, Vector3 way, float size)
        {
            if (instance != null) instance.system.Sim.Crash(at, way, size * Close(at, 0.6f));
        }

        private bool Takes(EnemyBody enemy, out Body body)
        {
            body = Know(enemy);
            foreach (Renderer skin in body.skins)
                if (skin != null && skin.sharedMaterial != null && skin.sharedMaterial.HasProperty(SpellId)) return true;
            return false;
        }

        /// <summary>Сколько на нём сейчас льда и мятежа.</summary>
        private Vector4 Spell(EnemyBody enemy, Body body, bool here, float dt)
        {
            if (!here)
            {
                body.cold = body.turn = 0f;
                return Vector4.zero;
            }
            body.cold = enemy.IsIced ? Mathf.MoveTowards(body.cold, 1f, dt / Freezes) : Mathf.MoveTowards(body.cold, 0f, dt / Melts);
            body.turn = enemy.Rebels ? Mathf.MoveTowards(body.turn, 1f, dt / Turns) : Mathf.MoveTowards(Mathf.Max(body.turn, 0f), 0f, dt / Fades);
            return new Vector4(body.cold, 0f, Mathf.Max(body.turn, 0f), 0f);
        }
    }
}
