using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Musou
{
    /// <summary>
    /// Площадка для работы над островами: все стоят ровно по сетке, без дрейфа, врагов и шкал.
    /// Строится сама и без Play: острова сразу видно в окне Scene. Поменялся код острова — после сборки скриптов он здесь уже новый.
    /// В сцену ничего не сохраняется, новый остров появится, как только его впишут в ShoreIsles.
    /// В Play: цифры переносят к острову, F отцепляет камеру, H прячет остальные острова, R меняет случайное число формы.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(-500)]
    public sealed class ShoreYard : MonoBehaviour
    {
        [SerializeField, Tooltip("Число карты: от него зависят рваные края, камни и мелочи. Те же формы, что на берегу с таким же числом")] private int seed = 3;
        [SerializeField, Min(0f), Tooltip("Просвет между большими островами, м")] private float apart = 60f;
        [SerializeField, Tooltip("Любой материал Musou/HD Lit, от него делаются все остальные")] private Material source;
        [SerializeField] private Font font;

        private sealed class Spot
        {
            public ShorePiece Piece;
            public Vector3 At;
        }

        private const string RootName = "Острова (строит код, в сцену не сохраняются)";
        private const float Sunk = 30f; // ниже этого героиню возвращает на остров
        private const HideFlags Loose = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;

        private readonly List<Spot> spots = new List<Spot>();
        private ShoreKit kit;
        private GameObject root;
        private PlayerController player;
        private PlayerInputReader input;
        private PlayerCamera eye;
        private CinemachineBrain brain;
        private Camera view;
        private GUIStyle style;
        private int current;
        private bool flying, alone, help = true, stale;
        private float yaw, pitch, pace = 40f;

        private void OnEnable()
        {
            if (source != null) Build();
        }

        private void OnDisable() => Clear();
        private void OnValidate() => stale = true;

        private void Start()
        {
            if (!Application.isPlaying) return;
            player = FindFirstObjectByType<PlayerController>();
            eye = FindFirstObjectByType<PlayerCamera>();
            brain = FindFirstObjectByType<CinemachineBrain>();
            view = Camera.main;
            if (player != null) input = player.GetComponent<PlayerInputReader>();
            // Шкалы, карточки и красные края здесь только мешают смотреть.
            Remove<VitalsHud>();
            Remove<UpgradeMenu>();
            Remove<HurtEdges>();
            Go(Mathf.Max(spots.FindIndex(spot => spot.Piece is ShoreSeabed), 0));
        }

        private static void Remove<T>() where T : MonoBehaviour
        {
            foreach (T each in FindObjectsByType<T>()) Destroy(each.gameObject);
        }

        // ───────── Сборка ─────────

        private void Build()
        {
            Clear();
            Arrange();
            kit = new ShoreKit(source);
            root = new GameObject(RootName);
            if (gameObject.scene.IsValid() && root.scene != gameObject.scene) SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            foreach (Spot spot in spots)
            {
                ShorePiece piece = spot.Piece;
                piece.Seed = ShoreIsles.Own(piece, seed);
                piece.Used.AddRange(piece.Ports); // на берегу у всех выходов край целый, пусть и здесь будет так же
                Transform home = new GameObject(piece.Name).transform;
                home.SetParent(root.transform, false);
                home.localPosition = spot.At;
                kit.Parent = home;
                ShoreSlab slab = piece.Build();
                kit.Pour(slab, home, true);
                piece.Dress(kit);
            }
            foreach (Transform each in root.GetComponentsInChildren<Transform>(true)) each.gameObject.hideFlags = Loose;
            Physics.SyncTransforms();
            stale = false;
        }

        private void Clear()
        {
            // После пересборки скриптов ссылка теряется, а сами острова остаются: ищем и по имени.
            if (root == null && gameObject.scene.IsValid() && gameObject.scene.isLoaded)
                foreach (GameObject each in gameObject.scene.GetRootGameObjects())
                    if (each.name == RootName) root = each;
            if (root != null)
            {
                if (Application.isPlaying)
                {
                    root.SetActive(false);
                    Destroy(root);
                }
                else DestroyImmediate(root);
            }
            root = null;
            kit?.Dispose();
            kit = null;
            spots.Clear();
        }

        /// <summary>Большие по три в ряд, бродячие отдельным рядом перед ними.</summary>
        private void Arrange()
        {
            const int inRow = 3;
            List<ShorePiece> big = ShoreIsles.Big(), small = ShoreIsles.Wandering();
            float wide = 0f, near = 0f;
            foreach (ShorePiece piece in big) wide = Mathf.Max(wide, piece.Half.x * 2f);
            wide += apart;
            for (int row = 0; row * inRow < big.Count; row++)
            {
                float deep = 0f;
                for (int i = row * inRow; i < Mathf.Min((row + 1) * inRow, big.Count); i++) deep = Mathf.Max(deep, big[i].Half.y * 2f);
                for (int i = row * inRow; i < Mathf.Min((row + 1) * inRow, big.Count); i++)
                    spots.Add(new Spot { Piece = big[i], At = new Vector3((i % inRow - 1) * wide, 0f, near + deep * 0.5f) });
                near += deep + apart;
            }
            for (int i = 0; i < small.Count; i++)
                spots.Add(new Spot { Piece = small[i], At = new Vector3((i - (small.Count - 1) * 0.5f) * (50f + apart), 0f, -apart - 30f) });
        }

        // ───────── Осмотр ─────────

        private void Update()
        {
            if (!Application.isPlaying)
            {
                if (stale && source != null) Build();
                return;
            }
            if (Input.GetKeyDown(KeyCode.F1)) help = !help;
            if (Input.GetKeyDown(KeyCode.F)) Fly(!flying);
            for (int i = 0; i < Mathf.Min(spots.Count, 9); i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i)) Go(i);
            if (Input.GetKeyDown(KeyCode.H)) Alone(!alone);
            if (Input.GetKeyDown(KeyCode.R))
            {
                seed++;
                Build();
                Go(current);
            }
            if (flying) Look();
            else if (player != null)
            {
                if (!alone) current = Nearest(player.transform.position);
                if (player.transform.position.y < -Sunk) Go(current);
            }
        }

        private int Nearest(Vector3 at)
        {
            int best = 0;
            float closest = float.MaxValue;
            for (int i = 0; i < spots.Count; i++)
            {
                Vector2 half = spots[i].Piece.Half;
                Vector3 to = at - spots[i].At;
                float far = new Vector2(Mathf.Max(Mathf.Abs(to.x) - half.x, 0f), Mathf.Max(Mathf.Abs(to.z) - half.y, 0f)).magnitude;
                if (far >= closest) continue;
                closest = far;
                best = i;
            }
            return best;
        }

        /// <summary>Оставляет на виду только тот остров, который смотрим.</summary>
        public void Alone(bool on)
        {
            alone = on;
            for (int i = 0; i < spots.Count; i++) root.transform.GetChild(i).gameObject.SetActive(!on || i == current);
            Physics.SyncTransforms();
        }

        /// <summary>К острову: героиню на место, где на нём начинается вылазка, свободную камеру — чтобы он вошёл в кадр целиком.</summary>
        public void Go(int number)
        {
            current = number;
            Alone(alone);
            Spot spot = spots[number];
            if (player != null)
            {
                Vector3 at = spot.At + new Vector3(spot.Piece.Start.x, 0f, spot.Piece.Start.y);
                if (Physics.Raycast(at + Vector3.up * 8f, Vector3.down, out RaycastHit hit, 30f, 1, QueryTriggerInteraction.Ignore)) at = hit.point;
                Vector2 face = spot.Piece.Face ?? Vector2.zero;
                Vector3 ahead = spot.At + new Vector3(face.x, 0f, face.y) - at;
                ahead.y = 0f;
                var body = player.GetComponent<CharacterController>();
                body.enabled = false; // иначе он вернёт её обратно
                player.transform.SetPositionAndRotation(at + Vector3.up * 0.05f, Quaternion.LookRotation(ahead.sqrMagnitude > 1f ? ahead : Vector3.forward));
                body.enabled = true;
                if (eye != null)
                {
                    Vector3 before = eye.Pivot.position;
                    eye.Snap();
                    CinemachineCore.OnTargetObjectWarped(eye.Pivot, eye.Pivot.position - before);
                }
            }
            if (!flying) return;
            float reach = spot.Piece.Half.magnitude;
            Vector3 middle = spot.At + Vector3.down * 4f, from = middle + Quaternion.Euler(28f, 25f, 0f) * Vector3.back * (reach * 1.9f);
            Aim(from, middle);
        }

        private void Aim(Vector3 from, Vector3 to)
        {
            Quaternion turn = Quaternion.LookRotation(to - from);
            yaw = turn.eulerAngles.y;
            pitch = Mathf.DeltaAngle(0f, turn.eulerAngles.x);
            view.transform.SetPositionAndRotation(from, turn);
        }

        /// <summary>Отцепляет камеру от героини. Обратно — и она снова за спиной.</summary>
        public void Fly(bool on)
        {
            if (view == null || on == flying) return;
            flying = on;
            if (brain != null) brain.enabled = !on;
            if (eye != null) eye.enabled = !on;
            if (input != null) input.Paused = on;
            yaw = view.transform.eulerAngles.y;
            pitch = Mathf.DeltaAngle(0f, view.transform.eulerAngles.x);
            if (on) Go(current);
        }

        private void Look()
        {
            if (Input.GetMouseButtonDown(0)) Cursor.lockState = CursorLockMode.Locked;
            if (Input.GetKeyDown(KeyCode.Escape)) Cursor.lockState = CursorLockMode.None;
            float dt = Time.unscaledDeltaTime;
            Transform lens = view.transform;
            pace = Mathf.Clamp(pace * Mathf.Pow(1.15f, Input.mouseScrollDelta.y), 4f, 400f);
            if (Input.GetKey(KeyCode.Space))
            {
                // Облёт: остров стоит в середине, камера ходит вокруг.
                Vector3 middle = spots[current].At;
                Aim(middle + Quaternion.Euler(0f, 24f * dt, 0f) * (lens.position - middle), middle + Vector3.down * 4f);
                return;
            }
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                yaw += Input.GetAxisRaw("Mouse X") * 2.2f;
                pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * 2.2f, -89f, 89f);
            }
            lens.rotation = Quaternion.Euler(pitch, yaw, 0f);
            float Axis(KeyCode plus, KeyCode minus) => (Input.GetKey(plus) ? 1f : 0f) - (Input.GetKey(minus) ? 1f : 0f);
            Vector3 way = lens.right * Axis(KeyCode.D, KeyCode.A) + lens.forward * Axis(KeyCode.W, KeyCode.S) + Vector3.up * Axis(KeyCode.E, KeyCode.Q);
            lens.position += Vector3.ClampMagnitude(way, 1f) * (pace * (Input.GetKey(KeyCode.LeftShift) ? 4f : 1f) * dt);
            // Какой смотрим: тот, в чью землю упирается взгляд.
            if (alone) return;
            float down = -lens.forward.y;
            current = Nearest(down > 0.05f && lens.position.y > 0f ? lens.position + lens.forward * Mathf.Min(lens.position.y / down, 900f) : lens.position);
        }

        private void OnGUI()
        {
            if (!Application.isPlaying || !help || spots.Count == 0) return;
            style ??= new GUIStyle(GUI.skin.label) { fontSize = 20, font = font };
            ShorePiece piece = spots[current].Piece;
            string keys = flying ? "WASD, Q и E: лететь   Shift: быстрее   Колесо: скорость   Пробел: облёт вокруг   F: к героине" : "F: отцепить камеру";
            string text = $"{current + 1}. {piece.Name}, {piece.Half.x * 2f:0} на {piece.Half.y * 2f:0} м\n1–{Mathf.Min(spots.Count, 9)}: к острову   R: другая случайная форма, сейчас {seed}   H: {(alone ? "показать все" : "только этот")}   F1: скрыть\n{keys}";
            var place = new Rect(17f, Screen.height - 98f, Screen.width - 30f, 93f);
            style.normal.textColor = Color.black;
            GUI.Label(place, text, style);
            style.normal.textColor = Color.white;
            place.position -= Vector2.one;
            GUI.Label(place, text, style);
        }

#if UNITY_EDITOR
        /// <summary>Имена и выходы, только в окне Scene. Стрелки — места, где пристыковываются соседи.</summary>
        private void OnDrawGizmos()
        {
            foreach (Spot spot in spots)
            {
                UnityEditor.Handles.Label(spot.At + new Vector3(0f, 30f, 0f), spot.Piece.Name);
                Gizmos.color = new Color(0.1f, 0.75f, 0.65f);
                foreach (ShorePort port in spot.Piece.Ports)
                {
                    Vector2 way = ShoreLayout.Out(port.Side);
                    Vector3 at = spot.At + new Vector3(port.At.x, 1f, port.At.y), out_ = new Vector3(way.x, 0f, way.y), aside = new Vector3(-way.y, 0f, way.x), tip = at + out_ * 10f;
                    Gizmos.DrawLine(at, tip);
                    Gizmos.DrawLine(tip, tip - out_ * 3f + aside * 2f);
                    Gizmos.DrawLine(tip, tip - out_ * 3f - aside * 2f);
                }
            }
        }
#endif
    }
}
