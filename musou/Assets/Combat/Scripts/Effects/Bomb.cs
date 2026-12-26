using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Бомба: задетый раздувается и взрывается. Ближних убивает, пока не кончится число, остальных раскидывает.
    /// Пока раздувается, может улететь от удара, и рвётся уже там. Удар его не разрубает. Нарывы от взрыва не лопаются.
    /// </summary>
    [Serializable]
    public sealed class Bomb : Effect
    {
        [Tooltip("Сколько секунд раздувается")] public float fuse = 0.5f;
        [Tooltip("Радиус взрыва, м")] public float reach = 3f;
        [Tooltip("Сколько бомб сразу на Shift и на Пробеле. Число врагов у них общее")] public int many = 3;
        [Tooltip("Отталкивает и подбрасывает у самого взрыва, м/с")] public Vector2 force = new Vector2(14f, 8f);
        [Range(0f, 1f), Tooltip("Сколько от силы остаётся на краю")] public float edge = 0.5f;
        [Tooltip("С какой скоростью волна расходится, м/с")] public float speed = 24f;

        [Header("Вид")]
        [Range(0f, 1.6f), Tooltip("Насколько сильно тело пухнет: живот и волдыри. Рисует шейдер врага")] public float bloat = 1f;

        public override string Name => "Бомба";
        public override string Line => "Задетый взрывается";
        public override UseGlow Glow => UseGlow.Heat;

        internal override Run Make(PlayerEffects owner, Press press, int count) => new Charge(this, owner, press, count);

        private sealed class Shell
        {
            public EnemyBody Body;
            public Vector3 At, Feet; // середина груди и земля под ним
        }

        private sealed class Charge : Run
        {
            private const float Look = 3f; // не дальше этого от своего места ищет, кому стать бомбой, м

            private readonly Bomb rules;
            private readonly List<Shell> shells = new List<Shell>();
            private readonly HashSet<EnemyBody> hit = new HashSet<EnemyBody>();
            private readonly List<(float far, EnemyBody enemy, Vector3 way)> reached = new List<(float, EnemyBody, Vector3)>();
            private float clock, front;
            private bool blown;

            public Charge(Bomb rules, PlayerEffects owner, Press press, int count) : base(owner, press, count) => this.rules = rules;

            public override void Hold()
            {
                if (Press.IsWide)
                {
                    for (int i = 0; i < rules.many; i++) Take(Owner.Nearest(Press.Spot(i, rules.many), Look));
                    return;
                }
                EnemyBody first = Press.First;
                Take(first != null && first.Claim == null ? first : Owner.Nearest(Press.At, Look));
            }

            /// <summary>Стоят и ждут: отпустишь — толпа заберёт дальних обратно.</summary>
            public override void Wait()
            {
                foreach (Shell shell in shells)
                    if (Holds(shell)) shell.Body.Daze(0.2f);
            }

            public override void Begin()
            {
                shells.RemoveAll(s => !Holds(s));
                if (shells.Count > 0) return;
                // Пока ждал своей очереди, тела пропали: берёт новые там же.
                if (Press.IsWide) Hold();
                else Take(Owner.Nearest(Press.At, Look));
            }

            private void Take(EnemyBody enemy)
            {
                if (enemy == null) return;
                enemy.Claim = this;
                enemy.KeepsWhole = true;
                enemy.Daze(0.2f);
                shells.Add(new Shell { Body = enemy, At = Chest(enemy), Feet = enemy.transform.position });
            }

            private bool Holds(Shell shell) => shell.Body != null && shell.Body.isActiveAndEnabled && shell.Body.Claim == this;

            public override bool Step(float dt)
            {
                if (shells.Count == 0) return false; // некому
                if (blown) return Spread(dt);
                clock += dt;
                float ripe = Mathf.Clamp01(clock / Mathf.Max(rules.fuse, 0.05f));
                foreach (Shell shell in shells)
                {
                    if (!Holds(shell)) continue; // тело пропало: рванёт там, где его видели
                    shell.At = Chest(shell.Body);
                    shell.Feet = shell.Body.transform.position;
                    shell.Body.Swell(Mathf.Lerp(1f, 1.08f, ripe * ripe)); // остальное делает шейдер
                    shell.Body.Daze(0.2f);
                    GunFx.Fuse(shell.Body, ripe, rules.bloat);
                }
                if (ripe >= 1f) Blow();
                return true;
            }

            private void Blow()
            {
                blown = true;
                foreach (Shell shell in shells)
                {
                    if (Holds(shell))
                    {
                        EnemyBody body = shell.Body;
                        Free(shell);
                        hit.Add(body);
                        if (body.IsAlive && Left > 0) Kill(body, Press.Way, 0f, 0f, 0f, false);
                        // Крупного взрыв может и не убить.
                        if (!body.IsAlive && !EnemyPieces.Burst(body, shell.At, rules.force.x * 0.6f)) body.Shatter();
                    }
                    shell.Feet = Owner.Foot(shell.At, shell.Feet);
                    GunFx.Burst(shell.At, shell.Feet, rules.reach * 0.85f, Press.Way);
                    DustFx.Ring(shell.Feet, Vector3.zero, 1.6f);
                    EnemyFlesh look = EnemyFlesh.Book;
                    if (look != null && look.burst != null) BloodFx.Play(look.burst, shell.At, Press.Way);
                }
            }

            /// <summary>Кадр волны: идёт от каждой бомбы, поэтому число достаётся ближним.</summary>
            private bool Spread(float dt)
            {
                front = Mathf.Min(front + rules.speed * dt, rules.reach);
                foreach (Shell shell in shells) Owner.Wake(shell.Feet, front); // каждый кадр: дальних толпа забирает обратно
                reached.Clear();
                for (int i = 0; i < EnemyBody.All.Count; i++)
                {
                    EnemyBody enemy = EnemyBody.All[i];
                    if (!enemy.IsAlive || enemy.Claim != null || hit.Contains(enemy)) continue;
                    float best = float.PositiveInfinity;
                    Vector3 way = Press.Way;
                    foreach (Shell shell in shells)
                    {
                        Vector3 to = enemy.transform.position - shell.Feet;
                        if (Mathf.Abs(to.y) > 3f) continue;
                        to.y = 0f;
                        float far = to.magnitude;
                        if (far - EnemyBody.Radius > front || far >= best) continue;
                        best = far;
                        way = far > 0.05f ? to / far : Press.Way;
                    }
                    if (best < float.PositiveInfinity) reached.Add((best, enemy, way));
                }
                reached.Sort((a, b) => a.far.CompareTo(b.far));
                foreach ((float far, EnemyBody enemy, Vector3 way) in reached)
                {
                    if (!Owner.Allow()) return true; // остальных в следующем кадре
                    hit.Add(enemy);
                    float power = Mathf.Lerp(1f, rules.edge, far / Mathf.Max(rules.reach, 0.1f));
                    if (Left > 0) Kill(enemy, way, rules.force.x * power, rules.force.y * power, 0f, false);
                    else enemy.TakeHit(way, 0, rules.force.x * power * 0.6f, rules.force.y * power * 0.7f, 0f);
                }
                return front < rules.reach;
            }

            private void Free(Shell shell)
            {
                shell.Body.Claim = null;
                shell.Body.KeepsWhole = false;
                shell.Body.Swell(1f);
            }

            public override void End()
            {
                foreach (Shell shell in shells)
                    if (Holds(shell)) Free(shell);
                shells.Clear();
            }
        }
    }
}
