using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Огонь: часть вспыхивает сразу. Горящий не дерётся, мечется по толпе и поджигает каждого, кого коснётся, пока не наберётся число. Потом падает.
    /// У переката за спиной ещё остаётся горящая полоса, она поджигает так же.
    /// </summary>
    [Serializable]
    public sealed class Fire : Effect
    {
        [Tooltip("Сколько секунд горит, прежде чем упасть")] public float burn = 2f;
        [Range(0f, 1f), Tooltip("Какая доля вспыхивает сразу")] public float atOnce = 0.334f;
        [Tooltip("Не дальше этого от места вспыхивают первые, м")] public float reach = 6f;
        [Tooltip("С какого расстояния поджигает, м")] public float touch = 1.15f;
        [Tooltip("Раз в столько секунд горящий может поджечь ещё одного")] public float pace = 0.22f;
        [Tooltip("Как быстро мечется, м/с")] public float speed = 4.6f;
        [Tooltip("Shift: сколько секунд горит полоса")] public float strip = 2f;

        [Header("Вид")]
        public Color outer = new Color(1.9f, 0.5f, 0.05f);
        public Color inner = new Color(1.9f, 1.35f, 0.25f);

        public override string Name => "Огонь";
        public override string Line => "Горящие поджигают соседей";

        internal override Run Make(PlayerEffects owner, Press press, int count) => new Blaze(this, owner, press, count);

        private sealed class Torch
        {
            public EnemyBody Body;
            public Vector3 Way;
            public float Burns, Catches, Turns;
            public int Seed;
        }

        private sealed class Blaze : Run
        {
            private const int Tongues = 9; // языков на полосе

            private readonly Fire rules;
            private readonly List<Torch> torches = new List<Torch>();
            private Vector3[] ground = Array.Empty<Vector3>(); // места полосы, привязаны к куску
            private float clock, licks;
            private int first, lick;

            public Blaze(Fire rules, PlayerEffects owner, Press press, int count) : base(owner, press, count) => this.rules = rules;

            private bool Lies => ground.Length > 0 && clock < rules.strip && Left > 0;
            /// <summary>Поджёг, кого мог: дальше горят сами, очередь следующего.</summary>
            public override bool Handed => Left == 0;

            public override void Begin()
            {
                first = Mathf.Max(Mathf.CeilToInt(Left * rules.atOnce - 0.01f), 1);
                if (!Press.IsStrip) return;
                ground = new Vector3[Tongues];
                for (int i = 0; i < Tongues; i++) ground[i] = Owner.Pin(Owner.Foot(Press.Spot(i, Tongues) + Vector3.up * 0.5f, Press.Spot(i, Tongues)));
            }

            public override bool Step(float dt)
            {
                while (first > 0 && Left > 0)
                {
                    if (!Owner.Allow()) break;
                    EnemyBody next = Next(rules.reach, null, Pick.Any);
                    first = next == null ? 0 : first - 1;
                    if (next != null) Light(next);
                }
                clock += dt;
                if (Lies) Lick(dt);
                for (int i = torches.Count - 1; i >= 0; i--)
                    if (!Burn(torches[i], dt)) torches.RemoveAt(i);
                return torches.Count > 0 || first > 0 || Lies;
            }

            private void Light(EnemyBody enemy)
            {
                if (enemy.IsIced)
                {
                    Kill(enemy, Press.Way, 0f, 0f, 0f, true); // лёд от огня трескается
                    return;
                }
                Grab();
                enemy.Claim = this;
                GunFx.Ignite(enemy.transform, rules.burn + 0.35f);
                torches.Add(new Torch { Body = enemy, Burns = rules.burn, Catches = rules.pace * UnityEngine.Random.Range(0.6f, 1.2f), Seed = UnityEngine.Random.Range(0, 999) });
            }

            /// <summary>Кадр горящего. false — догорел или его добили.</summary>
            private bool Burn(Torch torch, float dt)
            {
                EnemyBody body = torch.Body;
                if (body == null || !body.isActiveAndEnabled || body.Claim != this) return false;
                if (!body.IsAlive)
                {
                    body.Claim = null;
                    return false;
                }
                Vector3 at = body.transform.position;
                float size = body.transform.localScale.y;
                Owner.View.Flame(rules.outer, at + Vector3.up * (0.9f * size), 1.75f * size, 0.95f * size, torch.Seed);
                Owner.View.Flame(rules.inner, at + Vector3.up * (0.95f * size), 1.05f * size, 0.5f * size, torch.Seed + 5);
                torch.Burns -= dt;
                if (torch.Burns <= 0f)
                {
                    if (!Owner.Allow()) return true;
                    body.Claim = null;
                    Owner.Hurt(body, body.transform.forward, 0f, 0f, 0f, true);
                    return false;
                }
                if (Left > 0 && (torch.Catches -= dt) <= 0f && Owner.Allow())
                {
                    torch.Catches = rules.pace;
                    EnemyBody next = Owner.Nearest(at, rules.touch);
                    if (next != null) Light(next);
                }
                if (body.IsDragged) return true; // его тянет воронка
                torch.Turns -= dt;
                if (torch.Turns <= 0f || body.IsStuck)
                {
                    torch.Turns = UnityEngine.Random.Range(0.22f, 0.5f);
                    torch.Way = Choose(at);
                }
                body.Obey(torch.Way, rules.speed);
                return true;
            }

            /// <summary>Мечется, но чаще туда, где ещё есть кого поджечь.</summary>
            private Vector3 Choose(Vector3 at)
            {
                Vector3 way = Vector3.zero;
                if (Left > 0 && UnityEngine.Random.value < 0.7f)
                {
                    float best = 25f;
                    foreach (EnemyBody enemy in EnemyBody.All)
                    {
                        if (!enemy.IsAlive || enemy.Claim != null) continue;
                        Vector3 to = enemy.transform.position - at;
                        if (Mathf.Abs(to.y) > 2f || to.sqrMagnitude >= best) continue;
                        best = to.sqrMagnitude;
                        way = to;
                    }
                }
                way.y = 0f;
                if (way.sqrMagnitude < 0.01f) way = Quaternion.Euler(0f, UnityEngine.Random.value * 360f, 0f) * Vector3.forward;
                return Quaternion.Euler(0f, UnityEngine.Random.Range(-35f, 35f), 0f) * way.normalized;
            }

            /// <summary>Полоса за спиной: горит на земле и поджигает того, кто на ней стоит.</summary>
            private void Lick(float dt)
            {
                float tall = Mathf.Clamp01(clock / 0.12f) * Mathf.Clamp01((rules.strip - clock) / 0.3f);
                for (int i = 0; i < ground.Length; i++)
                {
                    Vector3 at = Owner.Unpin(ground[i]);
                    Owner.View.Flame(rules.outer, at, 1.5f * tall, 0.9f, i * 7);
                    Owner.View.Flame(rules.inner, at + Vector3.up * 0.03f, 0.85f * tall, 0.5f, i * 7 + 3);
                }
                if ((licks -= dt) > 0f || !Owner.Allow()) return;
                licks = 0.06f;
                EnemyBody next = Owner.Nearest(Owner.Unpin(ground[lick++ % ground.Length]), 0.9f);
                if (next != null) Light(next);
            }

            public override void End()
            {
                foreach (Torch torch in torches)
                {
                    if (torch.Body == null || torch.Body.Claim != this) continue;
                    torch.Body.Claim = null;
                    GunFx.Douse(torch.Body.transform);
                }
                torches.Clear();
            }
        }
    }
}
