using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>Молния: бьёт в задетого и скачет к ближайшему соседу, пока не кончится число. Одного дважды не бьёт. Рядом никого — цепь обрывается.</summary>
    [Serializable]
    public sealed class Lightning : Effect
    {
        [Tooltip("Как далеко находит следующего, м")] public float reach = 5f;
        [Tooltip("Секунд на один скачок: шестнадцать врагов примерно за полсекунды")] public float hop = 0.031f;
        [Tooltip("Сколько цепей расходится сразу на Shift и на Пробеле. Число врагов у них общее")] public int chains = 5;
        [Tooltip("Сколько секунд поражённый дёргается, прежде чем упасть")] public float twitch = 0.14f;

        [Header("Вид. Цвет и свет общие с огнём: Resources/Gun")]
        [Tooltip("Толщина разряда в восьми метрах от камеры, м")] public float thick = 0.07f;
        [Tooltip("Насколько выгибается вверх, м")] public float arch = 0.22f;
        [Tooltip("Сколько секунд по телу ещё бегает ток, когда оно уже падает")] public float after = 0.18f;

        public override string Name => "Молния";
        public override string Line => "Скачет с врага на врага";
        public override UseGlow Glow => UseGlow.Volt;

        internal override Run Make(PlayerEffects owner, Press press, int count) => new Chains(this, owner, press, count);

        private sealed class Chain
        {
            public Vector3 From; // конец разряда: отсюда виден следующий
            public Vector3 Seen; // откуда разряд нарисован: клинок, ствол, тело
            public Vector3 Feet; // отсюда ищет соседа
            public float Due;
        }

        private sealed class Chains : Run
        {
            private readonly Lightning rules;
            private readonly List<Chain> chains = new List<Chain>();
            private readonly HashSet<EnemyBody> hit = new HashSet<EnemyBody>(); // крупный переживает удар: второй раз в него не бьём

            public Chains(Lightning rules, PlayerEffects owner, Press press, int count) : base(owner, press, count) => this.rules = rules;

            public override void Begin()
            {
                Vector3 up = Vector3.up * 1.6f;
                if (!Press.IsWide)
                {
                    chains.Add(new Chain { From = Press.At + up, Seen = Press.Key == PressKey.Shot ? GunFx.Barrel : GunFx.Blade, Feet = Press.At });
                    return;
                }
                if (!Press.IsStrip) GunFx.Discharge(Press.At, 3.2f, 8, rules.thick);
                for (int i = 0; i < rules.chains; i++)
                {
                    Vector3 spot = Press.Spot(i, rules.chains);
                    // Вдоль пути разряд выходит из своего места, от приземления все идут из одного и расходятся.
                    Vector3 from = Press.IsStrip ? spot : Press.At;
                    if (Press.IsStrip) GunFx.Discharge(spot, 1.3f, 4, rules.thick * 0.7f);
                    chains.Add(new Chain { From = from + up * 0.5f, Seen = from + Vector3.up * 0.15f, Feet = spot });
                }
            }

            public override bool Step(float dt)
            {
                for (int i = chains.Count - 1; i >= 0; i--)
                {
                    Chain chain = chains[i];
                    chain.Due -= dt;
                    while (chain.Due <= 0f && Left > 0)
                    {
                        if (!Owner.Allow()) return true; // в этом кадре хватит, остальные в следующем
                        if (!Hop(chain))
                        {
                            chains.RemoveAt(i);
                            break;
                        }
                        chain.Due += rules.hop;
                    }
                }
                return Left > 0 && chains.Count > 0;
            }

            private bool Hop(Chain chain)
            {
                EnemyBody next = Next(chain);
                if (next == null) return false;
                hit.Add(next);
                Vector3 end = Head(next), way = end - chain.From;
                way.y = 0f;
                Vector3 body = Chest(next);
                GunFx.Hop(chain.Seen, body, rules.thick, rules.arch);
                GunFx.Shock(next, rules.twitch + rules.after);
                chain.From = end;
                chain.Seen = body;
                chain.Feet = next.transform.position;
                Kill(next, way.sqrMagnitude > 0.0001f ? way.normalized : Press.Way, 0f, 0f, rules.twitch, true);
                return true;
            }

            /// <summary>По голове смотрим, нет ли стены. Рисуется разряд в грудь.</summary>
            private static Vector3 Head(EnemyBody enemy) => enemy.transform.position + Vector3.up * (1.7f * enemy.transform.localScale.y);

            private EnemyBody Next(Chain chain)
            {
                // Первый задетый стоит прямо здесь, поэтому ближайшим и окажется он, если пережил удар.
                for (int i = 0; i < 3; i++)
                {
                    EnemyBody next = Owner.Nearest(chain.Feet, rules.reach, hit);
                    if (next == null || !Owner.Walled(chain.From, Head(next))) return next;
                    hit.Add(next); // за стеной
                }
                return null;
            }
        }
    }
}
