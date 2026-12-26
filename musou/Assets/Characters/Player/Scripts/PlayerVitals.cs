using System;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Материальность и здоровье. Время съедает материальность, враги бьют по здоровью. На нулевой материальности тает и здоровье,
    /// но это ещё не смерть: убийства её поднимают. Само здоровье не восстанавливается. Диздок, раздел «Материальность и здоровье».
    /// Числа лежат на Player.prefab и у каждого персонажа могут быть свои.
    /// Черноту и лепестки на героине рисует PlayerFade, шкалы — VitalsHud, падение и смерть играет PlayerReel.
    /// </summary>
    [DefaultExecutionOrder(8)] // после врагов: их удары этого кадра уже посчитаны
    public sealed class PlayerVitals : MonoBehaviour
    {
        [SerializeField, Tooltip("Выключить, чтобы спокойно гонять тестовый уровень: ничего не тает, удары не ранят. В игре это F3")] private bool mortal = true;

        [Header("Материальность, доли от полной")]
        [SerializeField, Tooltip("За сколько секунд тает целиком: в начале вылазки и потом")] private Vector2 fadeTime = new Vector2(60f, 25f);
        [SerializeField, Tooltip("К какой минуте вылазки доходит до второго числа")] private float fadeMinutes = 15f;
        [SerializeField, Range(0f, 1f), Tooltip("Возвращает убийство базового врага. За снесённых телом не возвращается")] private float perKill = 0.0015f;
        [SerializeField, Range(0f, 1f), Tooltip("Возвращает убийство крупного врага")] private float perBig = 0.15f;
        [SerializeField, Range(0f, 1f), Tooltip("Возвращает уклонение «Сквозь»")] private float perSlip = 0.1f;
        [SerializeField, Range(0f, 1f), Tooltip("Отнимает падение в разрыв")] private float perFall = 0.2f;
        [SerializeField, Tooltip("Во сколько раз быстрее тает в прицеле. Время настоящее, а не замедленное")] private float aimRate = 3f;

        [Header("Здоровье")]
        [SerializeField, Tooltip("На сколько ударов базового врага его хватает")] private float blows = 20f;
        [SerializeField, Tooltip("Удар крупного врага, в обычных ударах")] private float bigBlow = 4f;
        [SerializeField, Tooltip("За сколько секунд тает целиком, пока материальность на нуле")] private float starveTime = 20f;
        [SerializeField, Range(0f, 1f), Tooltip("Возвращает хилка с крупного врага")] private float perHeal = 0.15f;
        [SerializeField, Range(0f, 1f), Tooltip("Возвращает пройденное испытание")] private float perTrial = 1f / 3f;

        private PlayerCombat combat;
        private PlayerDash dash;
        private PlayerCharges charges;
        private Vector3 home;
        private Quaternion facing;
        private bool ended;
        private float moreBlows;

        /// <summary>От 0 до 1.</summary>
        public float Materiality { get; private set; } = 1f;
        /// <summary>От 0 до 1.</summary>
        public float Health { get; private set; } = 1f;
        public bool IsDead { get; private set; }
        /// <summary>Сколько секунд идёт вылазка.</summary>
        public float RunTime { get; private set; }
        public bool Mortal { get => mortal; set => mortal = value; }
        /// <summary>На сколько ударов базового врага хватает здоровья, пока Sting равен единице. Без карточки «Живучесть».</summary>
        public float Blows => blows;
        /// <summary>«Живучесть»: ещё на столько ударов. Прибавленное здоровье сразу целое. Ставит PlayerPerks.</summary>
        public float MoreBlows
        {
            get => moreBlows;
            set
            {
                float was = blows + moreBlows, now = Mathf.Max(blows + value, 1f);
                moreBlows = value;
                if (!IsDead) Health = Mathf.Clamp01((Health * was + Mathf.Max(now - was, 0f)) / now);
            }
        }
        /// <summary>«Плотность»: материальность тает на столько секунд дольше. Ставит PlayerPerks.</summary>
        public float MoreFade { get; set; }
        /// <summary>Во сколько раз больнее обычного бьют враги. Ставит уровень.</summary>
        public float Sting { get; set; } = 1f;
        /// <summary>Сколько раз за вылазку ещё встанет вместо смерти. Ставит модуль базы, см. BaseGear.</summary>
        public int Lives { get; set; }
        /// <summary>С чем тогда встаёт: здоровье и материальность, доли от полных.</summary>
        public Vector2 RiseWith { get; set; } = new Vector2(1f / 3f, 0.5f);
        /// <summary>Какую долю здоровья возвращает испытание. Пусто — своё число. Ставит модуль базы, см. BaseGear.</summary>
        public float? Cure { get; set; }
        /// <summary>Какую долю материальности возвращает убийство базового врага.</summary>
        public float PerKill => perKill;

        /// <summary>Здоровье кончилось. Дальше PlayerReel играет смерть и зовёт End.</summary>
        public event Action Died;
        /// <summary>Здоровье кончилось, но она встала вместо смерти. PlayerReel роняет её и поднимает, ShoreRun раскидывает толпу.</summary>
        public event Action Rose;
        /// <summary>Вылазка началась: всё снова целое.</summary>
        public event Action Began;
        /// <summary>Вылазка кончилась смертью. Уровень, который умеет собрать новую карту, делает это и зовёт Begin. Если никто не взялся, она встаёт там, где начинала.</summary>
        public event Action Ended;

        private void Awake()
        {
            combat = GetComponent<PlayerCombat>();
            dash = GetComponent<PlayerDash>();
            charges = GetComponent<PlayerCharges>();
        }

        private void Start()
        {
            home = transform.position;
            facing = transform.rotation;
        }

        private void OnEnable()
        {
            EnemyBody.Killed += OnKill;
            if (dash != null) dash.Slipped += OnSlip;
        }

        private void OnDisable()
        {
            EnemyBody.Killed -= OnKill;
            if (dash != null) dash.Slipped -= OnSlip;
        }

        private void Update()
        {
            if (ended)
            {
                ended = false;
                if (Ended != null) Ended();
                else Return();
                return;
            }
            // Героиня живёт в обычном времени, даже когда мир вязнет: поэтому Time, а не WorldTime.
            float dt = Time.deltaTime;
            if (IsDead || !mortal || dt <= 0f) return;
            RunTime += dt;
            float whole = Mathf.Lerp(fadeTime.x, fadeTime.y, RunTime / Mathf.Max(fadeMinutes * 60f, 1f)) + MoreFade;
            bool aims = combat != null && combat.IsAiming;
            Materiality = Mathf.Max(Materiality - dt / Mathf.Max(whole, 0.1f) * (aims ? aimRate : 1f), 0f);
            if (Materiality <= 0f) Harm(dt / Mathf.Max(starveTime, 0.1f));
        }

        private void OnKill(EnemyBody enemy)
        {
            if (enemy.IsBig) Heal.Drop(enemy.transform.position);
            if (enemy.KilledBy != HitBy.Body) Restore(enemy.IsBig ? perBig : perKill);
        }

        private void OnSlip(EnemyBody enemy) => Restore(perSlip);

        private void Restore(float share)
        {
            if (!IsDead) Materiality = Mathf.Min(Materiality + share, 1f);
        }

        private void Mend(float share)
        {
            if (!IsDead) Health = Mathf.Min(Health + share, 1f);
        }

        private void Harm(float share)
        {
            if (IsDead || !mortal) return;
            Health -= share;
            if (Health > 0.0001f) return; // двадцать ударов по 1/20 не складываются ровно в единицу
            if (Lives > 0)
            {
                Lives--;
                (Health, Materiality) = (RiseWith.x, RiseWith.y);
                Rose?.Invoke();
                return;
            }
            Health = 0f;
            IsDead = true;
            Died?.Invoke();
        }

        /// <summary>По ней попали.</summary>
        public void TakeBlow(bool big) => Harm((big ? bigBlow : 1f) * Sting / Mathf.Max(blows + moreBlows, 1f));

        /// <summary>Перемотать вылазку до этой секунды, для проб: материальность дальше тает так, как к этому времени.</summary>
        public void Hurry(float seconds) => RunTime = Mathf.Max(RunTime, seconds);

        /// <summary>Упала в разрыв, и пустота её выбросила.</summary>
        public void Fall()
        {
            if (mortal) Materiality = Mathf.Max(Materiality - perFall, 0f);
        }

        /// <summary>Подобрала хилку. false — здоровье и так полное, пусть лежит.</summary>
        public bool TakeHeal()
        {
            if (IsDead || Health >= 1f) return false;
            Mend(perHeal);
            return true;
        }

        /// <summary>Прошла испытание. Самих испытаний ещё нет, звать отсюда.</summary>
        public void PassTrial() => Mend(Cure ?? perTrial);

        /// <summary>Смерть доиграла. Вылазку перезапускаем со следующего кадра, пока никто не посреди своей работы.</summary>
        public void End() => ended = true;

        /// <summary>Новая вылазка.</summary>
        public void Begin()
        {
            Materiality = Health = 1f;
            RunTime = 0f;
            IsDead = ended = false;
            if (charges != null) charges.Fill();
            Heal.Clear();
            BloodFx.Wash(transform);
            BloodFx.Dry();
            Began?.Invoke();
        }

        private void Return()
        {
            var body = GetComponent<CharacterController>();
            body.enabled = false; // иначе он вернёт её обратно
            transform.SetPositionAndRotation(home, facing);
            body.enabled = true;
            Begin();
            var eye = FindFirstObjectByType<PlayerCamera>();
            if (eye != null) eye.Snap();
        }
    }
}
