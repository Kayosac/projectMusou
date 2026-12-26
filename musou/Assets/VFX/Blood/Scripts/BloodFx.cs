using UnityEngine;
using UnityEngine.SceneManagement;

namespace Musou
{
    /// <summary>
    /// Кровь в игре. Ставить в сцену ничего не нужно: появляется сама при первом ударе.
    /// Бой зовёт Swing, Wound и Fall, всё остальное настраивается в книге крови (Resources/BloodBook).
    /// Любой эффект можно пустить и напрямую: BloodFx.Play(эффект, где, куда).
    /// </summary>
    [DefaultExecutionOrder(1002)] // после боя, толпы и кусков тел: кровь появляется в тот же кадр, а следы едут за костями без отставания
    public sealed class BloodFx : MonoBehaviour
    {
        private static BloodFx instance;
        private static bool missing;

        private BloodBook book;
        private BloodSystem system;
        private PlayerController hero;
        private Vector3 lastStep;
        private int wounds, woundsFrame, warm, met;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget()
        {
            instance = null;
            missing = false;
        }

        /// <summary>Готовимся на загрузке сцены, где есть чем рубить. Иначе первый удар платил бы за всё сразу.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Prepare()
        {
            SceneManager.sceneLoaded -= Opened;
            SceneManager.sceneLoaded += Opened;
            Opened(default, default);
        }

        private static void Opened(Scene scene, LoadSceneMode mode)
        {
            if (FindFirstObjectByType<PlayerCombat>() != null) Get();
        }

        public static BloodSystem Live => Get() ? instance.system : null;
        public static BloodBook Book => Get() ? instance.book : null;

        private static bool Get()
        {
            if (instance != null) return true;
            if (missing || !Application.isPlaying) return false;
            var found = Resources.Load<BloodBook>("BloodBook");
            if (found == null || found.strandShader == null)
            {
                missing = true;
                Debug.LogWarning("[Blood] Нет книги крови. Меню Musou → Blood → Собрать заново");
                return false;
            }
            var host = new GameObject("Кровь");
            instance = host.AddComponent<BloodFx>();
            instance.Open(found);
            return true;
        }

        private void Open(BloodBook found)
        {
            book = found;
            hero = FindFirstObjectByType<PlayerController>();
            Vector3 at = hero != null ? hero.transform.position : Vector3.zero;
            system = new BloodSystem(book, at);
            lastStep = at;
            system.Prepare(at, hero != null ? hero.transform : null);
            if (hero != null) system.Marks.SetHero(hero.transform);
        }

        private void OnDestroy()
        {
            system?.Dispose();
            if (instance == this) instance = null;
        }

        /// <summary>Удар задел хотя бы одного: кровь срывается с клинка.</summary>
        public static void Swing(string move, int blow, Transform from, float freeze)
        {
            if (!Get()) return;
            BloodMove m = instance.book.Find(move, blow);
            instance.system.Play(m.swing, from.position + Vector3.up * m.swingHeight, Flat(from.forward), null, freeze);
        }

        /// <param name="way">Куда сносит врага, по земле.</param>
        /// <param name="killed">Этот удар его убил.</param>
        public static void Wound(string move, int blow, Transform body, Vector3 way, bool killed, float freeze)
        {
            if (!Get()) return;
            BloodFx fx = instance;
            if (fx.woundsFrame != Time.frameCount)
            {
                fx.woundsFrame = Time.frameCount;
                fx.wounds = 0;
            }
            float power = fx.wounds++ < fx.book.fullWounds ? 1f : 0.45f; // дальним рядам толпы меньше
            fx.system.Wound(fx.book.Find(move, blow), body, way, killed, freeze, power);
            if (fx.hero != null)
            {
                // Чем ближе рубит, тем больше прилетает ей самой.
                float near = Mathf.Clamp01(1.4f - Vector3.Distance(fx.hero.transform.position, body.position) * 0.3f);
                fx.system.Marks.SplashOn(fx.hero.transform, body.position + Vector3.up * 1.2f, near * (killed ? 0.9f : 0.5f));
                fx.system.Marks.Bloody(fx.hero.transform, 0.22f);
            }
            if (fx.wounds <= fx.book.fullWounds) fx.SplashNeighbours(body, way); // в большой свалке хватит соседей первых раненых
        }

