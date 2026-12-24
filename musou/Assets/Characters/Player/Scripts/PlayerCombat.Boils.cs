using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Нарывы: надувшийся нарост лопается от прицельного выстрела. Хозяина разрывает на куски, всех вокруг расшвыривает кровавой волной.
    /// Только от выстрела из прицела: остальные удары, роботы и сама волна чужие нарывы не трогают, поэтому цепочек не бывает.
    /// Кто с нарывом и где он, знает EnemyBoil, как он выглядит и как часто надувается — EnemyFlesh.asset.
    /// </summary>
    public sealed partial class PlayerCombat
    {
        [Header("Нарыв: взрыв от прицельного выстрела")]
        [SerializeField, Tooltip("Reach — радиус волны, м. Push и Lift — у самого взрыва, к краю слабее. Урон достаётся соседям, хозяин гибнет всегда")]
        private Blow boilBlast = new Blow { reach = 4.5f, arc = 360f, damage = 1, push = 15f, lift = 8f, freeze = 0.12f };
        [SerializeField, Range(0f, 1f), Tooltip("Сколько от силы остаётся на краю волны")] private float boilEdge = 0.45f;
        [SerializeField, Tooltip("С какой скоростью волна расходится, м/с мира. В прицеле мир вязнет, и её видно")] private float boilSpeed = 24f;
        [SerializeField, Tooltip("Насколько можно промазать мимо шара, м. На каждые 10 м до врага прибавляется ещё 5 см")] private float boilSlack = 0.05f;

        /// <summary>Имя взрыва для камеры.</summary>
        public const string BoilBurst = "Boil_Burst";
        private const float BoilShakes = 25f; // дальше этого камера взрыва не чувствует, м

        private struct Boil
        {
            public EnemyBody Host;
            public Vector3 At;
            public float Size, Far;
        }

        private sealed class Blast
        {
            public readonly HashSet<EnemyBody> Hit = new HashSet<EnemyBody>();
            public Vector3 At, Way;
            public float Front;
        }

        private readonly List<Boil> boils = new List<Boil>();
        private readonly List<Blast> blasts = new List<Blast>();

        /// <summary>Сколько нарывов уже лопнуло. Для проверок и счётчиков.</summary>
        public int Burst { get; private set; }

        /// <summary>
        /// Собирает надувшиеся нарывы под прицелом, ближний первым. Считается то, что игрок видит в перекрестии: луч идёт из середины экрана,
        /// заслонённые не в счёт. Поэтому обычно лопается один, хотя сама пуля пробивает всех до стены. Дальних врагов перед этим оживляет.
        /// </summary>
        private bool Sighted(out Vector3 at)
        {
            Vector3 from = aim.From, way = aim.Way;
            boils.Clear();
            if (crowd != null) crowd.Wake(from, way, aim.Far, 0.4f);
            for (int i = 0; i < EnemyBody.All.Count; i++)
            {
                EnemyBody enemy = EnemyBody.All[i];
                if (!enemy.CanBeHit) continue;
                Vector3 to = enemy.transform.position + Vector3.up * enemy.transform.localScale.y - from;
                float along = Mathf.Clamp(Vector3.Dot(to, way), 0f, aim.Far);
                if ((to - way * along).sqrMagnitude > 2f * 2f || !EnemyBoil.Find(enemy, out Vector3 spot, out float size)) continue;
                to = spot - from;
                along = Vector3.Dot(to, way);
                if (along < 0f || along > aim.Far + size || (to - way * along).magnitude > size + boilSlack + along * 0.005f) continue;
                if (!EnemyBoil.IsHidden(from, way, along)) boils.Add(new Boil { Host = enemy, At = spot, Size = size, Far = along });
            }
            boils.Sort((a, b) => a.Far.CompareTo(b.Far));
            at = boils.Count > 0 ? boils[0].At : default;
            return boils.Count > 0;
        }

        private void Pop(Boil boil, Vector3 way)
        {
            EnemyBody host = boil.Host;
            Vector3 feet = host.transform.position;
            host.TakeHit(way, Mathf.Max(host.Health, 1), 0f, 0f, 0f);
            if (!EnemyPieces.Burst(host, boil.At, boilBlast.push * 0.5f)) host.Shatter();
            Burst++;
            landed++;

            var ground = new Vector3(boil.At.x, feet.y, boil.At.z);
            if (Physics.Raycast(boil.At, Vector3.down, out RaycastHit floor, 6f, 1, QueryTriggerInteraction.Ignore) && !floor.collider.CompareTag("Player")) ground.y = floor.point.y;
            var blast = new Blast { At = ground, Way = way };
            blast.Hit.Add(host);
            blasts.Add(blast);
            if (crowd != null) crowd.Wake(ground - way * 0.1f, ground + way * 0.1f, boilBlast.reach);

            EnemyFlesh look = EnemyFlesh.Book;
            if (look.burst != null) BloodFx.Play(look.burst, boil.At, way);
            DustFx.Ring(ground, Vector3.zero, 2.2f);
            float far = Vector3.Distance(transform.position, ground);
            BloodSystem blood = BloodFx.Live;
            if (blood != null)
                for (int i = 0; i < 3; i++) blood.Marks.SplashOn(transform, boil.At, Mathf.Clamp01(1.3f - far * 0.2f));
            if (far < BoilShakes) Touch(BoilBurst, 0, 1);
        }

        /// <summary>Волны идут сами, даже пока она в хитстопе и в воздухе.</summary>
        private void Roll(float dt)
        {
            if (dt <= 0f) return;
            for (int i = blasts.Count - 1; i >= 0; i--)
                if (!Spread(blasts[i], dt * WorldTime.Pace)) blasts.RemoveAt(i);
        }

        /// <summary>Кадр волны: достаёт каждого по разу, сбивает с ног и отбрасывает от взрыва. false — разошлась.</summary>
        private bool Spread(Blast blast, float dt)
        {
            blast.Front += boilSpeed * dt;
            float wide = boilBlast.reach, front = Mathf.Min(blast.Front, wide);
            BloodSystem blood = BloodFx.Live;
            for (int i = EnemyBody.All.Count - 1; i >= 0; i--)
            {
                EnemyBody enemy = EnemyBody.All[i];
                if (!enemy.CanBeHit || blast.Hit.Contains(enemy)) continue;
                Vector3 to = enemy.transform.position - blast.At;
                if (Mathf.Abs(to.y) > 3f) continue;
                to.y = 0f;
                float far = to.magnitude;
                if (far - EnemyBody.Radius > front) continue;
                blast.Hit.Add(enemy);
                Vector3 way = far > 0.05f ? to / far : blast.Way;
                float power = Mathf.Lerp(1f, boilEdge, far / Mathf.Max(wide, 0.1f));
                bool alive = enemy.IsAlive;
                enemy.TakeHit(way, boilBlast.damage, boilBlast.push * power, boilBlast.lift * power, 0f);
                if (alive && !enemy.IsAlive) BloodFx.Wound("Air_Slam", 0, enemy.transform, way, true, 0f);
                else if (blood != null) blood.Marks.SplashOn(enemy.transform, blast.At + Vector3.up * 1.2f, 0.9f);
                landed++;
            }
            return blast.Front < wide;
        }
    }
}
