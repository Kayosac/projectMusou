using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Musou
{
    /// <summary>
    /// Бой в воздухе. Вверх уносит Пробел, вниз роняет Shift: «Взмыв» (Пробел и сразу ЛКМ) или прыжок вслед за «Подбросом»,
    /// дальше до трёх ударов на ЛКМ, «Дождь» на ПКМ и «Гвоздь» на Shift. Зажатая ПКМ это прицел, как и раньше.
    /// Всю высоту и пролёт ведут кривые клипов, гравитации в это время нет. Сила серии держится на врагах: они взлетают вместе
    /// с героиней, висят и ждут следующего удара, едут на клинке и летят в землю.
    /// </summary>
    public sealed partial class PlayerCombat
    {
        [Header("Взмыв: Пробел и сразу ЛКМ")]
        [SerializeField] private Strike launch = new Strike { name = "Air_Launch", cutFrom = 0.12f, gap = 1.2f, blows = new[] { new Blow { reach = 2.6f, arc = 160f, push = 2.2f, lift = 8f, freeze = 0.06f } } };
        [SerializeField, Tooltip("То же с бега. На «Разгоне» и «Пуле» пролетает дальше, как «Сквозняк»")] private Strike launchRun = new Strike { name = "Air_Launch_Run", cutFrom = 0.1f, gap = 1.2f, blows = new[] { new Blow { reach = 2.6f, arc = 160f, push = 5.5f, lift = 8f, freeze = 0.06f } } };
        [SerializeField, Tooltip("На сколько метров взлетает тот, кто под клинком")] private float loftMain = 3.5f;
        [SerializeField, Tooltip("И его соседи: от и до")] private Vector2 loftOthers = new Vector2(2.7f, 3f);
        [SerializeField, Tooltip("За сколько секунд враг взлетает")] private float loftTime = 0.28f;
        [SerializeField, Tooltip("Сколько секунд он потом висит и ждёт следующего удара")] private float loftWait = 0.6f;

        [Header("Прыжок вслед за «Подбросом»: ЛКМ, ПКМ, Пробел")]
        [SerializeField] private Strike gunJump = new Strike { name = "Gun_1_Jump", cutFrom = -1f, gap = 1.2f, blows = Array.Empty<Blow>() };

        [Header("Серия в воздухе: ЛКМ до трёх раз")]
        [SerializeField, Tooltip("Урон второго и третьего удара получает тот, кого она везёт на клинке. Второй его не добивает: это дело третьего")] private Strike[] airSeries =
        {
            new Strike { name = "Air_1", cutFrom = 0.12f, gap = 1.2f, blows = new[] { new Blow { reach = 2.6f, arc = 170f, push = 3.1f, lift = 8f, freeze = 0.06f } } },
            new Strike { name = "Air_2", cutFrom = 0.15f, gap = 1.1f, blows = new[]
            {
                new Blow { reach = 2f, arc = 200f, damage = 0, push = 1f, freeze = 0.02f },
                new Blow { reach = 2f, arc = 200f, push = 3f, lift = 3f, freeze = 0.02f },
            } },
            new Strike { name = "Air_3", cutFrom = 0.3f, gap = 0.9f, blows = new[]
            {
                new Blow { reach = 2.6f, arc = 200f, damage = 0, push = 0f, freeze = 0.02f },
                new Blow { reach = 2.2f, arc = 360f, damage = 3, push = 2f, freeze = 0.08f },
            } },
        };
        [SerializeField, Tooltip("Докуда тянет к врагу в воздухе, м: по земле и по высоте")] private Vector2 airReach = new Vector2(5f, 3.2f);
        [SerializeField, Tooltip("Скольких сразу везёт на клинке")] private int airRiders = 6;
        [SerializeField, Tooltip("С какой скоростью пятка вбивает врага в землю, м/с")] private float slamSpeed = 36f;
        [SerializeField, Tooltip("Волна по толпе там, куда он упал")] private Blow slamWave = new Blow { reach = 3.4f, arc = 360f, push = 7f, lift = 6f, freeze = 0f };

        [Header("Дождь: ПКМ в воздухе")]
        [SerializeField, Tooltip("Reach — как далеко от неё ищет цели внизу. Каждая из восьми пуль берёт своего врага")] private Strike rain = new Strike { name = "Air_Rain", cutFrom = -1f, stays = true, blows = new[] { new Blow { reach = 4.5f, arc = 360f, push = 2.5f, freeze = 0f } } };

        [Header("Гвоздь: Shift в воздухе")]
        [SerializeField, Tooltip("Замах")] private Strike nailDive = new Strike { name = "Air_Nail", cutFrom = -1f, stays = true, blows = Array.Empty<Blow>() };
        [SerializeField, Tooltip("Падение")] private Strike nailFall = new Strike { name = "Air_Nail_Fall", cutFrom = -1f, stays = true, blows = Array.Empty<Blow>() };
        [SerializeField, Tooltip("Клинок вошёл в землю: волна раскидывает круг")] private Strike nailLand = new Strike { name = "Air_Nail_Land", cutFrom = -1f, stays = true, blows = new[] { new Blow { reach = 4.2f, arc = 360f, damage = 2, push = 9f, lift = 7f, freeze = 0.1f } } };
        [SerializeField, Tooltip("Самая большая скорость падения, м/с")] private float nailSpeed = 38f;
        [SerializeField, Tooltip("Ближе этого до земли Shift ждёт её и даёт перекат, с")] private float nailFrom = 0.2f;

        // Подогнано под клипы, менять вместе с ними.
        private const float NailDrop = 0.37f;    // «Гвоздь»: с этой секунды замаха уже падает
        private const float NailPull = 110f;     // и так разгоняется вниз, м/с²
        private const float NailLost = 1.6f;     // столько секунд падает и земли всё нет: отпускаем
        private const float GunJumpMeets = 0.36f; // к этой секунде прыжок вслед за «Подбросом» приводит её к врагам
        private const float HomingSpeed = 16f;   // быстрее этого к цели не тянет, м/с
        private const float Ahead = 1.3f;        // в стольких метрах перед ней враги зависают после «Взмыва» и «Воздуха 1»
        private const float TapEarly = 0.1f;     // ЛКМ чуть раньше Пробела это тоже «Взмыв»

        private readonly List<EnemyBody> riders = new List<EnemyBody>();       // кого везёт на клинке
        private readonly List<Vector3> riderSeats = new List<Vector3>();       // и где они относительно неё
        private readonly List<EnemyBody> popped = new List<EnemyBody>();       // кого подкинул «Подброс»
        private readonly HashSet<EnemyBody> waved = new HashSet<EnemyBody>();  // кого волна от падения уже задела
        private Action<EnemyBody> slammed;
        private int airStep;          // сколько ударов серии уже было в этом полёте
        private bool airGear, airReaped;
        private float sinceDrop = 99f, sinceTap = 99f, sinceCrouch;

        /// <summary>Приём, который ведёт её по воздуху сам: гравитации нет, высота из клипа.</summary>
        private bool Soars => IsAttacking && IsSoaring(strike);
        private bool IsSoaring(Strike s) => s == launch || s == launchRun || s == gunJump || s == rain || s == nailDive || s == nailFall || Array.IndexOf(airSeries, s) >= 0;
        /// <summary>«Взмыв» на разгоне кого-то задел: передача переживает весь полёт.</summary>
        private bool KeepsGearAloft => airGear && Soars && (airReaped || (strike == launchRun && nextBlow == 0));
        /// <summary>Падает «Гвоздём».</summary>
        public bool IsNailing => IsAttacking && (strike == nailDive || strike == nailFall);

        private void BindAir(Timing[] all)
        {
            Bind(launch, all);
            Bind(launchRun, all);
            Bind(gunJump, all);
            foreach (Strike s in airSeries) Bind(s, all);
            Bind(rain, all);
            Bind(nailDive, all);
            Bind(nailFall, all);
            Bind(nailLand, all);
            slammed = Slammed;
        }

        // ───────── Нажатия ─────────

        private void ListenAloft(float dt)
        {
            sinceDrop += dt;
            bool aloft = player.IsAirborne || player.IsCrouching || Soars;
            if (input.DashPressed && player.IsAirborne) sinceDrop = 0f;
            // Короткая ПКМ в воздухе это «Дождь».
            sinceTap += dt;
            if (sinceShot == 0f && aloft) sinceTap = 0f;
            sinceCrouch = player.IsCrouching ? sinceCrouch + dt : 0f;
            if (popped.Count > 0 && strike != guns[1]) popped.Clear();
        }

        /// <summary>Присела перед прыжком, и тут же ЛКМ: уходит с земли вместе с резом.</summary>
        private bool Launches()
        {
            if (!player.IsCrouching || flight.IsAway || sincePress > Mathf.Min(buffer, sinceCrouch + TapEarly)) return false;
            bool runs = player.PlanarVelocity.magnitude > player.BaseSpeed * 0.6f;
            player.Uncrouch();
            BeginAloft(runs ? launchRun : launch);
            airStep = 1; // это и есть «Воздух 1»
            return true;
        }

        /// <summary>Прыгнула вслед за теми, кого подкинула: без приседа, а они висят и ждут.</summary>
        private bool Chases()
        {
            if (!IsAttacking || strike != guns[1] || popped.Count == 0 || frozen > 0f || time < guns[1].timing.next) return false;
            if (!input.JumpPressed && !player.WantsJump) return false;
            popped.RemoveAll(e => e == null || !e.IsAloft);
            if (popped.Count == 0) return false;
            foreach (EnemyBody enemy in popped) enemy.Await(loftWait);
            player.Uncrouch();
            BeginAloft(gunJump);
            player.Vault();
            airStep = 0;
            return true;
        }

        /// <summary>Отвечает на нажатия в полёте. true — начала новый приём.</summary>
        private bool AnswerAloft()
        {
            if (player.IsOut) return false;
            float ground = player.TimeToGround;
            // Shift прерывает в воздухе всё, как перекат на земле. У самой земли он её дождётся, а над пропастью падать некуда.
            if (sinceDrop <= 0.12f && !IsNailing && !flight.IsAway && frozen <= 0f && ground >= nailFrom && !float.IsPositiveInfinity(ground))
            {
                sinceDrop = 99f;
                BeginAloft(nailDive);
                return true;
            }
            if (IsAttacking && (frozen > 0f || time < strike.timing.next || IsNailing)) return false;

            bool high = ground >= 0.2f;
            if (sincePress <= buffer && airStep < airSeries.Length && ground >= 0.12f)
            {
                if (!flight.IsAway)
                {
                    BeginAloft(airSeries[airStep++]);
                    return true;
                }
                if (flight.IsStuck) flight.Recall(); // катана нужна в руке
            }
            if (high && sinceTap <= buffer && Spend())
            {
                sinceTap = 99f;
                BeginAloft(rain);
                return true;
            }
            // Держит ПКМ: прицел. После удара возвращается к нему сама.
            if (!high || aim == null || IsAiming || shotHeld < aimHold || player.VerticalSpeed > airAimFrom || !Pay()) return false;
            Hover();
            return true;
        }

        // ───────── Приём ─────────

        private void BeginAloft(Strike next)
        {
            bool first = !Soars;
            if (cuts.Count > 0) lines.Drop();
            cuts.Clear();
            riders.Clear();
            riderSeats.Clear();
            swept.Clear();
            if (next == launchRun)
            {
                entry = player.PlanarVelocity.magnitude;
                stretch = draftStretch.Length > 0 ? draftStretch[Mathf.Min(player.Gear, draftStretch.Length - 1)] : 1f;
                airGear = player.Gear > 0;
                airReaped = false;
                SpeedLinesFx.Burst(0.6f);
            }
            else if (next == launch || next == gunJump || (first && next != rain)) airGear = airReaped = false;

            // Второй и третий удар продолжают полёт прошлого: остаток его скорости гаснет, а не обрывается.
            fall = next == launch || next == launchRun || next == gunJump ? 0f : Mathf.Clamp(player.VerticalSpeed, -12f, 6f);
            drift = next == launch || next == launchRun || next == gunJump ? Vector3.zero : player.PlanarVelocity;
            Pitch = 0f;
            Rise = fall;
            Velocity = drift;
            strike = next;
            sparked = false;
            IsAttacking = true;
            time = sinceBegan = 0f;
            sincePress = sinceShot = 99f;
            nextBlow = nextShot = 0;
            hooked = null;
            catchAsked = tossed = bled = false;

            target = FindAloft(next);
            Vector3 wish = player.Heading.sqrMagnitude > 0.01f ? player.Heading : transform.forward;
            if (target != null && next != rain)
            {
                Vector3 to = target.transform.position - transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.04f) wish = to;
            }
            aimYaw = Quaternion.LookRotation(wish).eulerAngles.y;
            int step = Array.IndexOf(airSeries, next);
            if (step > 0) Mount(step);
            if (next == rain && crowd != null) crowd.Wake(transform.position, transform.position + Quaternion.Euler(0f, aimYaw, 0f) * Vector3.forward * 3.5f, rain.blows[0].reach);
            if (next == nailDive) SpeedLinesFx.Burst(0.7f);
            animator.CrossFadeInFixedTime(next.name, next.timing.blend > 0f ? next.timing.blend : 0.03f, 0, 0f);
        }

        /// <summary>К кому лететь. Сначала те, кто уже в воздухе, а первому удару годятся и стоящие под ней.</summary>
        private EnemyBody FindAloft(Strike next)
        {
            if (next == rain || next == nailDive) return null;
            bool grounded = next == launch || next == launchRun || next == airSeries[0];
            Vector3 wish = player.Heading.sqrMagnitude > 0.01f ? player.Heading : transform.forward;
            EnemyBody best = null;
            float bestScore = float.PositiveInfinity;
            foreach (EnemyBody enemy in EnemyBody.All)
            {
                if (!enemy.CanBeHit) continue;
                bool aloft = enemy.IsAloft;
                if (!aloft && !grounded) continue;
                Vector3 to = enemy.transform.position - transform.position;
                float height = to.y;
                to.y = 0f;
                float distance = to.magnitude, angle = distance > 0.3f ? Vector3.Angle(wish, to) : 0f;
                if (next == launch || next == launchRun)
                {
                    // С земли: те же правила, что у серии.
                    if (aloft || Mathf.Abs(height) > 1.5f || distance > aimRange || angle > aimAngle) continue;
                }
                else if (distance > (aloft ? airReach.x : 3.2f) || height > airReach.y || height < (aloft ? -airReach.y : -4.5f) || angle > (aloft ? 120f : 75f)) continue;
                float score = distance + angle / 45f + Mathf.Abs(height) * 0.5f - (aloft ? 4f : 0f) + (enemy.IsAlive ? 0f : 1.5f) + (enemy.IsBig && next != launch && next != launchRun ? 3f : 0f);
                if (score >= bestScore) continue;
                bestScore = score;
                best = enemy;
            }
            return best;
        }

        /// <summary>Собирает тех, кого повезёт на клинке: цель и всех, кто висит рядом. До касания они ждут.</summary>
        private void Mount(int step)
        {
            if (target == null || !target.IsAloft) return;
            Vector3 centre = target.transform.position;
            riders.Add(target);
            foreach (EnemyBody enemy in EnemyBody.All)
            {
                if (riders.Count >= airRiders) break;
                if (enemy == target || !enemy.IsAloft || (enemy.transform.position - centre).sqrMagnitude > 2.6f * 2.6f) continue;
                riders.Add(enemy);
            }
            Quaternion ahead = Quaternion.Euler(0f, aimYaw, 0f);
            for (int i = 0; i < riders.Count; i++)
            {
                riders[i].Await(strike.timing.hits[0] + 0.15f);
                // Цель точно на клинке, остальные жмутся к ней, но не слипаются.
                Vector3 off = Quaternion.Inverse(ahead) * (riders[i].transform.position - centre);
                riderSeats.Add(i == 0 ? Vector3.zero : new Vector3(Mathf.Clamp(off.x, -0.9f, 0.9f), Mathf.Clamp(off.y, -0.6f, 0.6f), Mathf.Clamp(off.z, -0.2f, 0.6f)));
            }
        }

        /// <summary>Каждый кадр приёма: высота и пролёт из клипа, тяга к цели, касания и приземление.</summary>
        private void Soar(float dt)
        {
            if (dt <= 0f) return; // пауза: открыто окно усилений
            if (player.IsOut)
            {
                Leave();
                return;
            }
            Timing now = strike.timing;
            // Коснулась земли. Пока удар не попал, она её не держит: «Воздух 1» и «Взмыв» как раз отталкиваются.
            bool down = !player.IsAirborne;
            if (strike == nailFall && down)
            {
                Nail();
                return;
            }
            if (down && strike == airSeries[2] && nextBlow == 1) time = Mathf.Max(time, now.hits[1] - dt); // земля ближе, чем думали: пятка бьёт сразу
            bool leaps = strike == launch || strike == launchRun || strike == gunJump; // эти сперва стоят на земле
            if (down && nextBlow >= now.hits.Length && nextShot >= now.shots.Length && strike != nailDive && (!leaps || Risen(strike, time) > 0.1f))
            {
                Touchdown();
                return;
            }

            float before = time;
            time += dt;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.Euler(0f, aimYaw, 0f), TurnRate * dt);
            fall *= Mathf.Exp(-14f * dt);
            drift *= Mathf.Exp(-(strike == nailDive || strike == nailFall ? 7f : 14f) * dt);
            // Точный путь за кадр: высота и пролёт не зависят от частоты кадров.
            float scale = strike == launchRun ? stretch : 1f;
            Velocity = transform.forward * ((Gone(strike, time) - Gone(strike, before)) / dt * scale) + drift;
            Rise = (Risen(strike, time) - Risen(strike, before)) / dt + fall;
            if (strike == nailDive || strike == nailFall) Plunge(dt);
            else Home(before, dt);

            while (nextShot < now.shots.Length && time >= now.shots[nextShot])
            {
                Drizzle(nextShot);
                nextShot++;
            }
            while (nextBlow < now.hits.Length && time >= now.hits[nextBlow])
            {
                int touch = nextBlow++;
                if (strike.blows.Length > 0 && strike != rain) LandAloft(touch, Slot(touch, now.hits.Length, strike.blows.Length));
            }
            if (AnswerAloft()) return;

            float ends = strike == gunJump ? now.intoFrom : now.hold;
            if (strike == nailDive || strike == nailFall || time < ends || frozen > 0f) return;
            Release();
        }

        /// <summary>Поза кончилась: дальше обычное падение «пулей».</summary>
        private void Release()
        {
            bool keeps = airGear && airReaped && player.Gear > 0;
            Leave();
            animator.CrossFadeInFixedTime("Jump_Air", 0.14f);
            if (!keeps) return;
            // «Взмыв» на разгоне попал: приземлится и побежит дальше на той же передаче.
            Vector3 way = player.Heading.sqrMagnitude > 0.01f ? player.Heading : transform.forward;
            if (Vector3.Angle(way, transform.forward) <= 80f) player.Carry(way * Mathf.Min(entry, player.Pace));
        }

        private void Touchdown()
        {
            Leave();
            animator.CrossFadeInFixedTime("Jump_Land", 0.05f);
        }

        /// <summary>До касания подтягивает к цели так, чтобы удар пришёлся ровно на неё.</summary>
        private void Home(float before, float dt)
        {
            float meets = strike == gunJump ? GunJumpMeets : strike.timing.hits.Length > 0 ? strike.timing.hits[0] : 0f;
            if (strike == rain || nextBlow > 0 || before >= meets) return;
            if (target == null || !target.CanBeHit) return;
            Vector3 there = target.transform.position, to = there - transform.position;
            float height = to.y;
            to.y = 0f;
            if (to.sqrMagnitude > 0.09f) aimYaw = Quaternion.LookRotation(to).eulerAngles.y;
            float left = Mathf.Max(meets - before, dt);
            Vector3 way = to.sqrMagnitude > 0.0001f ? to.normalized : transform.forward;
            float clip = (Gone(strike, meets) - Gone(strike, before)) * (strike == launchRun ? stretch : 1f);
            Vector3 need = to - way * strike.gap - transform.forward * clip;
            bool runs = strike == launchRun;
            // С земли подшаг короткий, назад не пятится. С бега тормозить перед ближним врагом нельзя: она его просто сносит.
            if (strike == launch || runs) need = way * Mathf.Clamp(Vector3.Dot(need, way), runs ? 0f : -0.4f, maxStep);
            Velocity += Vector3.ClampMagnitude(need / left, HomingSpeed);
            if (strike == launch || runs || strike == gunJump) return;
            // По высоте: враг должен оказаться там, где он в клипе, то есть на её уровне в начале удара.
            float rise = height + Risen(strike, before);
            if (!target.IsAloft) rise = Mathf.Max(rise + 1.2f, -3.2f); // до стоящих внизу достаёт клинок, самой до земли не нужно
            if (!target.IsAloft && rise > 0f) rise = 0f;
            Rise += Mathf.Clamp(rise / left, -HomingSpeed, HomingSpeed);
        }

        // ───────── Касания ─────────

        private void LandAloft(int touch, int slot)
        {
            Blow blow = strike.blows[slot];
            int step = Array.IndexOf(airSeries, strike);
            hurt.Clear();
            if (step <= 0) Scoop(blow);
            else if (step == 1) Saw(blow, touch == strike.timing.hits.Length - 1);
            else if (touch == 0) Pluck(blow);
            else Stomp(blow);

            int victims = hurt.Count;
            if (strike == launchRun) airReaped = victims > 0;
            landed += victims;
            Touch(strike.name, touch, victims);
            if (victims > 0) BloodFx.Swing(strike.name, slot, transform, blow.freeze);
            if (victims == 0 || blow.freeze <= 0f) return;
            // Скорость этого кадра не гасим: иначе на редких кадрах терялась бы высота.
            frozen = blow.freeze;
            animator.speed = 0f;
        }

        /// <summary>«Взмыв» и «Воздух 1»: вспарывает снизу, и все, кого достала, взлетают вместе с ней.</summary>
        private void Scoop(Blow blow)
        {
            Reach(blow, transform.forward, target != null && !target.IsAloft && strike == airSeries[0] ? 2.8f : 2.2f);
            Spark(PressKey.Attack, Closest(transform.position), transform.forward);
            foreach (EnemyBody enemy in hurt)
            {
                bool runs = strike == launchRun;
                Bite(enemy, blow, 0, runs ? transform.forward : Away(enemy), blow.damage, true);
                // Взлетают не от неё, а вместе с ней: наверху все висят перед ней кучно, на клинке следующего удара.
                Vector3 from = enemy.transform.position - transform.position;
                float carried = (Gone(strike, strike.timing.hold) - Gone(strike, time)) * (runs ? stretch : 1f);
                Vector3 path = transform.forward * (carried + Ahead - Vector3.Dot(from, transform.forward)) - transform.right * (Vector3.Dot(from, transform.right) * 0.5f);
                enemy.Loft(path / (loftTime + 0.08f), enemy == target ? loftMain : Random.Range(loftOthers.x, loftOthers.y), loftTime, loftWait);
            }
        }

        /// <summary>«Воздух 2»: пила. Кого везёт, того режет все четыре раза, остальных по пути.</summary>
        private void Saw(Blow blow, bool last)
        {
            Reach(blow, transform.forward, 1.6f);
            foreach (EnemyBody rider in riders)
                if (rider != null && rider.CanBeHit && !hurt.Contains(rider)) hurt.Add(rider);
            Spark(PressKey.Attack, Closest(transform.position), transform.forward);
            foreach (EnemyBody enemy in hurt)
            {
                bool rides = riders.Contains(enemy);
                // Того, кого везёт, не добивает: он нужен третьему удару.
                int damage = rides ? Mathf.Min(blow.damage, Mathf.Max(enemy.Health - 1, 0)) : blow.damage;
                Vector3 way = rides ? transform.forward : Away(enemy);
                Bite(enemy, blow, last ? 1 : 0, way, damage, rides);
                if (last && enemy.IsAloft) enemy.Loft(way * (rides ? 5f : blow.push), 0.4f, 0.12f, loftWait);
                float size = enemy.transform.localScale.y;
                Slash(enemy.transform.position + Vector3.up * (Random.Range(0.6f, 1.4f) * size), Random.Range(0.9f, 1.5f) * size);
            }
            if (hurt.Count > 0) lines.Open();
            if (last) riders.Clear();
        }

        /// <summary>«Воздух 3», клинок: цепляет врага сверху и тянет вниз вместе с собой.</summary>
        private void Pluck(Blow blow)
        {
            Reach(blow, transform.forward, 2.6f);
            hurt.RemoveAll(e => !e.IsAloft && !riders.Contains(e));
            Spark(PressKey.Attack, Closest(transform.position), transform.forward);
            foreach (EnemyBody enemy in hurt)
            {
                if (!riders.Contains(enemy) && riders.Count < airRiders)
                {
                    riders.Add(enemy);
                    riderSeats.Add(new Vector3(Random.Range(-0.6f, 0.6f), Random.Range(-0.3f, 0.3f), Random.Range(0f, 0.4f)));
                }
                Bite(enemy, blow, 0, transform.forward, 0, true);
            }
        }

        /// <summary>«Воздух 3», пятка: вбивает всех, кого тянула, в землю. Там, где упал первый, по толпе идёт волна.</summary>
        private void Stomp(Blow blow)
        {
            waved.Clear();
            foreach (EnemyBody rider in riders)
                if (rider != null && rider.CanBeHit && rider.IsAloft) hurt.Add(rider);
            int thrown = hurt.Count;
            Reach(blow, transform.forward, 1.6f);
            Spark(PressKey.Attack, Closest(transform.position), transform.forward);
            for (int i = 0; i < hurt.Count; i++)
            {
                EnemyBody enemy = hurt[i];
                Bite(enemy, blow, 1, i < thrown ? transform.forward : Away(enemy), blow.damage, i < thrown);
                waved.Add(enemy);
                if (i < thrown) enemy.Slam(transform.forward * 3f, slamSpeed, i == 0 ? slammed : null);
            }
            // Вбивать некого, но сама уже у земли: волна от её пятки.
            if (thrown == 0 && player.TimeToGround < 0.12f) Wave(transform.position);
            riders.Clear();
        }

        private void Slammed(EnemyBody enemy) => Wave(enemy.transform.position);

        /// <summary>Волна по толпе от того места, куда вбили врага.</summary>
        private void Wave(Vector3 at)
        {
            float wide = slamWave.reach + Wider;
            if (crowd != null) crowd.Wake(at - transform.forward * 0.5f, at + transform.forward * 0.5f, wide);
            int victims = 0;
            for (int i = EnemyBody.All.Count - 1; i >= 0; i--)
            {
                EnemyBody enemy = EnemyBody.All[i];
                Vector3 to = enemy.transform.position - at;
                if (!enemy.CanBeHit || waved.Contains(enemy) || Mathf.Abs(to.y) > 1.5f) continue;
                to.y = 0f;
                if (to.magnitude - EnemyBody.Radius > wide) continue;
                Vector3 way = to.sqrMagnitude > 0.0001f ? to.normalized : transform.forward;
                bool alive = enemy.IsAlive;
                int harm = Harm(enemy, slamWave.damage);
                enemy.TakeHit(way, harm, slamWave.push, slamWave.lift, slamWave.freeze);
                BloodFx.Wound("Air_Slam", 0, enemy.transform, way, alive && !enemy.IsAlive, 0f);
                waved.Add(enemy);
                victims++;
            }
            landed += victims;
            DustFx.Ring(at, Vector3.zero, 1.5f);
            for (int i = 0; i < 4; i++) DustFx.Kick(at, Quaternion.Euler(0f, 90f * i + 30f, 0f) * transform.forward * 11f, 0.9f);
            Touch("Air_Slam", 0, victims + 1);
        }

        /// <param name="kept">Она везёт его с собой: ждёт следующего удара, поэтому «Тяжёлая рука» его не трогает.</param>
        private void Bite(EnemyBody enemy, Blow blow, int slot, Vector3 way, int damage, bool kept)
        {
            bool alive = enemy.IsAlive;
            int harm = kept ? damage : Harm(enemy, damage);
            enemy.TakeHit(way, harm, blow.push, blow.lift, blow.freeze);
            bool killed = alive && !enemy.IsAlive;
            Transform rest = killed ? EnemyPieces.Cut(enemy, strike.name, slot, way, blow.push, blow.lift, blow.freeze) : null;
            BloodFx.Wound(strike.name, slot, rest != null ? rest : enemy.transform, way, killed && rest == null, blow.freeze);
        }

        /// <summary>Кого везёт на клинке, тех ставим на место после того, как она сама сдвинулась.</summary>
        private void Ferry(float dt)
        {
            if (riders.Count == 0 || !Soars) return;
            int step = Array.IndexOf(airSeries, strike);
            if (step < 1 || nextBlow == 0) return;
            // Впереди стена: клинок упирается в неё вместе с ними.
            float ahead = strike.gap;
            if (step == 1 && Physics.Raycast(transform.position + Vector3.up, transform.forward, out RaycastHit wall, ahead + 0.6f, 1, QueryTriggerInteraction.Ignore) && !wall.collider.CompareTag("Player"))
                ahead = Mathf.Max(wall.distance - 0.6f, 0.2f);
            Vector3 seat = transform.position + transform.forward * ahead + Vector3.up * (step == 2 ? -0.9f : 0.1f);
            for (int i = riders.Count - 1; i >= 0; i--)
            {
                if (riders[i] == null || !riders[i].IsAloft) continue;
                Vector3 now = riders[i].transform.position, want = seat + transform.rotation * riderSeats[i];
                riders[i].Haul(Vector3.MoveTowards(now, want, 45f * dt));
            }
        }

        // ───────── Дождь ─────────

        /// <summary>Одна пуля вниз. Каждая ищет своего врага, поэтому очередь прошивает всю толпу под ней.</summary>
        private void Drizzle(int round)
        {
            Blow blow = rain.blows[0];
            Vector3 centre = transform.position + transform.forward * 0.8f;
            EnemyBody best = null;
            float bestScore = float.PositiveInfinity;
            for (int pass = 0; pass < 2 && best == null; pass++)
            {
                if (pass == 1) swept.Clear(); // всех уже задела: по второму кругу
                foreach (EnemyBody enemy in EnemyBody.All)
                {
                    if (!enemy.IsAlive || swept.Contains(enemy)) continue;
                    Vector3 to = enemy.transform.position - centre;
                    if (to.y > 0.5f || to.y < -14f) continue;
                    to.y = 0f;
                    float distance = to.magnitude;
                    if (distance > blow.reach || distance + Random.value * 1.5f >= bestScore) continue;
                    bestScore = distance;
                    best = enemy;
                }
            }
            Vector3 end;
            if (best != null) end = Chest(best);
            else
            {
                Vector3 from = weapons.Gun.position + weapons.Gun.rotation * Muzzle, spread = Random.insideUnitSphere * 0.35f;
                Vector3 way = (Vector3.down + transform.forward * 0.35f + new Vector3(spread.x, 0f, spread.z)).normalized;
                end = Physics.Raycast(from, way, out RaycastHit floor, 16f, 1, QueryTriggerInteraction.Ignore) && !floor.collider.CompareTag("Player") ? floor.point : from + way * 12f;
            }
            lines.Shot(weapons.Gun, Muzzle, end);
            if (best != null)
            {
                swept.Add(best);
                bool alive = best.IsAlive;
                Vector3 way = Away(best);
                Spark(PressKey.Shot, best, way);
                int harm = Harm(best, blow.damage);
                best.TakeHit(way, harm, blow.push, blow.lift, blow.freeze);
                BloodFx.Wound(rain.name, 0, best.transform, way, alive && !best.IsAlive, blow.freeze);
                landed++;
            }
            Touch(rain.name, round, best != null ? 1 : 0);
            if (round == 0) Fired?.Invoke(best, end);
        }

        // ───────── Гвоздь ─────────

        private void Plunge(float dt)
        {
            Velocity += player.Heading * 2.5f; // чуть подправить, куда воткнуться
            if (strike == nailDive)
            {
                if (time > NailDrop) fall = Mathf.Max(fall - NailPull * Mathf.Min(dt, time - NailDrop), -nailSpeed);
                Rise = Mathf.Max(Rise, -nailSpeed);
                if (time < strike.timing.intoFrom) return;
                strike = nailFall;
                time = 0f;
                animator.CrossFadeInFixedTime(nailFall.name, 0.03f, 0, 0f);
                return;
            }
            fall = Mathf.Max(player.VerticalSpeed - NailPull * dt, -nailSpeed);
            Rise = fall;
            if (time >= NailLost) Release();
        }

        /// <summary>Остриё вошло в землю. Волну и позу дальше ведёт обычный удар с земли.</summary>
        private void Nail()
        {
            Leave();
            fall = 0f;
            Velocity = Vector3.zero;
            Begin(nailLand);
            DustFx.Ring(transform.position, Vector3.zero, 2f);
            for (int i = 0; i < 6; i++) DustFx.Kick(transform.position, Quaternion.Euler(0f, 60f * i + 15f, 0f) * transform.forward * 13f, 1.1f);
        }

        // ───────── Кривые клипа ─────────

        private static float Risen(Strike s, float at) => Sample(s.timing.risen, at);
        private static float Gone(Strike s, float at) => Sample(s.timing.gone, at);

        /// <summary>Сколько метров клип прошёл к этой секунде.</summary>
        private static float Sample(float[] path, float at)
        {
            if (path == null) return 0f;
            float frame = Mathf.Clamp(at * 60f, 0f, path.Length - 1);
            int whole = Mathf.Min((int)frame, path.Length - 2);
            return Mathf.Lerp(path[whole], path[whole + 1], frame - whole);
        }

        /// <summary>Складывает покадровую скорость в путь.</summary>
        private static float[] Path(Curve[] curves, string name)
        {
            Curve curve = curves != null ? Array.Find(curves, c => c.name == name) : null;
            if (curve == null || curve.values.Length < 2) return null;
            var path = new float[curve.values.Length];
            for (int i = 1; i < path.Length; i++) path[i] = path[i - 1] + (curve.values[i - 1] + curve.values[i]) / 120f;
            return path;
        }
    }
}
