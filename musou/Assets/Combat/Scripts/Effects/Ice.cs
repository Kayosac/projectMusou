using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Лёд: враги застывают в той позе, в которой были. Любой урон по одному разбивает всех, кого заморозило тем же нажатием.
    /// Никто не ударил — оттаивают и идут дальше. Задние обходят их, как стенку: толпа считает их занятыми.
    /// </summary>
    [Serializable]
    public sealed class Ice : Effect
    {
        [Tooltip("Сколько секунд держит")] public float seconds = 2f;
        [Tooltip("Не дальше этого от места, м")] public float reach = 9f;
        [Tooltip("С какой скоростью расходится мороз и бежит трещина, м/с")] public Vector2 speed = new Vector2(22f, 34f);

        [Header("Вид")]
        [Tooltip("Цвет замёрзшего тела")] public Color body = new Color(0.55f, 0.82f, 0.95f);
        [Tooltip("Сколько оно светит само")] public Color glow = new Color(0.1f, 0.24f, 0.32f);
        [Tooltip("Осколки")] public Color shard = new Color(0.95f, 1.6f, 1.8f);
        [Tooltip("Сколько осколков от одного врага")] public int shards = 9;

        public override string Name => "Лёд";
        public override string Line => "Замирают. Ударь, и разобьются все";
        public override float Share => 2f;

        [NonSerialized] private Material coat;

        private Material Coat
        {
            get
            {
                if (coat != null) return coat;
                coat = new Material(Shader.Find("Musou/HD Lit")) { name = "Лёд", hideFlags = HideFlags.DontSave };
                coat.SetColor("_BaseColor", body);
                coat.SetFloat("_Smoothness", 0.85f);
                coat.SetColor("_EmissiveColor", glow);
                coat.SetFloat("_EmissiveExposureWeight", 0f);
                return coat;
            }
        }

        internal override Run Make(PlayerEffects owner, Press press, int count) => new Frost(this, owner, press, count);

        private sealed class Frost : Run
        {
            private readonly Ice rules;
            private readonly List<EnemyBody> frozen = new List<EnemyBody>();
            private bool spread, cracked;
            private float clock, held, front;
            private Vector3 from; // откуда бежит трещина

            public Frost(Ice rules, PlayerEffects owner, Press press, int count) : base(owner, press, count) => this.rules = rules;

            /// <summary>Заморозил всех, кого мог: дальше очередь следующего, а лёд ждёт удара.</summary>
            public override bool Handed => spread;

            public override bool Step(float dt)
            {
                clock += dt;
                if (cracked) return Break(dt);
                if (!spread) Spread();
                else held += dt;
                frozen.RemoveAll(e => !e.IsIced); // ушёл сам: провалился, кусок сменился
                if (!spread) return true;
                if (held < rules.seconds && frozen.Count > 0) return true;
                foreach (EnemyBody enemy in frozen) enemy.Thaw();
                frozen.Clear();
                return false;
            }

            private void Spread()
            {
                while (Left > 0)
                {
                    if (!Owner.Allow()) return;
                    EnemyBody next = Next(rules.reach, null, Pick.Warm);
                    if (next == null) break;
                    Vector3 to = next.transform.position - Press.Closest(next.transform.position);
                    if (to.magnitude > clock * rules.speed.x + 1f) return; // мороз туда ещё не дошёл
                    Grab();
                    next.Freeze(Cracked);
                    next.Coat(rules.Coat);
                    frozen.Add(next);
                    Owner.View.Star(rules.shard, next.transform.position + Vector3.up * (1.75f * next.transform.localScale.y), 0.32f, 6, 0.16f);
                }
                spread = true;
            }

            /// <summary>По одному попали. Он ещё под ударом, поэтому колем всех чуть позже, в свой кадр. Разрубить его не даём: он ледяной.</summary>
            private void Cracked(EnemyBody who)
            {
                if (!cracked) from = who.transform.position;
                cracked = spread = true;
                who.Claim = this;
                who.KeepsWhole = true;
            }

            private bool Break(float dt)
            {
                front += rules.speed.y * dt;
                bool any = false;
                for (int i = frozen.Count - 1; i >= 0; i--)
                {
                    EnemyBody enemy = frozen[i];
                    if (enemy == null || !enemy.isActiveAndEnabled || enemy.IsGone || (!enemy.IsIced && enemy.Claim != this))
                    {
                        frozen.RemoveAt(i);
                        continue;
                    }
                    any = true;
                    Vector3 way = enemy.transform.position - from;
                    way.y = 0f;
                    float far = way.magnitude;
                    if (far > front || !Owner.Allow()) continue;
                    frozen.RemoveAt(i);
                    Free(enemy);
                    way = far > 0.05f ? way / far : Press.Way;
                    if (enemy.IsAlive) Owner.Hurt(enemy, way, 0f, 0f, 0f, true);
                    if (enemy.IsAlive) continue; // крупный: лёд слетел, сам он цел
                    Vector3 chest = Chest(enemy);
                    for (int k = 0; k < rules.shards; k++)
                    {
                        Vector3 aside = UnityEngine.Random.insideUnitSphere;
                        Owner.View.Shard(rules.shard, chest + Vector3.Scale(aside, new Vector3(0.3f, 0.8f, 0.3f)), way * 3.5f + aside * 5f + Vector3.up * 2.5f, UnityEngine.Random.Range(0.12f, 0.34f), UnityEngine.Random.Range(0.35f, 0.65f));
                    }
                    enemy.Shatter();
                }
                return any && frozen.Count > 0;
            }

            private void Free(EnemyBody enemy)
            {
                enemy.Thaw();
                if (enemy.Claim != this) return;
                enemy.Claim = null;
                enemy.KeepsWhole = false;
            }

            public override void End()
            {
                foreach (EnemyBody enemy in frozen)
                    if (enemy != null) Free(enemy);
                frozen.Clear();
            }
        }
    }
}