        /// <summary>Брызги на тех, кто стоит за раненым.</summary>
        private void SplashNeighbours(Transform body, Vector3 way)
        {
            int left = 2;
            Vector3 at = body.position;
            for (int i = 0; i < EnemyBody.All.Count; i++) // foreach по этому списку сорит в память
            {
                EnemyBody other = EnemyBody.All[i];
                if (other.IsGone || other.transform == body) continue;
                Vector3 to = other.transform.position - at;
                float distance = to.sqrMagnitude;
                if (distance > 2.6f * 2.6f || Vector3.Dot(to, way) < 0f) continue;
                system.Marks.SplashOn(other.transform, body.position + Vector3.up * 1.2f, 0.4f);
                if (--left <= 0) return;
            }
        }

        /// <summary>Отмыть тело или героиню вместе с клинком: возвращение на базу, стряхнула кровь.</summary>
        public static void Wash(Transform body)
        {
            if (instance != null) instance.system.Marks.Wash(body);
        }

        /// <summary>Новая вылазка: на новой карте нет крови с прошлой.</summary>
        public static void Dry()
        {
            if (instance != null) instance.system.Dry();
        }

        /// <summary>Тело упало на землю.</summary>
        public static void Fall(Vector3 at, Vector3 way, bool dead)
        {
            if (Get()) instance.system.Play(instance.book.bodyFall, at, Flat(way), null, 0f, dead ? 1f : 0.35f);
        }

        /// <summary>Любой эффект где угодно. Кровь летит вдоль way.</summary>
        public static void Play(BloodEffect effect, Vector3 at, Vector3 way, Transform follow = null, float freeze = 0f)
        {
            if (Get()) instance.system.Play(effect, at, way.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(way) : Quaternion.identity, follow, freeze);
        }

        /// <summary>Сколько крови под точкой: 0 сухо, от 0,5 лужа. Пригодится звуку шагов.</summary>
        public static float WetAt(Vector3 at) => instance != null ? instance.system.Map.WetAt(at) : 0f;

        /// <summary>Середины луж не дальше radius от места.</summary>
        public static void Pools(Vector3 at, float radius, System.Collections.Generic.List<Vector3> into)
        {
            if (instance != null) instance.system.Map.Pools(at, radius, into);
        }

        /// <summary>Лужи вокруг места уходят в землю за столько секунд: шипы забирают кровь себе.</summary>
        public static void Drink(Vector3 at, float radius, float seconds)
        {
            if (instance != null) instance.system.Map.DrinkUp(at, radius, seconds);
        }

        private static Quaternion Flat(Vector3 way)
        {
            way.y = 0f;
            return way.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(way) : Quaternion.identity;
        }

        private void Update()
        {
            if (system == null)
            {
                Destroy(gameObject); // скрипты пересобрали посреди игры: этот экземпляр всё забыл, новый появится со следующим ударом
                return;
            }
            system.Begin(WorldTime.DeltaTime); // после «Сквозь» капли висят в воздухе вместе с врагами
        }

        private void LateUpdate()
        {
            if (system == null) return;
            Vector3 centre = hero != null ? hero.transform.position : transform.position;
            system.Map.Follow(centre);
            if (hero != null) Steps(centre);
            MeetNext();
            system.Finish();
            system.Draw(centre, warm < 3);
            if (warm < 3) system.Marks.Warm(centre + Vector3.up, ++warm < 3);
        }

        /// <summary>Знакомимся с врагами по одному за кадр, чтобы удар по толпе не разбирал двадцать скелетов разом.</summary>
        private void MeetNext()
        {
            int count = EnemyBody.All.Count;
            for (int i = 0; i < 8 && i < count; i++)
            {
                EnemyBody next = EnemyBody.All[met++ % count];
                if (next != null && system.Marks.Meet(next.transform)) return;
            }
        }

        private void Steps(Vector3 at)
        {
            if (book.step == null || hero.IsAirborne) return;
            Vector3 gone = at - lastStep;
            gone.y = 0f;
            if (gone.sqrMagnitude < 1.7f * 1.7f) return;
            lastStep = at;
            if (hero.PlanarVelocity.magnitude > 4f && system.Map.WetAt(at) > 0.5f)
            {
                system.Play(book.step, at + Vector3.up * 0.05f, Flat(gone));
                system.Marks.SplashOn(hero.transform, at - Vector3.up * 0.4f, 0.25f);
            }
        }
    }
}
