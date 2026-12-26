using System;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Орда: толпа становится злее не плавно, а ступенями. Последняя ступень смертельна, но вылазка на ней не кончается, выйти ещё можно.
    /// Здоровье и число врагов не растут ни на одной. Диздок, раздел «Ток, выход и орда». Числа крутятся на ShoreMap, водит её ShoreRun.
    /// </summary>
    public sealed class RunHorde
    {
        [Serializable]
        public struct Stage
        {
            [Tooltip("С какой минуты вылазки. Минута последней ступени — это ноль на таймере")] public float minute;
            [Tooltip("Как быстро бегут, м/с. 0 — как в инспекторе толпы. Обычный бег героини 11, «Разгон» 15, «Пуля» 20")] public float speed;
            [Tooltip("Сколько врагов замахивается сразу. 0 — как в префабе врага")] public int atOnce;
            [Tooltip("Во сколько раз чаще замахиваются")] public float often;
            [Tooltip("За сколько ударов убивают. 0 — как у героини в префабе")] public float blows;
            [Tooltip("С какой скоростью враг бежит за ней, пока замахивается, м/с. 0 — встаёт, и бегущую не достаёт")] public float chase;
            [Range(0f, 1f), Tooltip("Рывок глитча и дрожь, когда ступень наступила")] public float jerk;
        }

        public static Stage[] Default => new[]
        {
            new Stage { minute = 0f, atOnce = 3, often = 1f, blows = 20f },
            new Stage { minute = 5f, atOnce = 5, often = 2f, blows = 20f, jerk = 0.4f },
            new Stage { minute = 10f, speed = 5f, atOnce = 5, often = 2f, blows = 10f, jerk = 0.6f },
            new Stage { minute = 15f, speed = 12f, atOnce = 5, often = 2f, blows = 4f, chase = 12f, jerk = 1f },
        };

        private readonly EnemyCrowd crowd;
        private readonly PlayerVitals vitals;
        private Stage[] stages = Default;

        public RunHorde(EnemyCrowd foes, PlayerVitals hero)
        {
            crowd = foes;
            vitals = hero;
        }

        public Stage[] Stages { get => stages; set => stages = value != null && value.Length > 0 ? value : Default; }
        /// <summary>Номер нынешней ступени, с нуля.</summary>
        public int Now { get; private set; }
        /// <summary>Когда приходит последняя, с.</summary>
        public float Deadline => stages[stages.Length - 1].minute * 60f;

        /// <summary>Когда начнётся следующая ступень, с. Меньше нуля — дальше некуда.</summary>
        public float Next => Now + 1 < stages.Length ? stages[Now + 1].minute * 60f : -1f;

        /// <summary>Звать каждый кадр: числа крутят прямо в игре. Возвращает true в тот кадр, когда наступила новая ступень.</summary>
        public bool Tick(float seconds)
        {
            int at = 0;
            for (int i = 1; i < stages.Length; i++) if (seconds >= stages[i].minute * 60f) at = i;
            bool rose = at > Now;
            Now = at;
            Stage stage = stages[at];
            if (crowd != null) crowd.Haste = stage.speed > 0f ? stage.speed / Mathf.Max(crowd.BaseSpeed, 0.1f) : 1f;
            if (vitals != null) vitals.Sting = stage.blows > 0f ? vitals.Blows / stage.blows : 1f;
            EnemyBody.Fury = new EnemyFury { AtOnce = stage.atOnce, Often = Mathf.Max(stage.often, 0.1f), Chase = stage.chase };
            return rose;
        }

        /// <summary>Насколько сильно рвёт кадр на нынешней ступени.</summary>
        public float Jerk => stages[Mathf.Min(Now, stages.Length - 1)].jerk;

        /// <summary>Вылазка кончилась: толпа снова обычная.</summary>
        public void Calm()
        {
            Now = 0;
            if (crowd != null) crowd.Haste = 1f;
            if (vitals != null) vitals.Sting = 1f;
            EnemyBody.Fury = EnemyFury.Calm;
        }
    }
}
