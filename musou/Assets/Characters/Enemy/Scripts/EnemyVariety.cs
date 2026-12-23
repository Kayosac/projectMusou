using System;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Чтобы враги не двигались одинаково: у каждого свой айдл и бег, а удар, вздрагивание, полёт с падением,
    /// смерть и появление каждый раз выпадают заново. Половина вариантов зеркальные.
    /// Вариант состояния, которое сейчас играет, не меняется никогда: поза бы прыгнула.
    /// Список вариантов сюда пишет EnemySetup, руками не править.
    /// </summary>
    [DefaultExecutionOrder(10)] // после EnemyBody: он в этом же кадре может сбросить аниматор
    public sealed class EnemyVariety : MonoBehaviour
    {
        /// <summary>Разовое действие: вариант выбирает целое число в параметре. Полёт, падение и подъём делят один номер.</summary>
        [Serializable]
        public struct OneShot
        {
            public string parameter;
            public string[] states;
            public int kinds;
        }

        /// <summary>Айдл или бег. Нулевой вариант в центре дерева, остальные по кругу, поэтому к любому можно перейти плавно.</summary>
        [Serializable]
        public struct Gait
        {
            public string x, y;
            public int kinds;
        }

        private const float EaseIn = 1.5f, EdgeFade = 1.8f, EdgeMargin = 0.9f;
        private static readonly int VariedId = Animator.StringToHash("Varied");

        [SerializeField] private OneShot[] actions = new OneShot[0];
        [SerializeField] private Gait[] gaits = new Gait[0];

        private static Transform hero;
        private static float edge;
        private static int edgeFrame = -1;

        private Animator animator;
        private EnemyBody body;
        private EnemyCrowd crowd;
        private int[] parameterIds, kinds, gaitX, gaitY;
        private int[][] stateIds;
        private bool[] playing;
        private Vector2[] directions;
        private float share;

        private void Awake()
        {
            animator = GetComponentInChildren<Animator>();
            body = GetComponent<EnemyBody>();
            crowd = GetComponentInParent<EnemyCrowd>();
            parameterIds = Array.ConvertAll(actions, a => Animator.StringToHash(a.parameter));
            stateIds = Array.ConvertAll(actions, a => Array.ConvertAll(a.states, Animator.StringToHash));
            kinds = new int[actions.Length];
            playing = new bool[actions.Length];
            gaitX = Array.ConvertAll(gaits, g => Animator.StringToHash(g.x));
            gaitY = Array.ConvertAll(gaits, g => Animator.StringToHash(g.y));
            directions = new Vector2[gaits.Length];
        }

        private void Update()
        {
            // Тело ждёт в запасе у толпы, или поза в этом кадре не меняется.
            if (!animator.enabled) return;
            bool led = crowd != null && body != null && body.Led;
            // Animator.Rebind() возвращает Varied в false. Это и есть «новая жизнь»: всё выпадает заново.
            bool reborn = !animator.GetBool(VariedId);
            if (reborn) Begin(led);
            Pick(reborn);

            share = Mathf.MoveTowards(share, 1f, EaseIn * (body != null ? body.PoseSeconds : Time.deltaTime));
            if (led) share = Mathf.Min(share, NearShare());
            for (int i = 0; i < gaits.Length; i++)
            {
                animator.SetFloat(gaitX[i], directions[i].x * share);
                animator.SetFloat(gaitY[i], directions[i].y * share);
            }
        }

        private void Begin(bool led)
        {
            animator.SetBool(VariedId, true);
            // Толпа отдаёт врага в общей позе, к своей походке он приходит плавно.
            share = led ? 0f : 1f;
            for (int i = 0; i < gaits.Length; i++)
            {
                int kind = UnityEngine.Random.Range(0, gaits[i].kinds);
                directions[i] = kind == 0 ? Vector2.zero : Direction(kind, gaits[i].kinds);
            }
        }

        /// <summary>Место варианта в дереве. Этой же формулой его расставляет EnemySetup.</summary>
        public static Vector2 Direction(int kind, int kinds)
        {
            float angle = Mathf.PI * 2f * (kind - 1) / (kinds - 1);
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        /// <summary>Каждому действию, которое доиграло, сразу готовит вариант на следующий раз.</summary>
        private void Pick(bool all)
        {
            int now = animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
            int next = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0).shortNameHash : now;
            for (int i = 0; i < kinds.Length; i++)
            {
                bool active = Array.IndexOf(stateIds[i], now) >= 0 || Array.IndexOf(stateIds[i], next) >= 0;
                if (!active && (all || playing[i]))
                {
                    kinds[i] = (kinds[i] + UnityEngine.Random.Range(1, actions[i].kinds)) % actions[i].kinds;
                    animator.SetFloat(parameterIds[i], kinds[i]);
                }
                playing[i] = active;
            }
        }

        /// <summary>
        /// Дальняя толпа запечена с одним айдлом и одним бегом. У границы, где живого врага сменяет готовый меш,
        /// своя походка сходит на нет, и подмены не видно.
        /// </summary>
        private float NearShare()
        {
            if (crowd.View == null || crowd.View.LivePuppets >= crowd.Count) return 1f; // живые все, подменять некого
            if (edgeFrame != Time.frameCount)
            {
                edgeFrame = Time.frameCount;
                if (hero == null)
                {
                    var player = FindFirstObjectByType<PlayerController>();
                    if (player != null) hero = player.transform;
                }
                edge = 0f;
                if (hero != null)
                    foreach (EnemyBody other in EnemyBody.All)
                        if (other.Led && !other.IsBusy) edge = Mathf.Max(edge, Vector3.Distance(other.transform.position, hero.position));
            }
            if (hero == null) return 1f;
            return Mathf.Clamp01((edge - EdgeMargin - Vector3.Distance(transform.position, hero.position)) / EdgeFade);
        }
    }
}
