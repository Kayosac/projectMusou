using Unity.Cinemachine;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Падение в разрыв: экран уходит в туман, и пустота выбрасывает героиню на ближайший кусок.
    /// Часть материальности за это отнимает PlayerVitals.
    /// </summary>
    [RequireComponent(typeof(ShoreMap))]
    [DefaultExecutionOrder(-5)] // после ввода, до героини и камеры
    public sealed class ShoreFall : MonoBehaviour
    {
        [SerializeField, Tooltip("На сколько метров ниже ближайшего куска экран начинает уходить в туман")] private float mistFrom = 7f;
        [SerializeField, Tooltip("На сколько метров ниже её выбрасывает обратно")] private float depth = 19f;
        [SerializeField, Tooltip("За сколько секунд туман рассеивается")] private float clearing = 0.45f;
        [SerializeField, Tooltip("Из какой дали от места приземления её выбрасывает, м")] private float throwFrom = 7f;
        [SerializeField] private Color mist = new Color(0.62f, 0.65f, 0.67f);

        private ShoreMap map;
        private PlayerController player;
        private PlayerCamera eye;
        private GUIStyle style;
        private float veil;
        private bool help = true;

        /// <summary>Пустота вернула героиню: куда именно.</summary>
        public event System.Action<Vector3> Thrown;
        public int Falls { get; private set; }

        private void Awake()
        {
            map = GetComponent<ShoreMap>();
            player = FindFirstObjectByType<PlayerController>();
            eye = FindFirstObjectByType<PlayerCamera>();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1)) help = !help;
            veil = Mathf.MoveTowards(veil, 0f, Time.deltaTime / clearing);
            if (player == null || player.VerticalSpeed > -4f) return;
            if (map.Living && map.Space.IsTurning) return;
            ShoreMap.Refuge refuge = map.NearestRefuge(player.transform.position);
            // В живом мире низ свой у каждого куска, поэтому глубину меряем от того, который держит её сейчас.
            float below = map.Living ? -map.Space.Current.Home.InverseTransformPoint(player.transform.position).y : refuge.At.y - player.transform.position.y;
            if (below > mistFrom) veil = Mathf.Max(veil, Mathf.InverseLerp(mistFrom, depth - 2f, below));
            if (below > depth) Throw(refuge);
        }

        private void Throw(ShoreMap.Refuge refuge)
        {
            Falls++;
            var combat = player.GetComponent<PlayerCombat>();
            if (combat != null) combat.Leave();
            Vector3 before = player.transform.position;
            if (map.Living)
            {
                // Экран закрыт: ближайший кусок просто становится полом.
                Vector3 at = refuge.Home.InverseTransformPoint(refuge.At), out_ = refuge.Home.InverseTransformDirection(refuge.Out);
                map.Space.Jump(map.Space.Bodies.Find(b => b.Home == refuge.Home));
                refuge.At = refuge.Home.TransformPoint(at);
                refuge.Out = refuge.Home.TransformDirection(out_);
            }
            Vector3 from = refuge.At + refuge.Out * throwFrom + Vector3.up * 0.4f;
            // Время полёта до той же высоты. Если с той стороны что-то висит, роняем прямо сверху.
            float seconds = 2f * player.TakeoffSpeed / 28f;
            Vector3 speed = -refuge.Out * (throwFrom / seconds);
            if (Physics.CheckCapsule(from + Vector3.up * 0.5f, from + Vector3.up * 5f, 0.6f, 1, QueryTriggerInteraction.Ignore))
            {
                from = refuge.At + Vector3.up * 0.6f;
                speed = Vector3.zero;
            }
            map.Move(from, Quaternion.LookRotation(-refuge.Out));
            player.Leap(speed);
            if (eye != null)
            {
                eye.Yaw = Quaternion.LookRotation(-refuge.Out).eulerAngles.y;
                CinemachineCore.OnTargetObjectWarped(eye.Pivot, from - before); // камера переносится вместе с ней, а не летит следом
            }
            veil = 1f;
            if (player.TryGetComponent(out PlayerVitals vitals)) vitals.Fall();
            Thrown?.Invoke(refuge.At);
        }

        /// <summary>Закрывает экран туманом и сразу начинает его рассеивать: под ним сменилась карта.</summary>
        public void Cover() => veil = 1f;

        private void OnGUI()
        {
            if (veil > 0f && Event.current.type == EventType.Repaint)
            {
                Color old = GUI.color;
                GUI.color = new Color(mist.r, mist.g, mist.b, Mathf.SmoothStep(0f, 1f, veil));
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = old;
            }
            if (!help || Time.timeScale <= 0f) return; // поверх окон подпись мешает
            style ??= new GUIStyle(GUI.skin.label) { fontSize = 20, font = map.Font };
            string text = $"Карта {map.Seed}: {map.Describe()}\nR: новая карта   T: {(map.Living ? "ровный мир" : "живое пространство")}   F1: скрыть   Падений: {Falls}\n{map.Fate()}\n{map.Moored()}";
            var place = new Rect(17f, Screen.height - 125f, Screen.width - 30f, 120f);
            style.normal.textColor = Color.black;
            GUI.Label(place, text, style);
            style.normal.textColor = Color.white;
            place.position -= Vector2.one;
            GUI.Label(place, text, style);
        }
    }
}
