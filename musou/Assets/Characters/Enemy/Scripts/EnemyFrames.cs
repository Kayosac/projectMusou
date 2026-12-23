using UnityEngine;
using UnityEngine.Playables;

namespace Musou
{
    /// <summary>
    /// Рисованный темп: поза врага меняется несколько раз в секунду и между сменами стоит.
    /// Animator в промежутках выключен, поэтому это ещё и дешевле. Такт общий с толпой, в нём же враг и шагает,
    /// поэтому стопы не едут. Важные мгновения (удар попал, враг получил, упал) показываются сразу, не дожидаясь такта.
    /// </summary>
    public sealed class EnemyFrames
    {
        /// <summary>Поз в секунду. 0 — плавно, как обычно. Ставит толпа из своих настроек.</summary>
        public static float Rate = 12f;
        public static bool Smooth => Rate <= 0f;

        private const double Wrap = 4096.0;
        private static int frame = -1;
        private static float now, before;

        private readonly Animator animator;
        private float owed;
        private bool urgent, ahead;

        /// <summary>Личный сдвиг такта от 0 до 1: вся толпа не должна меняться в один кадр.</summary>
        public float Beat { get; set; }
        /// <summary>В этом кадре поза меняется.</summary>
        public bool Due { get; private set; }
        /// <summary>Сколько секунд мира прошло с прошлой позы. Имеет смысл, пока Due.</summary>
        public float Passed { get; private set; }

        public EnemyFrames(Animator animator)
        {
            this.animator = animator;
            Beat = Random.value;
            urgent = true; // первая поза сразу, иначе на миг видно раскинутые руки
        }

        /// <summary>Такты до этого кадра и сейчас. Идут по настоящему времени: в вязком мире поз столько же, просто ближе друг к другу.</summary>
        public static void Clock(out float from, out float to)
        {
            if (frame != Time.frameCount)
            {
                bool next = frame == Time.frameCount - 1;
                frame = Time.frameCount;
                float last = now;
                now = (float)(Time.timeAsDouble * Rate % Wrap);
                before = next && last <= now ? last : now - Time.deltaTime * Rate;
            }
            from = before;
            to = now;
        }

        /// <summary>Наступил ли в этом кадре такт у того, чей сдвиг beat.</summary>
        public static bool Ticks(float beat)
        {
            if (Smooth) return true;
            Clock(out float from, out float to);
            return Mathf.Floor(to + beat) != Mathf.Floor(from + beat);
        }

        /// <summary>Новая жизнь: прежнего долга нет.</summary>
        public void Reset(float beat)
        {
            Beat = beat;
            owed = 0f;
            urgent = ahead = false;
        }

        /// <summary>
        /// Показать новую позу в ближайшем же кадре, следующий такт отсчитать от неё.
        /// lead: показать чуть вперёд, на полтакта. Так вздрагивание видно сразу, а не только его первый миг.
        /// </summary>
        public void Snap(bool lead)
        {
            urgent = true;
            ahead = lead;
        }

        /// <summary>Звать каждый кадр до Animator, в начале Update. dt — время мира.</summary>
        public void Begin(float dt)
        {
            owed += dt;
            Due = urgent || Ticks(Beat);
            Passed = Mathf.Max(owed, 0f);
        }

        /// <summary>Звать в конце того же Update: за это время могли попросить Snap.</summary>
        public void End()
        {
            float real = Time.deltaTime;
            if (real <= 0f) return;
            Due |= urgent;
            if (animator.enabled != Due) animator.enabled = Due;
            if (!Due) return;
            float step = owed;
            if (urgent && !Smooth)
            {
                if (ahead)
                {
                    step += 0.5f / Rate * WorldTime.Pace;
                    // Переход, начатый триггером, в свой первый расчёт ещё стоит на нуле. Без этого реакция опоздает на такт.
                    animator.Update(0f);
                }
                Clock(out _, out float to);
                Beat = Mathf.Ceil(to) - to;
            }
            urgent = false;
            step = Mathf.Max(step, 0f);
            owed -= step;
            Hasten(step / real);
        }

        /// <summary>
        /// За один кадр Animator проживает весь такт. Не через animator.speed: он растягивает и сдвиг начала в CrossFadeInFixedTime.
        /// </summary>
        private void Hasten(float times)
        {
            PlayableGraph graph = animator.playableGraph;
            if (graph.IsValid() && graph.GetRootPlayableCount() > 0) graph.GetRootPlayable(0).SetSpeed(times);
            else animator.speed = times;
        }

        /// <summary>Хитстоп: поза стоит, время не копится.</summary>
        public void Hold()
        {
            Due = false;
            animator.enabled = false;
        }
    }
}
