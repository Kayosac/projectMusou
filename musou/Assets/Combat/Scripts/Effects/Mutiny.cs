using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Мятеж: задетые дерутся за героиню и бьют соседей, каждый удар убивает. Потом падают замертво. Соседи отвлекаются на них.
    /// Её собственные удары мятежников не задевают (EnemyBody.Rebels). Одновременно их не больше most, самые старые падают раньше.
    /// </summary>
    [Serializable]
    public sealed class Mutiny : Effect
    {
        [Tooltip("Сколько секунд дерётся")] public float seconds = 4f;
        [Tooltip("Одновременно не больше стольких")] public int most = 40;
        [Tooltip("Не дальше этого от места, м")] public float reach = 7f;
        [Tooltip("Как далеко видит соседа, м")] public float sight = 6f;
        [Tooltip("Бежит к нему, м/с")] public float speed = 5f;
        [Tooltip("Сколько секунд замахивается и сколько потом стоит")] public Vector2 punch = new Vector2(0.45f, 0.3f);
        [Tooltip("Удар отбрасывает и подбрасывает, м/с")] public Vector2 force = new Vector2(9f, 5f);
        [Tooltip("Скольких соседей отвлекает на себя, кроме того, кого бьёт")] public int crowd = 2;

        [Header("Вид. Цвет и свет общие с огнём: Resources/Gun")]
        [Tooltip("Цвет своего, если у модели нет шейдера врагов")] public Color body = new Color(0.16f, 0.75f, 0.3f);
        [Tooltip("Сколько светит сам")] public Color glow = new Color(0.03f, 0.22f, 0.07f);

        public override string Name => "Мятеж";
        public override string Line => "Задетые дерутся за тебя";
        public override UseGlow Glow => UseGlow.Riot;
        public override float Share => 0.5f;

        [NonSerialized] private Material coat;
        [NonSerialized] private List<Rebel> all;

        private List<Rebel> All => all ??= new List<Rebel>();

        private Material Coat
        {
            get
            {
                if (coat != null) return coat;
                coat = new Material(Shader.Find("Musou/HD Lit")) { name = "Мятежник", hideFlags = HideFlags.DontSave };
                coat.SetColor("_BaseColor", body);
                coat.SetFloat("_Smoothness", 0.35f);
                coat.SetColor("_EmissiveColor", glow);
                coat.SetFloat("_EmissiveExposureWeight", 0f);
                return coat;
            }
        }

        internal override Run Make(PlayerEffects owner, Press press, int count) => new Riot(this, owner, press, count);

        private sealed class Rebel
        {
            public EnemyBody Body, Foe;
            public readonly List<EnemyBody> Near = new List<EnemyBody>(); // отвлеклись на него
            public float Left, Lands = -1f, Rests, Looks;
        }

        private sealed class Riot : Run
        {
            private const float Arm = 1.15f; // с такого расстояния достаёт, м

            private readonly Mutiny rules;
            private readonly List<Rebel> rebels = new List<Rebel>();
            private bool raised;

            public Riot(Mutiny rules, PlayerEffects owner, Press press, int count) : base(owner, press, count) => this.rules = rules;

            public override bool Handed => raised;

            public override bool Step(float dt)
            {
                while (!raised)
                {
                    if (Left <= 0)
                    {
                        raised = true;
                        break;
                    }
                    if (!Owner.Allow()) break;
                    EnemyBody next = Next(rules.reach, null, Pick.Standing | Pick.Warm);
                    if (next == null) raised = true;
                    else Raise(next);
                }
                for (int i = rebels.Count - 1; i >= 0; i--)
                {
                    if (Fight(rebels[i], dt)) continue;
                    rules.All.Remove(rebels[i]);
                    rebels.RemoveAt(i);
                }
                return !raised || rebels.Count > 0;
            }

            private void Raise(EnemyBody enemy)
            {
                Grab();
                enemy.Claim = this;
                enemy.Rebels = true;
                Vector3 at = enemy.transform.position;
                if (!GunFx.Rally(enemy, (Press.IsWide ? Press.Closest(at) : Press.At) + Vector3.up * 1.1f)) enemy.Coat(rules.Coat);
                var rebel = new Rebel { Body = enemy, Left = rules.seconds, Rests = UnityEngine.Random.Range(0f, 0.25f) };
                rebels.Add(rebel);
                rules.All.Add(rebel);
                while (rules.All.Count > rules.most) // самые старые падают раньше, и сразу: их нажатие заметит это само
                {
                    EnemyBody old = rules.All[0].Body;
                    rules.All.RemoveAt(0);
                    if (old != null && old.isActiveAndEnabled && old.Rebels) Fall(old);
                }
            }

            private void Fall(EnemyBody body)
            {
                body.Claim = null;
                body.Rebels = false;
                if (body.IsAlive) Owner.Hurt(body, body.transform.forward, 0f, 0f, 0f, true);
            }

            /// <summary>Кадр мятежника. false — отвоевался.</summary>
            private bool Fight(Rebel rebel, float dt)
            {
                EnemyBody body = rebel.Body;
                if (body == null || !body.isActiveAndEnabled || body.IsGone || body.Claim != this) return false;
                rebel.Left -= dt;
                Vector3 at = body.transform.position;
                if (rebel.Left <= 0f || body.Health <= 0)
                {
                    if (body.Health > 0 && !Owner.Allow()) return true;
                    Fall(body);
                    return false;
                }
                if (body.IsDragged || !body.IsOnFeet) return true; // тащит воронка
                Distract(rebel, at, dt);
                if (rebel.Foe != null && !Fair(rebel.Foe, at)) rebel.Foe = null;
                if (rebel.Lands >= 0f) return Swing(rebel, at, dt);
                rebel.Rests -= dt;
                if (rebel.Foe == null)
                {
                    if (rebel.Rests > 0f || !Owner.Allow())
                    {
                        body.Obey(body.transform.forward, 0f);
                        return true;
                    }
                    rebel.Foe = Owner.Nearest(at, rules.sight, null, Pick.Standing);
                    if (rebel.Foe == null) rebel.Rests = 0.3f;
                }
                if (rebel.Foe == null) return true;
                Vector3 to = rebel.Foe.transform.position - at;
                to.y = 0f;
                float far = to.magnitude;
                Vector3 way = far > 0.05f ? to / far : body.transform.forward;
                bool close = far <= Arm;
                body.Obey(way, close || rebel.Rests > 0f ? 0f : rules.speed);
                if (!rebel.Foe.IsIced) rebel.Foe.Obey(-way, close ? 0f : 2.2f);
                if (!close || rebel.Rests > 0f) return true;
                rebel.Lands = rules.punch.x;
                body.Punch(rules.punch.x);
                return true;
            }

            private bool Swing(Rebel rebel, Vector3 at, float dt)
            {
                Vector3 way = rebel.Body.transform.forward;
                if (rebel.Foe != null)
                {
                    way = rebel.Foe.transform.position - at;
                    way.y = 0f;
                    way = way.sqrMagnitude > 0.0025f ? way.normalized : rebel.Body.transform.forward;
                    if (!rebel.Foe.IsIced) rebel.Foe.Obey(-way, 0f);
                }
                rebel.Body.Obey(way, 0f);
                rebel.Lands -= dt;
                if (rebel.Lands > 0f || !Owner.Allow()) return true;
                rebel.Lands = -1f;
                rebel.Rests = rules.punch.y;
                if (rebel.Foe == null) return true;
                GunFx.Slap(Chest(rebel.Foe) - way * 0.2f, way);
                Owner.Hurt(rebel.Foe, way, rules.force.x, rules.force.y, 0.03f, false);
                rebel.Foe = null;
                return true;
            }

            private bool Fair(EnemyBody foe, Vector3 at) =>
                foe != null && foe.isActiveAndEnabled && foe.IsAlive && foe.Claim == null && foe.IsOnFeet && (foe.transform.position - at).sqrMagnitude < 64f;

            /// <summary>Пара соседей бросает героиню и поворачивается к нему.</summary>
            private void Distract(Rebel rebel, Vector3 at, float dt)
            {
                rebel.Near.RemoveAll(e => !Fair(e, at));
                if ((rebel.Looks -= dt) <= 0f)
                {
                    rebel.Looks = 0.35f;
                    foreach (EnemyBody enemy in EnemyBody.All)
                    {
                        if (rebel.Near.Count >= rules.crowd) break;
                        if (enemy == rebel.Foe || !enemy.IsAlive || enemy.IsBusy || enemy.Claim != null || enemy.IsBig || enemy.Emerging) continue;
                        Vector3 to = enemy.transform.position - at;
                        if (Mathf.Abs(to.y) < 1f && to.sqrMagnitude < 9f) rebel.Near.Add(enemy);
                    }
                }
                foreach (EnemyBody enemy in rebel.Near)
                {
                    if (enemy == rebel.Foe || enemy.IsIced || enemy.IsDragged) continue;
                    Vector3 to = at - enemy.transform.position;
                    to.y = 0f;
                    enemy.Obey(to.normalized, to.sqrMagnitude > 1.7f * 1.7f ? 2.2f : 0f);
                }
            }

            public override void End()
            {
                foreach (Rebel rebel in rebels)
                {
                    rules.All.Remove(rebel);
                    if (rebel.Body == null || rebel.Body.Claim != this) continue;
                    rebel.Body.Claim = null;
                    rebel.Body.Rebels = false;
                    rebel.Body.Coat(null);
                }
                rebels.Clear();
            }
        }
    }
}
