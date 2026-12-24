using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Musou.EditorTools
{
    /// <summary>
    /// Проверка островов в Play без рук. На площадке (Islands.unity) снимает каждый остров целиком и пробегает траулер: аппарель, палуба, нос, уступы сбоку, крыша рубки.
    /// На берегу (Shore.unity) прыгает с носа на соседа, карта за картой. Итог в Logs/YardCheck.log, кадры в Logs/Yard.
    /// </summary>
    public static class YardCheck
    {
        private const string Flag = "Musou.YardCheck", Folder = "Logs/Yard", LogPath = "Logs/YardCheck.log";
        private const int Maps = 8;

        private static StringBuilder report;
        private static ShoreYard yard;
        private static ShoreMap map;
        private static PlayerController player;
        private static PlayerInputReader input;
        private static PlayerCamera eye;
        private static int stage, frames, last, leg, slow;
        private static float since, sum, worst, top, legSince;
        private static bool flew;
        private static ShoreBody ship;

        [MenuItem("Musou/Shore/Проверка без рук, острова по сетке")]
        public static void Begin()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            SessionState.SetBool(Flag, true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.playModeStateChanged += change =>
            {
                if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
                SessionState.SetBool(Flag, false);
                Application.runInBackground = true;
                Directory.CreateDirectory(Folder);
                report = new StringBuilder("Сцена " + SceneManager.GetActiveScene().name + "\n");
                stage = 0; frames = 0; last = -1; since = 0f; leg = 0; yard = null; map = null;
                Application.logMessageReceived += Note;
                EditorApplication.update += Tick;
            };
        }

        private static void Note(string text, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || text.StartsWith("[Shore]")) report.AppendLine(type + ": " + text + (type == LogType.Exception ? "\n" + trace : ""));
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying) { Stop(); return; }
            if (Time.frameCount == last) return;
            last = Time.frameCount;
            try { Step(); }
            catch (Exception e) { report.AppendLine("FAILED " + e); Stop(); }
        }

        private static void Stop()
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= Note;
            File.WriteAllText(LogPath, report.ToString());
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
        }

        private static void Next(string what)
        {
            report.AppendLine($"{Time.time,6:0.0} с  {stage}: {what}; кадр в среднем {(slow > 0 ? sum / slow * 1000f : 0f):0.0} мс, худший {worst * 1000f:0}");
            File.WriteAllText(LogPath, report.ToString());
            stage++; since = 0f; frames = 0; sum = worst = 0f; slow = 0; leg = 0; legSince = 0f; top = float.MinValue; flew = false;
        }

        private static void Shot(string name) => ScreenCapture.CaptureScreenshot($"{Folder}/{name}.png");

        private static void Step()
        {
            if (player == null)
            {
                yard = UnityEngine.Object.FindFirstObjectByType<ShoreYard>();
                map = UnityEngine.Object.FindFirstObjectByType<ShoreMap>();
                player = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
                eye = UnityEngine.Object.FindFirstObjectByType<PlayerCamera>();
                input = player.GetComponent<PlayerInputReader>();
                input.enabled = false; // дальше кнопки жмёт проверка
                top = float.MinValue;
            }
            since += Time.deltaTime;
            frames++;
            if (frames > 20) { sum += Time.unscaledDeltaTime; worst = Mathf.Max(worst, Time.unscaledDeltaTime); slow++; }
            if (yard != null) OnYard();
            else if (map != null) OnShore();
            else { report.AppendLine("Нужна сцена Islands или Shore"); Stop(); }
        }

        // ───────── Площадка ─────────

        private static Transform Island(string name)
        {
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                Transform found = root.transform.Find(name);
                if (found != null) return found;
            }
            return null;
        }

        private static void OnYard()
        {
            const int islands = 9;
            if (stage < islands)
            {
                if (frames == 2) { yard.Fly(true); yard.Go(stage); }
                if (frames == 25) Shot("island_" + (stage + 1));
                if (frames > 32) Next("остров " + (stage + 1));
                return;
            }
            Transform home = Island("Морское дно");
            Vector3 Deck(float x, float z, float y = 0.2f) => home.TransformPoint(ShoreSeabed.Ship.Point(new Vector3(x, y, z)));
            float High() => ShoreSeabed.Ship.Unpoint(home.InverseTransformPoint(player.transform.position)).y;
            switch (stage - islands)
            {
                case 0:
                    if (frames == 2) { yard.Fly(false); yard.Go(4); }
                    if (since > 1.2f && since - Time.deltaTime <= 1.2f) Shot("start");
                    if (since > 1.6f) Next("стоит на старте, " + home.InverseTransformPoint(player.transform.position));
                    break;
                case 1: // по аппарели на палубу и вдоль левого борта до носа
                    if (Path(new[] { Deck(0f, -46f), Deck(-2f, -31f), Deck(-4.4f, -20f), Deck(-4.4f, 12f), Deck(-1.4f, 27f), Deck(0f, 36f) }, true)) Next($"пробежала палубу до носа, над палубой {High():0.0} м, скорость {player.PlanarVelocity.magnitude:0}, передача {player.Gear}, дальше всего от острова {top:0} м");
                    break;
                case 2:
                    if (Hop(Deck(20f, -8f, -3.5f), Deck(11.5f, -8f))) Next($"с песка на камни у борта: над палубой {High():0.0} м");
                    break;
                case 3:
                    if (Hop(Deck(11f, -8f, -1.8f), Deck(2f, -8f))) Next($"с камней у борта на палубу: над палубой {High():0.0} м");
                    break;
                case 4:
                    if (Hop(Deck(-4f, 1f), Deck(1.5f, 1f))) Next($"с палубы на надстройку: {High():0.0} м (она 3,2)");
                    break;
                case 5:
                    if (Hop(Deck(2f, -0.5f, 3.6f), Deck(2f, 7f))) Next($"с надстройки на крышу рубки: {High():0.0} м (она 6,5)");
                    break;
                default:
                    Shot("roof");
                    report.AppendLine("OK");
                    Stop();
                    break;
            }
        }

        /// <summary>Один прыжок с места на место. true — приземлилась.</summary>
        private static bool Hop(Vector3 from, Vector3 to)
        {
            Vector3 way = to - player.transform.position;
            way.y = 0f;
            // Дважды: первый раз она может долетать прошлый прыжок.
            if (frames == 2 || since > 1.2f && since - Time.deltaTime <= 1.2f)
            {
                var body = player.GetComponent<CharacterController>();
                body.enabled = false;
                player.transform.position = from;
                body.enabled = true;
            }
            eye.Yaw = way.sqrMagnitude > 0.1f ? Quaternion.LookRotation(way).eulerAngles.y : eye.Yaw;
            input.Move = since > 1.7f && way.magnitude > 1.5f && !flew ? Vector2.up : Vector2.zero;
            flew |= since > 1.8f && way.magnitude < 1.5f;
            input.JumpPressed = since > 1.75f && since - Time.deltaTime <= 1.75f;
            if (since > 2.4f && since - Time.deltaTime <= 2.4f) Shot("hop_" + stage);
            return since > 3.6f;
        }

        /// <summary>Бежит по точкам, перед препятствием и над пустотой прыгает. С последней прыгает всегда, если leap.</summary>
        private static bool Path(Vector3[] points, bool leap)
        {
            legSince += Time.deltaTime;
            Vector3 at = player.transform.position, way = points[Mathf.Min(leg, points.Length - 1)] - at;
            way.y = 0f;
            if (leg >= points.Length)
            {
                // Прыгнула: ждём, пока её не вернёт.
                top = Mathf.Max(top, player.PlanarVelocity.magnitude * legSince);
                if (legSince > 0.5f && legSince - Time.deltaTime <= 0.5f) Shot("leap");
                return legSince > 1f;
            }
            if (legSince > 9f) { report.AppendLine($"     НЕ дошла до точки {leg}: осталось {way.magnitude:0.0} м, она в {at}"); leg++; legSince = 0f; return false; }
            bool lastOne = leg == points.Length - 1;
            if (way.magnitude < (lastOne && leap ? 5f : 2.2f) && (leap || !player.IsAirborne && Mathf.Abs(at.y - points[leg].y) < 2f))
            {
                report.AppendLine($"     точка {leg} за {legSince:0.0} с, высота {at.y:0.0}, скорость {player.PlanarVelocity.magnitude:0}");
                Shot($"leg_{stage}_{leg}");
                leg++;
                legSince = 0f;
                if (!lastOne) return false;
                if (!leap) { input.Move = Vector2.zero; return true; }
                input.JumpPressed = true;
                return false;
            }
            eye.Yaw = Quaternion.LookRotation(way).eulerAngles.y;
            input.Move = Vector2.up;
            input.JumpPressed = false;
            bool wall = Physics.Raycast(at + Vector3.up * 0.6f, way.normalized, 2f, 1, QueryTriggerInteraction.Ignore);
            if (wall && !player.IsAirborne && !player.IsCrouching) input.JumpPressed = true;
            return false;
        }

        // ───────── Берег: прыжок с носа ─────────

        private static void OnShore()
        {
            if (stage >= Maps) { report.AppendLine("OK"); Stop(); return; }
            ship = map.Space.Bodies.Find(body => body.Piece is ShoreSeabed);
            Vector3 Deck(float x, float z) => ship.Home.TransformPoint(ShoreSeabed.Ship.Point(new Vector3(x, 0.4f, z)));
            if (frames < 40) { input.Move = Vector2.zero; return; }
            if (frames == 40)
            {
                map.Space.Jump(ship);
                Vector3 from = Deck(-4.4f, -24f), look = Deck(-4.4f, 0f) - from;
                look.y = 0f;
                map.Move(from, Quaternion.LookRotation(look));
                eye.Snap();
                since = 0f;
                return;
            }
            if (since < 0.5f) return;
            Vector3 at = player.transform.position;
            Vector3 local = ShoreSeabed.Ship.Unpoint(ship.Home.InverseTransformPoint(at));
            if (!flew)
            {
                Vector3 to = (local.z < 10f ? Deck(-4.4f, 14f) : local.z < 25f ? Deck(-1.2f, 28f) : Deck(0f, 40f)) - at;
                to.y = 0f;
                eye.Yaw = Quaternion.LookRotation(to).eulerAngles.y;
                input.Move = Vector2.up;
                if (local.z < 30.5f && since < 12f) return;
                input.JumpPressed = true;
                flew = true;
                legSince = since;
                report.AppendLine($"     карта {map.Seed}: {map.Describe()}; у носа за {since:0.0} с, передача {player.Gear}");
                Shot($"bow_{map.Seed}");
                return;
            }
            float t = since - legSince;
            if (t > 0.05f) input.JumpPressed = false;
            if (t > 0.45f && t - Time.deltaTime <= 0.45f) Shot($"bow_{map.Seed}_air");
            bool down = t > 0.6f && !player.IsAirborne && !map.Space.IsTurning;
            if (!down && t < 6f) return;
            input.Move = Vector2.zero;
            int falls = map.GetComponent<ShoreFall>().Falls;
            string where = map.Space.Current.Name;
            map.Next();
            Next($"с носа через {t:0.0} с на: {where}, падений всего {falls}");
        }
    }
}
