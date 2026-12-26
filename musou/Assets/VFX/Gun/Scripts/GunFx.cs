using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Musou
{
    /// <summary>
    /// Огонь пистолета: выстрелы, поджиг о клинок, пламя на стволе, взрыв и горящие враги.
    /// Ставить в сцену ничего не нужно: появляется сам там, где есть PlayerController. Настройки: Resources/Gun.
    /// Код боя зовёт его через StrikeLines (Shot, Burn, Blast). Поджечь что угодно: GunFx.Ignite(объект, секунды).
    /// </summary>
    [DefaultExecutionOrder(110)] // после PlayerWeapons и PlayerFeet: пистолет уже стоит там, где будет на экране
    public sealed partial class GunFx : MonoBehaviour
    {
        private const float HeldStill = 0.12f; // на хитстопе огонь не замирает совсем, а ползёт: так держится первый, самый сильный рисунок

        private struct Shot
        {
            public string strike;
            public Transform gun;
            public Vector3 tip, end;
            public float reach; // больше нуля — летит вдоль ствола, а не в точку
            public bool bounced; // отскочила от врага: огня у ствола нет
        }

        private struct Boom { public Vector3 at; public float radius; }

        private const float OmenAside = 0.17f; // насколько звезда правее и выше середины головы, м

        private sealed class Sign
        {
            public EnemyBody owner;
            public Vector3 at;
            public float ripe, seed;
        }

        private sealed class Torch
        {
            public Transform body;
            public EnemyBody enemy;
            public readonly Transform[] spots = new Transform[3];
            public readonly Vector3[] was = new Vector3[3];
            public float left, total, seed;
            public bool bright; // со светом и заревом
        }

        private static readonly HumanBodyBones[] Spots = { HumanBodyBones.Chest, HumanBodyBones.Head, HumanBodyBones.RightUpperLeg };

        private static GunFx instance;

        private readonly List<Shot> shots = new List<Shot>();
        private readonly List<Boom> booms = new List<Boom>();
        private readonly List<Sign> signs = new List<Sign>();
        private readonly List<Torch> torches = new List<Torch>();
        private GunLook look;
        private GunSystem system;
        private PlayerCombat combat;
        private PlayerWeapons weapons;
        private Animator animator;
        private Vector3 tip, tipWas;
        private bool scraping, kindled, burning;
        private float lit, clock;
        private int warm;
        private IceBreaker breaker;
        private BloodThorns thorns;
        private Shurikens shurikens;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget() => instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Prepare()
        {
            SceneManager.sceneLoaded -= Opened;
            SceneManager.sceneLoaded += Opened;
            Opened(default, default);
        }

        private static void Opened(Scene scene, LoadSceneMode mode)
        {
            if (instance != null) return;
            var player = FindFirstObjectByType<PlayerController>();
            if (player == null) return;
            var found = Resources.Load<GunLook>("Gun");
            if (found == null || found.shader == null)
            {
                Debug.LogWarning("[Gun] Нет настроек огня: Assets/VFX/Gun/Resources/Gun.asset");
                return;
            }
            instance = new GameObject("Огонь").AddComponent<GunFx>();
            instance.Open(found, player);
        }

        private void Open(GunLook found, PlayerController player)
        {
            look = found;
            combat = player.GetComponent<PlayerCombat>();
            weapons = player.GetComponent<PlayerWeapons>();
            animator = player.GetComponentInChildren<Animator>();
            system = new GunSystem(look, transform);
            breaker = new IceBreaker(look);
            thorns = new BloodThorns(look);
            shurikens = new Shurikens(look);
            Listen(player);
        }

        private void OnDestroy()
        {
            Forsake();
            system?.Dispose();
            breaker?.Dispose();
            thorns?.Dispose();
            shurikens?.Dispose();
            if (instance == this) instance = null;
        }

        // ───────── Снаружи ─────────

        /// <summary>Выстрел из руки в точку. tip — срез ствола в осях пистолета. Вид берётся из таблицы по имени текущего удара.</summary>
        public static void Fire(Transform gun, Vector3 tip, Vector3 end)
        {
            if (instance != null) instance.shots.Add(new Shot { strike = instance.Strike, gun = gun, tip = tip, end = end });
        }

        /// <summary>Выстрел туда, куда смотрит ствол, на reach метров.</summary>
        public static void Fire(Transform gun, Vector3 tip, float reach)
        {
            if (instance != null) instance.shots.Add(new Shot { strike = instance.Strike, gun = gun, tip = tip, reach = reach });
        }

        /// <summary>Выстрел из точки в точку.</summary>
        public static void Fire(Vector3 from, Vector3 end)
        {
            if (instance == null) return;
            Transform gun = instance.weapons != null ? instance.weapons.Gun : null;
            // Точка снята до аниматора. Запоминаем её относительно пистолета, чтобы вспышка не отстала от ствола.
            instance.shots.Add(new Shot { strike = instance.Strike, gun = gun, tip = gun != null ? Quaternion.Inverse(gun.rotation) * (from - gun.position) : from, end = end });
        }

        /// <summary>Стреляет не героиня: вид берётся из таблицы по этому имени, а не по её удару.</summary>
        public static void Fire(string look, Transform gun, Vector3 tip, Vector3 end)
        {
            if (instance != null) instance.shots.Add(new Shot { strike = look, gun = gun, tip = tip, end = end });
        }

        /// <summary>Пуля отскочила от одного врага в другого: только след и попадание.</summary>
        public static void Bounce(Vector3 from, Vector3 end)
        {
            if (instance != null) instance.shots.Add(new Shot { strike = "Gun_0", tip = from, end = end, bounced = true });
        }

        /// <summary>Ствол чиркает по клинку. Звать каждый кадр.</summary>
        public static void Scrape() { if (instance != null) instance.scraping = true; }

        /// <summary>На стволе горит огонь. Звать каждый кадр, первый раз сам хлопает.</summary>
        public static void Flame() { if (instance != null) instance.kindled = true; }

        /// <summary>Взрыв. at — точка на земле или над ней, до земли достанет сам. Враги рядом загорятся.</summary>
        public static void Blast(Vector3 at, float radius)
        {
            if (instance != null) instance.booms.Add(new Boom { at = at, radius = radius });
        }

        /// <summary>Поджигает объект: горит seconds секунд и едет вместе с ним.</summary>
        public static void Ignite(Transform body, float seconds)
        {
            if (instance != null && body != null) instance.Light(body, seconds, true);
        }

        /// <summary>Тушит: объект больше не горит.</summary>
        public static void Douse(Transform body)
        {
            if (instance != null) instance.torches.RemoveAll(t => t.body == body);
        }

        /// <summary>
        /// Враг замахнулся: у головы рождается искра и разгорается в тонкую звезду.
        /// Горит, пока ещё можно увернуться: удар дошёл до героини — её уже нет, мимо — вспышка. Звать один раз.
        /// Дальше сам следит за врагом: собьют замах — погаснет.
        /// </summary>
        public static void Omen(EnemyBody owner)
        {
            if (instance == null || instance.look.omen <= 0f) return;
            var sign = new Sign { owner = owner, at = Corner(owner), seed = Random.Range(0.01f, 0.99f) };
            instance.signs.Add(sign);
            instance.system.Sim.OmenBorn(sign.at, instance.look.omen * owner.transform.localScale.y, sign.seed);
        }

        // ───────── Кадр ─────────

        private string Strike => combat != null ? combat.StrikeName : null;

        private void LateUpdate()
        {
            float dt = Time.deltaTime * (animator != null && animator.speed < 0.01f ? HeldStill : 1f), slow = dt * WorldTime.Pace;
            clock += slow;
            system.Tick(dt, slow);

            if (weapons != null && weapons.Gun != null) tip = weapons.Gun.position + weapons.Gun.rotation * PlayerCombat.Muzzle;
            foreach (Shot shot in shots)
            {
                system.Sim.Tone = ToneOf(shot);
                Resolve(shot);
            }
            system.Sim.Tone = 0;
            shots.Clear();
            Smoulder(dt);
            foreach (Boom boom in booms) Resolve(boom);
            booms.Clear();
            Signs(slow);
            Torches(slow);
            Blazes(slow);
            Bodies(slow);
            Uses(dt);
            tipWas = tip;

            Camera eye = Camera.main;
            system.Hero = combat != null ? combat.transform.position + Vector3.up : (Vector3?)null;
            breaker.Tick(slow, combat != null ? combat.transform.position + Vector3.up : transform.position);
            Vector3 heart = combat != null ? combat.transform.position + Vector3.up : transform.position;
            int many = shurikens.Draw(heart, eye != null ? eye.transform.position : transform.position);
            if (many > 0) system.Sim.Hold(heart, 0.12f + 0.2f * Mathf.Clamp01(many / 40f), 5f, GunSim.Steel); // кольцо чуть подсвечивает ближних
            thorns.Draw(slow, combat != null ? combat.transform.position + Vector3.up : transform.position, eye != null ? eye.transform.position : transform.position);
            system.Draw(eye != null ? eye.transform.position : transform.position, warm < 3);
            if (warm < 3) warm++;
        }

        private void Resolve(Shot shot)
        {
            GunShotLook view = look.Find(shot.strike);
            Vector3 from = shot.gun != null ? shot.gun.position + shot.gun.rotation * shot.tip : shot.tip;
            Vector3 barrel = shot.gun != null ? shot.gun.forward : (shot.end - from).normalized;
            Vector3 end = shot.reach > 0f ? from + barrel * shot.reach : shot.end, way = end - from;
            float distance = way.magnitude;
            way = distance > 0.05f ? way / distance : barrel;
            // Огонь бьёт по стволу, а если пуля летит почти туда же, то по пуле.
            if (!shot.bounced) system.Sim.Muzzle(from, Vector3.Angle(way, barrel) < 40f ? way : barrel, view);
            if (view.exit > 0f && !shot.bounced) system.Sim.Exit(from + way * 0.55f, way, view.exit);

            bool stone = Physics.Raycast(from, way, out RaycastHit wall, distance + 0.15f, 1, QueryTriggerInteraction.Ignore) && !wall.collider.CompareTag("Player");
            if (stone) end = wall.point;
            system.Sim.Trace(from, end, view.trace);
            if (stone) system.Sim.Hit(end, wall.normal, 1f, true);
            else if (Struck(end)) system.Sim.Hit(end - way * 0.25f, -way, 1f, false);
        }

        private static bool Struck(Vector3 at)
        {
            foreach (EnemyBody enemy in EnemyBody.All)
            {
                Vector3 to = at - enemy.transform.position;
                if (to.y > -0.5f && to.y < 2.6f * enemy.transform.localScale.y && to.x * to.x + to.z * to.z < 0.5f) return true;
            }
            return false;
        }

        /// <summary>«Занавес»: чиркнула, загорелось, горит на стволе до выстрела.</summary>
        private void Smoulder(float dt)
        {
            Vector3 move = dt > 0.0001f ? (tip - tipWas) / dt : Vector3.zero;
            if (scraping && dt > 0f) system.Sim.Scrape(tip, (Vector3.up * 0.6f - weapons.Gun.forward + move * 0.12f).normalized, dt);
            if (kindled)
            {
                if (!burning) system.Sim.Catch(tip);
                lit = Mathf.MoveTowards(lit, 1f, dt / 0.12f);
                system.Sim.Burn(tip, move, look.barrel, 0.25f + 0.75f * lit, clock, 0.31f, true, dt);
            }
            else lit = 0f;
            burning = kindled;
            kindled = scraping = false;
        }

        private void Resolve(Boom boom)
        {
            Vector3 floor = boom.at;
            if (Physics.Raycast(boom.at + Vector3.up * 0.3f, Vector3.down, out RaycastHit ground, 4f, 1, QueryTriggerInteraction.Ignore) && !ground.collider.CompareTag("Player")) floor = ground.point;
            Vector3 push = floor - tip;
            push.y = 0f;
            system.Sim.Blast(floor, boom.radius * look.blast, push.normalized, system.Lit(floor + Vector3.up * 0.5f));
            if (look.burn <= 0f) return;
            float reach = boom.radius * 1.15f;
            foreach (EnemyBody enemy in EnemyBody.All)
            {
                if (torches.Count >= look.burning) break;
                Vector3 to = enemy.transform.position - floor;
                if (enemy.IsGone || enemy.Buried || to.sqrMagnitude > reach * reach) continue;
                Light(enemy.transform, look.burn * Random.Range(0.75f, 1.25f), true);
            }
        }

        private void Light(Transform body, float seconds, bool bright)
        {
            Torch torch = null;
            foreach (Torch other in torches) if (other.body == body) torch = other;
            if (torch == null) torches.Add(torch = new Torch { body = body, enemy = body.GetComponent<EnemyBody>(), seed = Random.value });
            torch.left = torch.total = Mathf.Max(seconds, 0.05f);
            torch.bright = bright;
            var bones = body.GetComponentInChildren<Animator>();
            for (int i = 0; i < Spots.Length; i++)
            {
                Transform bone = bones != null && bones.isHuman ? bones.GetBoneTransform(Spots[i]) : null;
                torch.spots[i] = bone != null ? bone : body;
                torch.was[i] = torch.spots[i].position;
            }
        }

        private void Signs(float dt)
        {
            for (int i = signs.Count - 1; i >= 0; i--)
            {
                Sign sign = signs[i];
                EnemyBody owner = sign.owner;
                bool here = owner != null && owner.isActiveAndEnabled;
                float size = here ? look.omen * owner.transform.localScale.y : look.omen;
                if (here) sign.at = Corner(owner);
                if (here && owner.IsSwinging)
                {
                    sign.ripe = owner.Ripe;
                    system.Sim.Omen(sign.at, size, owner.HitsIn, owner.OmenFrom, owner.DodgeFrom, owner.WillLand, sign.seed, dt);
                    continue;
                }
                if (here && owner.HasStruck)
                {
                    if (!owner.HasLanded) system.Sim.OmenStrike(sign.at, size, owner.transform.forward, sign.seed);
                }
                else system.Sim.OmenFade(sign.at, size, sign.ripe, sign.seed);
                signs.RemoveAt(i);
            }
        }

        /// <summary>Правый верхний угол головы, каким его видит камера: с какой стороны ни смотри, звезда всегда там.</summary>
        private static Vector3 Corner(EnemyBody owner)
        {
            Camera eye = Camera.main;
            Vector3 right = eye != null ? eye.transform.right : Vector3.right, up = eye != null ? eye.transform.up : Vector3.up;
            return owner.HeadAt + (right + up) * (OmenAside * owner.transform.localScale.y);
        }

        private void Torches(float dt)
        {
            for (int i = torches.Count - 1; i >= 0; i--)
            {
                Torch torch = torches[i];
                torch.left -= dt;
                // Враг ушёл обратно в толпу или под землю: огонь за ним не тянем.
                if (torch.left <= 0f || torch.body == null || !torch.body.gameObject.activeInHierarchy || (torch.enemy != null && (torch.enemy.IsGone || torch.enemy.Buried)))
                {
                    torches.RemoveAt(i);
                    continue;
                }
                float near = Close(torch.body.position, 0.6f), grow = Mathf.Min((torch.total - torch.left) / 0.12f, torch.left / (torch.total * 0.45f), 1f);
                bool hidden = torch.enemy != null && Hidden(torch.enemy);
                for (int k = 0; k < torch.spots.Length; k++)
                {
                    if (torch.spots[k] == null) continue;
                    Vector3 at = torch.spots[k].position, move = dt > 0.0001f ? (at - torch.was[k]) / dt : Vector3.zero;
                    torch.was[k] = at;
                    move = Vector3.ClampMagnitude(move, 14f);
                    if (hidden)
                    {
                        if (k == 0 && torch.bright) system.Sim.Hold(at, 0.5f * grow, 7f, 0);
                        continue;
                    }
                    if (torch.bright) system.Sim.Burn(at - Vector3.up * 0.1f, move, (k == 0 ? 0.95f : 0.62f) * near, grow, clock, torch.seed + k * 0.27f, k == 0, dt);
                    else
                    {
                        system.Sim.Torch(at - Vector3.up * 0.1f, move, (k == 0 ? 1f : 0.7f) * grow * near, clock, torch.seed + k * 0.27f, 0.6f);
                        if (k == 0 && Random.value < dt * 7f) system.Sim.Cinder(at, move);
                    }
                }
            }
        }
    }
}
