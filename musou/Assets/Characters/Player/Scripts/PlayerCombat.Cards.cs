using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Что карточки уровней добавляют к приёмам и что после удара живёт само: пуля «Не глядя» скачет от врага к врагу, волна «Гильотины» бежит вперёд.
    /// Призрачные катаны «Броска» лежат в KatanaFlight.Ghosts, цепочка кеглей в PlayerRam. Сколько чего, решает PlayerUpgrades.
    /// </summary>
    public sealed partial class PlayerCombat
    {
        [Header("Карточка «Не глядя»: отскоки")]
        [SerializeField, Tooltip("Как далеко пуля находит следующего, м")] private float bounceRange = 6f;
        [SerializeField, Tooltip("Секунд на один отскок: так видно, как она скачет")] private float bounceTime = 0.05f;

        [Header("Карточка «Гильотина»: волна. Начинается там, где кончается трещина")]
        [SerializeField, Tooltip("м/с")] private float waveSpeed = 24f;
        [SerializeField, Tooltip("От середины до края, м")] private float waveWide = 2.5f;
        [SerializeField, Tooltip("Отталкивает и подбрасывает, м/с")] private Vector2 waveForce = new Vector2(5f, 9f); // подбрасывает высоко: за толпой волну видно по взлетающим телам

        private const float DustEvery = 0.7f; // м пути волны между клубами

        private sealed class Ricochet
        {
            public readonly List<EnemyBody> Hit = new List<EnemyBody>();
            public Vector3 From;
            public Blow Blow;
            public int Left;
            public float Due;
        }

        private sealed class Surge
        {
            public readonly HashSet<EnemyBody> Hit = new HashSet<EnemyBody>();
            public Vector3 At, Way;
            public Transform Arch;
            public int Damage;
            public float Left, Dust, Age;
        }

        private readonly List<Ricochet> ricochets = new List<Ricochet>();
        private readonly List<Surge> surges = new List<Surge>();
        private Mesh archShape;
        private Material archLook;
        private readonly Dictionary<EnemyBody, int> spun = new Dictionary<EnemyBody, int>(); // сколько пуль «Карусели» уже досталось врагу

        /// <summary>Во сколько раз дальше достают клинок, взрывы и круги: «Размах».</summary>
        private float Blade => upgrades != null ? upgrades.Reach : 1f;

        /// <summary>Докуда достаёт обычная серия вместе с «Размахом», м. Дальше начинается работа роботов.</summary>
        public float BladeReach
        {
            get
            {
                float far = 0f;
                foreach (Strike s in series)
                    foreach (Blow blow in s.blows) far = Mathf.Max(far, blow.reach);
                return far * Blade;
            }
        }

        /// <summary>Раз в кадр, даже в хитстопе и в воздухе.</summary>
        private void Linger(float dt)
        {
            if (dt <= 0f) return;
            for (int i = ricochets.Count - 1; i >= 0; i--)
            {
                Ricochet bullet = ricochets[i];
                bullet.Due -= dt;
                while (bullet.Left > 0 && bullet.Due <= 0f) Bounce(bullet);
                if (bullet.Left <= 0) ricochets.RemoveAt(i);
            }
            for (int i = surges.Count - 1; i >= 0; i--)
            {
                if (Roll(surges[i], dt)) continue;
                Destroy(surges[i].Arch.gameObject);
                surges.RemoveAt(i);
            }
            for (int i = blasts.Count - 1; i >= 0; i--)
                if (!Spread(blasts[i], dt * WorldTime.Pace)) blasts.RemoveAt(i);
        }

        private void OnDestroy()
        {
            foreach (Surge surge in surges)
                if (surge.Arch != null) Destroy(surge.Arch.gameObject);
            if (archShape != null) Destroy(archShape);
            if (archLook != null) Destroy(archLook);
        }

        // ───────── Не глядя ─────────

        private void Ricochets(EnemyBody first, Blow blow)
        {
            if (upgrades == null || upgrades.Bounces <= 0) return;
            var bullet = new Ricochet { From = Chest(first), Blow = blow, Left = upgrades.Bounces, Due = bounceTime };
            bullet.Hit.Add(first);
            ricochets.Add(bullet);
        }

        private void Bounce(Ricochet bullet)
        {
            bullet.Left--;
            bullet.Due += bounceTime;
            Vector3 feet = bullet.From - Vector3.up * 1.2f;
            if (crowd != null) crowd.Wake(feet - transform.forward * 0.1f, feet + transform.forward * 0.1f, 2.5f); // вдали вокруг цели враги ещё нарисованные
            EnemyBody next = null;
            float nearest = bounceRange;
            foreach (EnemyBody enemy in EnemyBody.All)
            {
                if (!enemy.IsAlive || bullet.Hit.Contains(enemy)) continue;
                Vector3 to = Chest(enemy) - bullet.From;
                float distance = to.magnitude;
                if (distance >= nearest || Mathf.Abs(to.y) > 4f) continue;
                if (distance > 0.1f && Physics.Raycast(bullet.From, to / distance, out RaycastHit wall, distance, 1, QueryTriggerInteraction.Ignore) && !wall.collider.CompareTag("Player")) continue;
                nearest = distance;
                next = enemy;
            }
            if (next == null)
            {
                bullet.Left = 0;
                return;
            }
            Vector3 end = Chest(next), way = end - bullet.From;
            way.y = 0f;
            way = way.sqrMagnitude > 0.0001f ? way.normalized : transform.forward;
            bool alive = next.IsAlive;
            next.TakeHit(way, bullet.Blow.damage, bullet.Blow.push, next.IsOnFeet ? bullet.Blow.lift : juggle, bullet.Blow.freeze);
            BloodFx.Wound(guns[0].name, 0, next.transform, way, alive && !next.IsAlive, bullet.Blow.freeze);
            GunFx.Bounce(bullet.From, end);
            landed++;
            bullet.Hit.Add(next);
            bullet.From = end;
        }

        // ───────── Карусель ─────────

        /// <summary>Сколько выстрелов в этом ударе. Лишние пули «Карусели» ложатся между теми, что записаны в клипе.</summary>
        private int Shots => strike.timing.shots.Length + (strike == guns[2] && upgrades != null ? upgrades.CarouselBullets : 0);

        private float ShotAt(int index)
        {
            float[] shots = strike.timing.shots;
            return Shots == shots.Length ? shots[index] : Mathf.Lerp(shots[0], shots[shots.Length - 1], index / (Shots - 1f));
        }

        /// <summary>Одна пуля «Карусели»: кладёт свой сектор. Шесть пуль проходят круг один раз, с лишними каждому достаётся больше.</summary>
        private int Spin(Blow blow, Vector3 here, Vector3 ahead, int round)
        {
            int count = strike.timing.shots.Length, most = 1 + Mathf.CeilToInt((Shots - count) / (float)count), victims = 0;
            float far = blow.reach * (upgrades != null ? upgrades.CarouselWide : 1f);
            if (round == 0)
            {
                spun.Clear();
                if (crowd != null) crowd.Wake(here - ahead, here + ahead, far);
            }
            Vector3 way = Quaternion.AngleAxis(CarouselFrom + CarouselStep * (count - 1) * round / (Shots - 1f), Vector3.up) * ahead;
            for (int i = EnemyBody.All.Count - 1; i >= 0; i--)
            {
                EnemyBody enemy = EnemyBody.All[i];
                Vector3 to = enemy.transform.position - here;
                if (!enemy.CanBeHit || Mathf.Abs(to.y) > 2f) continue;
                spun.TryGetValue(enemy, out int had);
                if (had >= most) continue;
                to.y = 0f;
                if (to.magnitude - EnemyBody.Radius > far || (to.sqrMagnitude > 0.04f && Vector3.Angle(way, to) > Mathf.Abs(CarouselStep) * 0.5f + 1f)) continue;
                spun[enemy] = had + 1;
                Pierce(enemy, Away(enemy), blow, 0);
                victims++;
            }
            lines.Shot(weapons.Gun, Muzzle, here + way * (far + 2f) + Vector3.up * 1.1f);
            return victims;
        }

        // ───────── Гильотина ─────────

        /// <summary>Клинок вошёл в землю. Кого уже задел сам удар, тех волна не трогает.</summary>
        private void Surges(Blow blow, Vector3 ahead)
        {
            if (upgrades == null || upgrades.Wave <= 0f) return;
            var surge = new Surge { At = transform.position + ahead, Way = ahead, Damage = blow.damage, Left = blow.crack - 1f + upgrades.Wave };
            surge.Hit.UnionWith(hurt);
            surge.Arch = MakeArch();
            surges.Add(surge);
        }

        /// <summary>
        /// Дуга поперёк пути, выше голов: иначе за толпой волны не видно. Цвет тот же, что у следа клинка, концы сходят на нет.
        /// </summary>
        private Transform MakeArch()
        {
            const int Steps = 20;
            if (archShape == null)
            {
                var points = new Vector3[(Steps + 1) * 2];
                var faces = new List<int>();
                for (int i = 0; i <= Steps; i++)
                {
                    float angle = Mathf.PI * i / Steps, rise = Mathf.Sin(angle), thick = 0.34f * rise;
                    // Верх чуть отстаёт от низа: дуга наклонена, будто её тянет вперёд земля.
                    points[i * 2] = new Vector3(-Mathf.Cos(angle), rise, -0.35f * rise);
                    points[i * 2 + 1] = new Vector3(-Mathf.Cos(angle) * (1f - thick * 0.5f), rise * (1f - thick), -0.35f * rise);
                    if (i == 0) continue;
                    int a = i * 2 - 2;
                    faces.AddRange(new[] { a, a + 1, a + 2, a + 2, a + 1, a + 3, a + 2, a + 1, a, a + 3, a + 1, a + 2 }); // с обеих сторон
                }
                archShape = new Mesh { name = "Волна", vertices = points, triangles = faces.ToArray() };
                archShape.RecalculateBounds();
                archLook = new Material(Shader.Find("Musou/HD Unlit"));
                archLook.SetColor("_UnlitColor", new Color(1f, 0.42f, 0.46f));
            }
            var arch = new GameObject("Волна «Гильотины»", typeof(MeshFilter), typeof(MeshRenderer));
            arch.GetComponent<MeshFilter>().sharedMesh = archShape;
            var view = arch.GetComponent<MeshRenderer>();
            view.sharedMaterial = archLook;
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return arch.transform;
        }

        /// <summary>Кадр волны. false — кончилась: пробежала своё, упёрлась в стену или дошла до края.</summary>
        private bool Roll(Surge surge, float dt)
        {
            float step = Mathf.Min(waveSpeed * dt, surge.Left);
            Vector3 from = surge.At, to = from + surge.Way * step;
            if (Physics.Raycast(from + Vector3.up * 0.8f, surge.Way, out RaycastHit wall, step + 0.3f, 1, QueryTriggerInteraction.Ignore) && !wall.collider.CompareTag("Player")) return false;
            if (!Physics.Raycast(to + Vector3.up * 1.2f, Vector3.down, out RaycastHit floor, 3f, 1, QueryTriggerInteraction.Ignore)) return false;
            if (!floor.collider.CompareTag("Player")) to.y = floor.point.y;
            surge.At = to;
            surge.Left -= step;
            surge.Age += dt;
            // Встаёт из земли за миг и под конец туда же уходит.
            float grown = Mathf.Min(surge.Age / 0.08f, surge.Left / 2.5f, 1f);
            surge.Arch.SetPositionAndRotation(to, Quaternion.LookRotation(surge.Way));
            surge.Arch.localScale = new Vector3(waveWide * 1.15f, 2.7f * grown, 1f);

            float wide = waveWide + EnemyBody.Radius;
            if (crowd != null) crowd.Wake(from, to, wide);
            for (int i = EnemyBody.All.Count - 1; i >= 0; i--)
            {
                EnemyBody enemy = EnemyBody.All[i];
                if (!enemy.CanBeHit || surge.Hit.Contains(enemy)) continue;
                Vector3 offset = enemy.transform.position - from;
                if (Mathf.Abs(offset.y) > 1.8f) continue;
                offset.y = 0f;
                float along = Vector3.Dot(offset, surge.Way);
                Vector3 aside = offset - surge.Way * along;
                if (along < -0.3f || along > step + EnemyBody.Radius || aside.magnitude > wide) continue;
                surge.Hit.Add(enemy);
                Vector3 way = (surge.Way + aside * 0.5f).normalized;
                bool alive = enemy.IsAlive;
                enemy.TakeHit(way, surge.Damage, waveForce.x, waveForce.y, 0f);
                bool killed = alive && !enemy.IsAlive;
                string move = series[series.Length - 1].name;
                Transform rest = killed ? EnemyPieces.Cut(enemy, move, 0, way, waveForce.x, waveForce.y, 0f) : null;
                BloodFx.Wound(move, 0, rest != null ? rest : enemy.transform, way, killed && rest == null, 0f);
                landed++;
            }

            surge.Dust -= step;
            if (surge.Dust <= 0f)
            {
                surge.Dust += DustEvery;
                Vector3 side = Vector3.Cross(Vector3.up, surge.Way);
                DustFx.Kick(to + side * (waveWide * 0.4f), -surge.Way * 13f - side * 5f, 1.2f);
                DustFx.Kick(to - side * (waveWide * 0.4f), -surge.Way * 13f + side * 5f, 1.2f);
            }
            return surge.Left > 0.01f;
        }
    }
}
