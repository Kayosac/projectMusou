using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Musou.EditorTools
{
    /// <summary>
    /// Проверка берега в Play без рук: сама бежит, прыгает, падает и снимает кадры в Logs/Shore. Итог в Logs/ShoreCheck.log.
    /// Запуск: меню Musou/Shore. Или положить рядом check.pending.txt со словом living, strays, tide, torn, clash или flat, тогда запустится сама, как только редактор освободится.
    /// </summary>
    public static class ShoreCheck
    {
        private const string Flag = "Musou.ShoreCheck", Folder = "Logs/Shore", LogPath = "Logs/ShoreCheck.log", ScenePath = "Assets/Levels/Shore/Shore.unity",
            Pending = "Assets/Levels/Shore/Editor/check.pending.txt";
        private static double calm, idle; // с какого мига редактор свободен
        private static StringBuilder report;
        private static ShoreMap map;
        private static ShoreFall fall;
        private static EnemyCrowd crowd;
        private static PlayerController player;
        private static PlayerInputReader input;
        private static PlayerCamera eye;
        private static CharacterController body;
        private static int quiet, stage, frames, lastFrame, jumps, fallsBefore;
        private static float since, frameSum, worst, started, landed;
        private static bool flat, flew, tour, tide, torn, bump; // tour — только бродячие, трижды подряд; tide — толчки, испытания и кольцо; torn — только прыжки по растащенному миру, карта за картой; bump — столкновения
        private static int rides, seenJolts, lane, whole;
        private static float laneSince, joltSince;
        private static ShoreBody saw;
        private static readonly Dictionary<EnemyBody, float> divers = new Dictionary<EnemyBody, float>(); // и высота на прошлом кадре
        private static readonly List<EnemyBody> gone = new List<EnemyBody>();
        private static int dived, shot; // сколько падало настоящих и скольких из них сбили на лету
        private static Vector3 goal, from;

        [MenuItem("Musou/Shore/Проверка без рук")]
        private static void BeginLiving() => Begin(false);

        [MenuItem("Musou/Shore/Проверка без рук, только бродячие")]
        private static void BeginStrays() => Begin(false, true);

        [MenuItem("Musou/Shore/Проверка без рук, толчки и кольцо")]
        private static void BeginTide() => Begin(false, false, true);

        [MenuItem("Musou/Shore/Проверка без рук, растащенный мир")]
        private static void BeginTorn() => Begin(false, false, true, true);

        [MenuItem("Musou/Shore/Проверка без рук, столкновения")]
        private static void BeginClash() => Begin(false, false, true, false, true);

        [MenuItem("Musou/Shore/Проверка без рук, ровный мир")]
        private static void BeginFlat() => Begin(true);

        private static void Begin(bool even, bool strays = false, bool pull = false, bool gaps = false, bool hits = false)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || SceneManager.GetActiveScene().path != ScenePath) { Debug.LogWarning("[Shore] Откройте Shore.unity"); return; }
            SessionState.SetBool(Flag, true);
            SessionState.SetBool(Flag + ".flat", even);
            SessionState.SetBool(Flag + ".strays", strays);
            SessionState.SetBool(Flag + ".tide", pull);
            SessionState.SetBool(Flag + ".torn", gaps);
            SessionState.SetBool(Flag + ".clash", hits);
            EditorApplication.EnterPlaymode();
        }

        /// <summary>Ждёт, пока редактор освободится и чужие проверки закончатся.</summary>
        private static void Wait()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) { calm = EditorApplication.timeSinceStartup + 6.0; idle = EditorApplication.timeSinceStartup; return; }
            if (EditorApplication.timeSinceStartup < calm) return;
            calm = EditorApplication.timeSinceStartup + 2.0; // чаще на диск не лезем
            if (!File.Exists(Pending)) return;
            // Чужих пропускаем вперёд, но не вечно: они могут точно так же ждать нас.
            if (EditorApplication.timeSinceStartup < idle + 15.0 && Directory.GetFiles("Assets", "*.pending.txt", SearchOption.AllDirectories).Length > 1) return;
            string what = File.ReadAllText(Pending).Trim();
            if (!AssetDatabase.DeleteAsset(Pending)) File.Delete(Pending);
            if (SceneManager.GetActiveScene().path != ScenePath) { File.WriteAllText(LogPath, "Открыт не «Берег», проверка не запускалась\n"); return; }
            Begin(what == "flat", what == "strays", what == "tide" || what == "torn" || what == "clash", what == "torn", what == "clash");
        }

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            idle = EditorApplication.timeSinceStartup;
            calm = idle + 6.0;
            EditorApplication.update += Wait;
            EditorApplication.playModeStateChanged += change =>
            {
                if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
                SessionState.SetBool(Flag, false);
                Application.runInBackground = true;
                Directory.CreateDirectory(Folder);
                report = new StringBuilder();
                flat = SessionState.GetBool(Flag + ".flat", false); map = null; divers.Clear(); dived = shot = 0;
                tour = SessionState.GetBool(Flag + ".strays", false); rides = 0;
                tide = SessionState.GetBool(Flag + ".tide", false); seenJolts = lane = whole = 0; laneSince = joltSince = 0f;
                torn = SessionState.GetBool(Flag + ".torn", false);
                bump = SessionState.GetBool(Flag + ".clash", false); hits.Clear();
                stage = bump ? 40 : torn ? 30 : tide ? 20 : 0; since = 0f; frames = 0; lastFrame = -1; started = Time.realtimeSinceStartup;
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
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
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
            report.AppendLine($"{Time.time,6:0.0} с  этап {stage}: {what}; кадр в среднем {(frames > 0 ? frameSum / frames * 1000f : 0f):0.0} мс, худший {worst * 1000f:0}; врагов {crowd.Count}, падений {fall.Falls}, толпу ждали {crowd.WaitMilliseconds:0.00} мс{Neighbours()}; она в {player.transform.position}");
            File.WriteAllText(LogPath, report.ToString());
            stage++; since = 0f; frames = 0; frameSum = 0f; worst = 0f; jumps = 0; from = player.transform.position; fallsBefore = fall.Falls;
        }

        private static void Shot(string name)
        {
            quiet = 8; // сам снимок стоит больше 100 мс, в худший кадр его не считаем
            ScreenCapture.CaptureScreenshot($"{Folder}/{name}.png");
        }

        /// <summary>Бежит к цели, над пустотой прыгает. true — добежала.</summary>
        private static bool RunTo(Vector3 to, bool jump = true)
        {
            Vector3 way = to - player.transform.position;
            way.y = 0f;
            if (way.magnitude < 2.5f) { input.Move = Vector2.zero; return true; }
            eye.Yaw = Quaternion.LookRotation(way).eulerAngles.y;
            input.Move = Vector2.up;
            Vector3 ahead = player.transform.position + way.normalized * Mathf.Max(1.6f, player.PlanarVelocity.magnitude * 0.2f);
            bool ground = Physics.Raycast(ahead + Vector3.up * 1.2f, Vector3.down, 2.6f, 1, QueryTriggerInteraction.Ignore);
            bool wall = Physics.Raycast(player.transform.position + Vector3.up * 0.6f, way.normalized, 2.2f, 1, QueryTriggerInteraction.Ignore);
            if (jump && (!ground || wall) && !player.IsAirborne && !player.IsCrouching) { input.JumpPressed = true; jumps++; }
            return false;
        }

        private static void Put(Vector3 at, Vector3 look)
        {
            look.y = 0f;
            map.Move(at + Vector3.up * 0.3f, Quaternion.LookRotation(look));
            eye.Snap();
        }

        private static int Sunk()
        {
            int sunk = 0;
            for (int i = 0; i < crowd.Count; i++) if (crowd[i].Pos.y < -9f) sunk++;
            return sunk;
        }

        // ───────── Живой мир ─────────

        private static string Neighbours()
        {
            if (!map.Living) return "";
            var text = new StringBuilder("; на соседних");
            foreach (ShoreBody body in map.Space.Bodies)
                if (body.Ground != null && body.Ground != crowd.Here) text.Append($" {body.Name} {body.Ground.Herd.Count}");
            return text.Append($"; летит {map.Herds.Flying}, долетело {map.Herds.Arrived}, перешло ногами {map.Herds.Crossed}; падало настоящих {dived}, сбито на лету {shot}, со стен {map.Herds.ShotDown}").ToString();
        }

        private static ShoreDrift.Node Link(ShoreDrift.Link link) => map.Drift.Nodes.Find(n => n.Parent != null && n.Link == link);
        private static ShoreBody Body(ShoreDrift.Node node) => map.Space.Bodies[map.Drift.Nodes.IndexOf(node)];
        private static Vector3 Port(ShorePort port, float inside)
        {
            Vector2 at = port.At - ShoreLayout.Out(port.Side) * inside;
            return new Vector3(at.x, 0.3f, at.y);
        }

        /// <summary>Ставит на старый кусок перед выходом.</summary>
        private static void Before(ShoreDrift.Node node, float run)
        {
            map.Space.Jump(Body(node.Parent));
            Transform home = Body(node.Parent).Home;
            Vector2 out_ = ShoreLayout.Out(node.Exit.Side);
            Put(home.TransformPoint(Port(node.Exit, run)), home.TransformDirection(new Vector3(out_.x, 0f, out_.y)));
            saw = map.Space.Current;
            landed = 0f;
        }

        /// <summary>Перебирается со старого куска на новый через всё, что между ними. true — стоит на новом.</summary>
        private static bool Cross(ShoreDrift.Node node, float inside)
        {
            ShoreBody to = Body(node), now = map.Space.Current;
            if (now != saw)
            {
                report.AppendLine($"     {since:0.0} с: тянет {now.Name}, передача {player.Gear}, скорость {player.PlanarVelocity.magnitude:0}, врагов в полёте {map.Herds.Flying}");
                saw = now;
            }
            if (now == to && !map.Space.IsTurning && !player.IsAirborne && landed == 0f) landed = since;
            Vector3 aim;
            if (now == to) aim = to.Home.TransformPoint(Port(node.Entry, inside));
            else
            {
                int first = map.Space.Bodies.FindIndex(b => b.Piece == null), stone = now.Piece == null ? map.Space.Bodies.IndexOf(now) - first + 1 : 0;
                aim = stone < node.Leans.Count ? map.Space.Bodies[first + stone].Home.position : to.Home.TransformPoint(Port(node.Entry, 6f));
            }
            return RunTo(aim, node.Link != ShoreDrift.Link.Fold || map.Tide.Torn > 0.05f) && now == to && landed > 0f;
        }

        // ───────── Толчки, испытания, кольцо ─────────

        /// <summary>Темп живёт в настройках карты и каждый кадр уходит оттуда, поэтому менять его надо там.</summary>
        private static void Every(float seconds, int steps = 8)
        {
            var settings = new SerializedObject(map);
            settings.FindProperty("pace.every").floatValue = seconds;
            settings.FindProperty("pace.steps").intValue = steps;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Ставит на хранилище и проходит испытание. true — всё долетело.</summary>
        private static bool Pull(string name, int group)
        {
            ShoreSpace space = map.Space;
            input.Move = Vector2.zero;
            if (frames == 2)
            {
                space.Jump(space.Bodies[0]);
                Put(space.Current.Home.TransformPoint(new Vector3(0f, 0.3f, -30f)), Vector3.forward);
            }
            if (frames < 3 || since < 3f) return false;
            if (whole == 0) { whole = 1; laneSince = since; map.PassTrial(); return false; }
            float gone = since - laneSince;
            if (Time.unscaledDeltaTime > 0.1f && quiet < 0) report.AppendLine($"     {gone:0.0} с после испытания: кадр {Time.unscaledDeltaTime * 1000f:0} мс");
            LookAt(Body(map.Drift.Ring.Order[Mathf.Min(group, map.Drift.Ring.Order.Count - 1)][0].Node).Home.position);
            if ((int)(gone / 0.8f) != (int)((gone - Time.deltaTime) / 0.8f)) Shot($"{name}_{(int)(gone * 10f):00}");
            if (gone < 2f || map.Tide.IsPulling) return gone > 40f;
            whole = 0;
            report.AppendLine($"     от испытания до удара {gone:0.0} с, худший кадр {worst * 1000f:0} мс");
            return true;
        }

        /// <summary>Пробегает стыки кольца по одному, каждый туда и обратно. true — все.</summary>
        private static bool Lap()
        {
            List<ShoreRing.Joint> joints = new List<ShoreRing.Joint>(map.Drift.Ring.Joints);
            if (lane >= joints.Count * 2) return true;
            ShoreRing.Joint joint = joints[lane / 2];
            bool there = lane % 2 == 0;
            ShoreBody a = Body(there ? joint.A : joint.B), b = Body(there ? joint.B : joint.A);
            ShorePort leave = there ? joint.Exit : joint.Entry, enter = there ? joint.Entry : joint.Exit;
            if (whole == 0)
            {
                whole = 1; laneSince = since; landed = 0f; fallsBefore = fall.Falls;
                map.Space.Jump(a);
                Vector2 way = ShoreLayout.Out(leave.Side);
                Put(a.Home.TransformPoint(Port(leave, 34f)), a.Home.TransformDirection(new Vector3(way.x, 0f, way.y)));
                return false;
            }
            float t = since - laneSince;
            if (t < 0.3f) { input.Move = Vector2.zero; return false; }
            if (map.Space.IsTurning && frames % 14 == 0) Shot($"L26_ring_{lane}_{(int)(t * 10f):00}");
            bool on = map.Space.Current == b;
            bool there_ = RunTo(on ? b.Home.TransformPoint(Port(enter, 26f)) : a.Home.TransformPoint(Port(leave, -7f)), false);
            if (on && !map.Space.IsTurning && !player.IsAirborne && landed == 0f) landed = t;
            bool fell = fall.Falls != fallsBefore;
            if (!fell && t < 14f && !(there_ && on && landed > 0f)) return false;
            report.AppendLine($"     {a.Name} → {b.Name}, сгиб {joint.Bend:0}°: {(on && !fell ? "перебежала" : fell ? "УПАЛА" : "НЕ перебежала, она на " + map.Space.Current.Name)} за {landed:0.0} с, передача {player.Gear}. {Tilt()}");
            whole = 0;
            lane++;
            return false;
        }

        /// <summary>По восьми картам подряд рвёт мир до предела и прыгает через каждый разрыв.</summary>
        private static void StepTorn()
        {
            if (frames == 1 && lane == 0) Every(5f, 1);
            if (whole == 0)
            {
                input.Move = Vector2.zero;
                if (map.Tide.Torn < 0.97f) return;
                if (lane % 3 == 0) report.AppendLine(map.Describe());
                node_ = Link(lane % 3 == 0 ? ShoreDrift.Link.Wall : lane % 3 == 1 ? ShoreDrift.Link.Arc : ShoreDrift.Link.Fold);
                Before(node_, 30f);
                whole = 1; laneSince = since; jumps = 0; fallsBefore = fall.Falls; flew = false; trail.Clear();
                return;
            }
            float t = since - laneSince;
            if (t < 1.2f) { input.Move = Vector2.zero; return; }
            if (player.IsAirborne != flew) { flew = player.IsAirborne; Vector3 at = map.Space.Current.Home.InverseTransformPoint(player.transform.position); trail.Append($" {t:0.0}{(flew ? "↑" : "↓")}{map.Space.Current.Name}({at.x:0},{at.y:0},{at.z:0})"); }
            bool fell = fall.Falls != fallsBefore, done = Cross(node_, 24f);
            if (!fell && !done && t < 16f) return;
            input.Move = Vector2.zero;
            report.AppendLine($"     {node_.Link} {node_.Bend:0}°, столбов {node_.Leans.Count}, передача {player.Gear}: {(done ? "прошла" : fell ? "УПАЛА" : "НЕ дошла")} за {t:0.0} с;{trail}");
            if (fell) Shot($"L30_fell_{lane}");
            whole = 0;
            File.WriteAllText(LogPath, report.ToString());
            if (++lane >= 24) { report.AppendLine("OK"); Stop(); return; }
            if (lane % 3 == 0) map.Next();
        }

        private static ShoreDrift.Node node_;
        private static readonly StringBuilder trail = new StringBuilder();

        private static void StepTide()
        {
            if (bump) { StepClash(); return; }
            if (torn) { StepTorn(); return; }
            ShoreTide tideNow = map.Tide;
            bool Passed(float t) => since >= t && since - Time.deltaTime < t;
            switch (stage)
            {
                case 20:
                    // Стоит у пролёта и смотрит, как его растаскивает.
                    input.Move = Vector2.zero;
                    if (frames == 1) { Before(Link(ShoreDrift.Link.Wall), 16f); Every(4.5f); }
                    if (Passed(2f)) Shot("L20_whole");
                    if (tideNow.Jolts != seenJolts)
                    {
                        seenJolts = tideNow.Jolts; joltSince = since;
                        report.AppendLine($"     {since:0.0} с: толчок {seenJolts}, мир растащен на {tideNow.Torn:0.00}");
                    }
                    if (joltSince > 0f && since - joltSince >= 0.12f && since - Time.deltaTime - joltSince < 0.12f) Shot($"L20_jolt_{seenJolts}");
                    if (joltSince > 0f && since - joltSince >= 2f && since - Time.deltaTime - joltSince < 2f) Shot($"L20_torn_{seenJolts}");
                    if (seenJolts >= tideNow.Settings.steps && since - joltSince > 3f || since > 70f) { Every(1000f); Next($"толчков {tideNow.Jolts}, растащено на {tideNow.Torn:0.00}. {Tilt()}"); }
                    break;
                case 21:
                case 22:
                case 23:
                    ShoreDrift.Node node = Link(stage == 21 ? ShoreDrift.Link.Wall : stage == 22 ? ShoreDrift.Link.Arc : ShoreDrift.Link.Fold);
                    string name = stage == 21 ? "wall" : stage == 22 ? "arc" : "fold";
                    if (frames == 1) { Before(node, 30f); report.AppendLine($"     {node.Parent.Piece.Name} → {node.Piece.Name}, угол {node.Bend:0}°, разрыв {node.Gap(tideNow.Torn):0.0} м"); }
                    if (since < 2f) { input.Move = Vector2.zero; if (Passed(1.5f)) Shot($"L{stage}_{name}_before"); break; }
                    if ((space().IsTurning || player.IsAirborne) && frames % 12 == 0 && jumps < 90) Shot($"L{stage}_{name}_turn_{frames}");
                    if (since < 28f && fall.Falls == fallsBefore && !Cross(node, 24f)) break;
                    input.Move = Vector2.zero;
                    Next($"растащенный {name}: {(space().Current == Body(node) ? "пройден" : "НЕ пройден, она на " + space().Current.Name)}, приземлилась через {landed - 2f:0.0} с. {Tilt()}");
                    break;
                case 24:
                    if (!Pull("L24_pull", 0)) break;
                    Shot("L24_landed");
                    Next($"первое испытание, растащено на {tideNow.Torn:0.00}. {Tilt()}");
                    break;
                case 25:
                    if (!tideNow.IsClosed || whole != 0) { if (!Pull("L25_pull", map.Drift.Ring.Order.Count - 1)) break; }
                    Shot("L25_closed");
                    Next($"второе испытание, кольцо {(tideNow.IsClosed ? "сомкнулось" : "НЕ сомкнулось")}. {Tilt()}");
                    break;
                case 26:
                    if (!Lap()) break;
                    Next($"стыки кольца пройдены. {Tilt()}");
                    break;
                case 27:
                    // Арена: стоит у хранилища, рубится и оглядывается.
                    input.Move = Vector2.zero;
                    if (frames == 1) { space().Jump(space().Bodies[0]); Put(space().Current.Home.TransformPoint(new Vector3(0f, 0.3f, -30f)), Vector3.forward); }
                    if (since > 2f && since < 22f)
                    {
                        eye.Yaw += 20f * Time.deltaTime;
                        eye.Pitch = Mathf.MoveTowards(eye.Pitch, -26f, 14f * Time.deltaTime);
                        if (frames % 14 == 0) input.AttackPressed = true;
                        if ((int)(since / 2.5f) != (int)((since - Time.deltaTime) / 2.5f)) Shot($"L27_arena_{(int)since:00}");
                    }
                    if (since > 23f) { Next($"арена. {Tilt()}"); report.AppendLine("OK"); Stop(); }
                    break;
            }

            ShoreSpace space() => map.Space;
        }

        // ───────── Столкновения ─────────

        private static readonly List<ShoreClash.Hit> hits = new List<ShoreClash.Hit>();
        private static ShoreLump rock;
        private static ShoreClash heard;
        private static float shotAt;

        /// <summary>Берёт самый большой обломок и пускает его в этот кусок. aim в координатах куска, way — откуда летит, в пространстве.</summary>
        private static void Hurl(ShoreBody target, Vector3 aim, Vector3 way, float speed)
        {
            rock = null;
            foreach (ShoreLump lump in map.Clash.Lumps)
                if (lump.Held == ShoreLump.Hold.Free && (rock == null || lump.Hull.Volume > rock.Hull.Volume)) rock = lump;
            Vector3 at = target.Now.Point(aim);
            way.Normalize();
            rock.Set(new ShorePose(at + way * (rock.Hull.Reach + speed * 1.6f), Quaternion.Euler(20f, 40f, 10f)), way * -speed + target.Lump.Speed, new Vector3(0.2f, 0.3f, 0.1f)); // кусок сам плывёт, целимся с поправкой
        }

        /// <summary>Стоит, смотрит, как обломок бьёт в кусок, и снимает миг удара и что после.</summary>
        private static bool Watch(string name, ShoreBody target)
        {
            if (since < 1f) return false;
            Vector3 middle = map.Space.World.Point(rock.Middle);
            if (since < 6.5f) LookAt(middle);
            if (hits.Count > 0 && whole == 0)
            {
                foreach (ShoreClash.Hit hit in hits)
                    if (hit.A == rock || hit.B == rock)
                    {
                        whole = 1;
                        laneSince = since;
                        report.AppendLine($"     {name}: удар на {since:0.0} с, {hit.Speed:0} м/с, сила {hit.Power:0.00}, в {(hit.B.Body != null ? hit.B.Body.Name : "обломок")}");
                    }
                hits.Clear();
            }
            float after = whole == 0 ? -1f : since - laneSince;
            if (after >= 0f && since - shotAt >= 0.28f && after < 2.6f) { shotAt = since; Shot($"{name}_{(int)(after * 100f):000}"); }
            if (whole == 1) worstLean = Mathf.Max(worstLean, target.Lump.Lean);
            if (since < 9f) return false;
            report.AppendLine($"     {name}: кусок качнуло на {worstLean:0.0}°, обломок теперь летит {rock.Speed.magnitude:0} м/с{(whole == 0 ? "; УДАРА НЕ БЫЛО" : "")}");
            worstLean = 0f; whole = 0; shotAt = 0f; hits.Clear();
            return true;
        }

        private static float worstLean;

        private static void StepClash()
        {
            ShoreSpace space = map.Space;
            if (heard != map.Clash) { heard = map.Clash; heard.Struck += hits.Add; }
            input.Move = Vector2.zero;
            ShoreBody near = Body(Link(ShoreDrift.Link.Wall));
            switch (stage)
            {
                case 40:
                    // Просто стоит и смотрит по сторонам: как часто и как громко бьются сами.
                    if (frames == 1) Every(1000f);
                    eye.Yaw += 9f * Time.deltaTime;
                    eye.Pitch = Mathf.MoveTowards(eye.Pitch, -14f, 14f * Time.deltaTime);
                    if (hits.Count > 0)
                    {
                        ShoreClash.Hit last = hits[hits.Count - 1];
                        Vector3 at = space.World.Point(last.At), view = Camera.main.WorldToViewportPoint(at);
                        if (view.z > 0f && view.x > 0.1f && view.x < 0.9f && view.y > 0.1f && view.y < 0.95f && since - shotAt > 0.5f) { shotAt = since; Shot($"L40_{(int)since:00}_{last.Power * 100f:0}"); }
                        seenJolts += hits.Count;
                        hits.Clear();
                    }
                    if (since < 45f) break;
                    var boom = map.GetComponent<ShoreBoom>();
                    Next($"сами: ударов {boom.Strikes}, по её куску {boom.Own}. {Tilt()}");
                    shotAt = 0f;
                    break;
                case 41:
                    if (frames == 1) { Before(Link(ShoreDrift.Link.Wall), 26f); Hurl(near, new Vector3(0f, 0f, 0f), near.Now.Turn * new Vector3(0.5f, 0.8f, 0.3f), 24f); hits.Clear(); }
                    if (Watch("L41_near", near)) Next($"в соседний кусок. {Tilt()}");
                    break;
                case 42:
                    if (frames == 1)
                    {
                        space.Jump(near);
                        Put(near.Home.TransformPoint(new Vector3(near.Piece.Start.x, 0.3f, near.Piece.Start.y)), near.Home.forward);
                        Hurl(near, new Vector3(near.Piece.Start.x, 0f, near.Piece.Start.y) * 0.2f + new Vector3(12f, 0f, 48f), new Vector3(0.25f, 0.9f, 0.5f), 24f); hits.Clear();
                    }
                    if (Watch("L42_own", near)) Next($"в кусок под ней. {Tilt()}");
                    break;
                case 43:
                    ShoreBody stray = space.Bodies.Find(b => b.Orbit != null && !b.Orbit.IsGone);
                    if (frames == 1)
                    {
                        space.Jump(stray);
                        Put(stray.Home.TransformPoint(new Vector3(stray.Piece.Start.x, 0.3f, stray.Piece.Start.y)), stray.Home.forward);
                        Hurl(stray, new Vector3(0f, -8f, 0f), stray.Now.Turn * new Vector3(1f, 0.1f, 0.2f), 24f); hits.Clear();
                    }
                    if (Watch("L43_stray", stray)) Next($"в бродячий под ней: сбило с пути на {stray.Lump.Offset:0} м. {Tilt()}");
                    break;
                case 44:
                    // Рывок: кусок врезается, отскакивает и бьётся снова.
                    if (frames == 1) { space.Jump(space.Bodies[0]); Put(space.Current.Home.TransformPoint(new Vector3(0f, 0.3f, -30f)), Vector3.forward); }
                    if (frames < 3 || since < 2f) break;
                    if (whole == 0) { whole = 1; laneSince = since; map.PassTrial(); break; }
                    float gone = since - laneSince;
                    ShoreRing.Slot slot = map.Drift.Ring.Order[0][0];
                    LookAt(Body(slot.Node).Home.position);
                    if (gone > 6.4f && gone < 11.5f && (int)(gone / 0.35f) != (int)((gone - Time.deltaTime) / 0.35f)) Shot($"L44_land_{(int)(gone * 100f):0000}");
                    if (gone < 2f || map.Tide.IsPulling && gone < 30f) break;
                    whole = 0;
                    Next($"врезался, отскочил и врос за {gone:0.0} с. {Tilt()}");
                    report.AppendLine("OK");
                    Stop();
                    break;
            }
        }

        // ───────── Бродячие ─────────

        private static ShoreBody ride;
        private static ShoreOrbit.Stop dock;
        private static float boarded;

        /// <summary>Выбирает бродячего, который причалит раньше всех, и ставит её у того края.</summary>
        private static void Await()
        {
            float soon = 999f;
            foreach (ShoreBody stray in map.Space.Bodies)
            {
                if (stray.Orbit == null) continue;
                stray.Orbit.Last(map.Space.Voyage, out ShoreOrbit.Stop next, out float gone, out float sail);
                float left = ShoreOrbit.Stay + sail - gone;
                if (left >= soon || left < 5f) continue;
                soon = left; ride = stray; dock = next;
            }
            map.Space.Jump(Body(dock.At));
            Transform home = map.Space.Current.Home;
            Put(home.TransformPoint(Port(dock.Port, 12f)), home.TransformDirection(dock.Out));
            boarded = 0f;
            report.AppendLine($"     ждём: {ride.Name} причалит к {dock.At.Piece.Name} через {soon:0} с");
        }

        private static void LookAt(Vector3 at)
        {
            Vector3 angles = Quaternion.LookRotation(at - eye.Pivot.position).eulerAngles;
            eye.Yaw = angles.y;
            eye.Pitch = Mathf.Max(Mathf.DeltaAngle(0f, angles.x), -40f);
        }

        private static string Tilt()
        {
            Transform home = map.Space.Current.Home;
            return $"пол наклонён на {Vector3.Angle(home.up, Vector3.up):0.00}°, она на {home.InverseTransformPoint(player.transform.position).y:0.0} м над кусок-нулём, стоит {!player.IsAirborne}";
        }

        /// <summary>Кто падал настоящим и пропал, не коснувшись земли, того сбили.</summary>
        private static void CountDivers()
        {
            gone.Clear();
            foreach (KeyValuePair<EnemyBody, float> diver in divers)
            {
                EnemyBody body = diver.Key;
                if (body != null && body.isActiveAndEnabled && body.Diving && body.IsBusy) continue;
                gone.Add(body);
                if (body != null && diver.Value > 0.7f) shot++;
            }
            foreach (EnemyBody body in gone) divers.Remove(body);
            foreach (EnemyBody body in EnemyBody.All)
            {
                if (!body.Diving || !body.IsBusy) continue;
                if (!divers.ContainsKey(body)) dived++;
                Vector3 at = body.transform.position;
                divers[body] = Physics.Raycast(at + Vector3.up * 0.3f, Vector3.down, out RaycastHit hit, 60f, 1, QueryTriggerInteraction.Ignore) ? hit.distance - 0.3f : 60f;
            }
        }

        /// <summary>Тот, в кого целиться: ближайший к середине обзора враг на стене. false — в пределах выстрела никого.</summary>
        private static bool OnWall(out Vector3 at)
        {
            at = default;
            float best = 66f;
            foreach (ShoreBody body in map.Space.Bodies)
            {
                if (body.Ground == null || body.Ground == crowd.Here) continue;
                EnemyCrowdHerd herd = body.Ground.Herd;
                herd.Finish();
                for (int i = 0; i < herd.Count; i++)
                {
                    Vector3 seen = body.Home.TransformPoint((Vector3)herd[i].Pos - body.Offset + Vector3.up * 0.9f);
                    float far = Vector3.Distance(seen, eye.Pivot.position);
                    if (herd[i].Birth != 0 || far > best || far < 14f || seen.y < eye.Pivot.position.y + 2f || Physics.Linecast(eye.Pivot.position + Vector3.up, seen, 1, QueryTriggerInteraction.Ignore)) continue;
                    best = far;
                    at = seen;
                }
            }
            return best < 66f;
        }

        private static void StepLiving()
        {
            CountDivers();
            if (tour && stage == 1) stage = 7; // сразу к падению, а от него к бродячим
            if (tour && stage == 8) stage = 12;
            if (tour && stage == 13 && ++rides < 3) stage = 12;
            if (tour && stage == 13) { report.AppendLine("OK"); Stop(); return; }
            ShoreBody holds = map.Space.Current;
            if (stage == 12 && holds != saw) { report.AppendLine($"     {since:0.0} с: тянет {holds.Name}, место на нём {holds.Home.InverseTransformPoint(player.transform.position)}, скорость {player.PlanarVelocity.magnitude:0}, вверх {player.VerticalSpeed:0}"); saw = holds; }
            if (stage == 12 && ride != null && boarded > 0f && player.IsAirborne != flew)
            {
                ShoreOrbit.Stop near = ride.Orbit.Last(map.Space.Voyage, out _, out float stays, out _);
                report.AppendLine($"     {since:0.0} с: {(player.IsAirborne ? "оторвалась" : "встала")}, стоянка {near.At.Piece.Name} {stays:0.0} с; на {holds.Name} {holds.Home.InverseTransformPoint(player.transform.position)}, край хозяина там же {holds.Home.InverseTransformPoint(Body(near.At).Home.TransformPoint(Port(near.Port, 0f)))}, скорость {holds.Home.InverseTransformDirection(player.PlanarVelocity)}, вверх {player.VerticalSpeed:0}");
            }
            flew = player.IsAirborne;
            if (stage == 12 && fall.Falls != fallsBefore) { report.AppendLine($"     {since:0.0} с: УПАЛА"); fallsBefore = fall.Falls; }
            bool Passed(float t) => since >= t && since - Time.deltaTime < t;
            ShoreSpace space = map.Space;
            switch (stage)
            {
                case 0:
                    if (frames == 1) Every(1000f); // здесь мир целый, рвут его в проверке толчков
                    if (Passed(0.6f)) Shot("L01_start");
                    if (Passed(4f)) eye.Yaw += 180f;
                    if (Passed(4.5f)) Shot("L02_around");
                    // Кто бегает над головой: по кадру на каждый соседний кусок.
                    for (int i = 1; i < map.Drift.Nodes.Count; i++)
                    {
                        if (since > 4.6f + i * 1.5f && since < 5.9f + i * 1.5f) LookAt(space.Bodies[i].Home.position);
                        if (Passed(5.8f + i * 1.5f)) Shot("L03_sky_" + i);
                    }
                    if (since > 12f) { eye.Pitch = 12f; Shot("L03_crowd"); Next("толпа набралась. " + Tilt()); }
                    break;
                case 1:
                case 3:
                case 5:
                case 9:
                case 10:
                    ShoreDrift.Node node = Link(stage == 1 || stage == 9 ? ShoreDrift.Link.Fold : stage == 3 ? ShoreDrift.Link.Wall : ShoreDrift.Link.Arc);
                    string name = stage == 1 || stage == 9 ? "fold" : stage == 3 ? "wall" : "arc";
                    // Сначала дать толпе вылезти, чтобы было кому лететь следом.
                    if (frames == 1) { Before(node, stage == 10 ? 60f : stage == 5 ? 20f : 26f); report.AppendLine($"     {node.Parent.Piece.Name} → {node.Piece.Name}, угол {node.Bend:0}°, столбов {node.Leans.Count}"); }
                    if (since < 6f) { input.Move = Vector2.zero; if (Passed(1.5f)) Shot($"L{stage}_{name}_before"); break; }
                    if (space.IsTurning && frames % 9 == 0 && jumps < 90) { Shot($"L{stage}_{name}_turn_{space.Bodies.IndexOf(space.Current)}"); }
                    if (stage == 5 && space.Current.Piece == null && !space.IsTurning && !player.IsAirborne && frames % 15 == 0) Shot($"L{stage}_{name}_stone_{space.Bodies.IndexOf(space.Current)}");
                    if (since < 32f && fall.Falls == fallsBefore && !Cross(node, 24f)) break;
                    input.Move = Vector2.zero;
                    Next($"{name}: {(space.Current == Body(node) ? "пройден" : "НЕ пройден, она на " + space.Current.Name)}, приземлилась через {landed - 6f:0.0} с. {Tilt()}");
                    break;
                case 2:
                case 4:
                case 6:
                    input.Move = Vector2.zero;
                    if (frames == 1) eye.Yaw += 180f;
                    if (Passed(1f)) Shot($"L{stage}_back_1");
                    if (Passed(3f)) Shot($"L{stage}_back_2");
                    if (Passed(5.5f)) Shot($"L{stage}_back_3");
                    // Дальше рубится.
                    if (since > 7f && since < 16f && frames % 12 == 0) input.AttackPressed = true;
                    if (Passed(10f)) Shot($"L{stage}_fight_1");
                    if (Passed(14f)) { eye.Pitch = -12f; Shot($"L{stage}_fight_2"); }
                    if (Passed(14.5f)) eye.Pitch = 12f;
                    // Очередь навскидку.
                    if (since > 17f && since < 22f && frames % 10 == 0) input.ShotPressed = true;
                    if (Passed(19f) || Passed(20f)) Shot($"L{stage}_gun_{(int)since}");
                    // Прицел: полсекунды держит, отпускает.
                    if (since > 22.5f && since < 30f)
                    {
                        float beat = (since - 22.5f) % 1.5f;
                        if (beat < 0.8f && OnWall(out Vector3 mark))
                        {
                            // В прицеле камера сдвинута за плечо, поэтому наводим именно её, а не взгляд героини.
                            Vector3 angles = Quaternion.LookRotation(mark - Camera.main.transform.position).eulerAngles;
                            eye.Yaw = angles.y;
                            eye.Pitch = Mathf.Max(Mathf.DeltaAngle(0f, angles.x), -38f);
                        }
                        if (beat < Time.deltaTime * 1.5f) input.ShotPressed = true;
                        input.ShotHeld = beat < 0.8f;
                        if (beat > 0.7f && beat - Time.deltaTime <= 0.7f) Shot($"L{stage}_aim_{(int)since}");
                        if (beat > 1f && beat - Time.deltaTime <= 1f) Shot($"L{stage}_aimed_{(int)since}");
                    }
                    if (since > 30f) { input.ShotHeld = false; eye.Pitch = 12f; }
                    if (since > 31f) Next($"оглянулась; в полёте ещё {map.Herds.Flying}, ниже пола {Sunk()}. {Tilt()}");
                    break;
                case 7:
                    if (frames == 1)
                    {
                        // Плато есть не на каждой карте: островов теперь больше, чем мест.
                        while (!map.Drift.Nodes.Exists(n => n.Piece is ShorePlateau)) map.Next();
                        space = map.Space;
                        ShoreDrift.Node plain = map.Drift.Nodes.Find(n => n.Piece is ShorePlateau);
                        space.Jump(Body(plain));
                        Put(space.Current.Home.TransformPoint(new Vector3(80f, 0.3f, 60f)), new Vector3(1f, 0f, 1f));
                    }
                    if (fall.Falls == fallsBefore) { RunTo(space.Bodies.Find(b => b.Piece is ShorePlateau).Home.TransformPoint(new Vector3(150f, 0f, 120f)), false); if (space.Current.Home.InverseTransformPoint(player.transform.position).y < -7f && frames % 6 == 0) Shot("L7_fall"); }
                    else { input.Move = Vector2.zero; if (player.IsAirborne) Shot("L7_thrown"); }
                    if (fall.Falls > fallsBefore && !player.IsAirborne && since > 4f || since > 14f) Next($"падение, на куске {space.Current.Name}, до ближайшего края {(player.transform.position - map.NearestRefuge(player.transform.position).At).magnitude:0.0} м. {Tilt()}");
                    break;
                case 8:
                    // Дальше карты, где сгиб выпуклый: там земля уходит из-под ног.
                    if (frames == 2) do map.Next(); while (Link(ShoreDrift.Link.Fold).Bend > 0f);
                    if (since > 6f) { Shot("L8_next"); Next("новая карта. " + Tilt()); }
                    break;
                case 11:
                    // На висящем столбе толпы нет, зато вокруг кружит рой.
                    if (frames == 1)
                    {
                        space.Jump(space.Bodies.Find(b => b.Piece == null));
                        Put(space.Current.Home.TransformPoint(Vector3.up * 0.3f), Vector3.forward);
                    }
                    input.Move = Vector2.zero;
                    if (since > 3f && since < 9f && frames % 12 == 0) { eye.Yaw += 9f; input.ShotPressed = true; }
                    if (Passed(4f) || Passed(6f) || Passed(8f)) Shot("L11_stone_" + (int)since);
                    if (since > 11f) Next("на столбе. " + Tilt());
                    break;
                case 12:
                    if (frames == 2) Await();
                    if (frames < 3) break;
                    ShoreOrbit.Stop last = ride.Orbit.Last(space.Voyage, out ShoreOrbit.Stop ahead, out float stood, out float way);
                    float tillNext = ShoreOrbit.Stay + way - stood;
                    if (boarded == 0f)
                    {
                        // Смотрит, как он подходит, и прыгает, когда встал.
                        bool stands = last == dock && stood > 1f && stood < 11f;
                        if (space.Current == ride && !space.IsTurning && !player.IsAirborne) { boarded = since; Shot("L12_aboard"); input.Move = Vector2.zero; report.AppendLine($"     {since:0.0} с: на борту, причалил {stood:0.0} с назад"); break; }
                        if (stands || space.Current == ride) RunTo(ride.Home.position);
                        else { input.Move = Vector2.zero; LookAt(ride.Home.position); }
                        if (tillNext < 14f && frames % 200 == 0) Shot($"L12_comes_{(int)since}");
                        if (stands && frames % 20 == 0) Shot($"L12_jump_{(int)(stood * 10f)}");
                        if (since > 75f) Next($"на бродячий НЕ запрыгнула, она на {space.Current.Name}. {Tilt()}");
                        break;
                    }
                    if (space.Current == ride && (last == dock || stood > ShoreOrbit.Stay || stood < 1f))
                    {
                        // Едет: стоит посреди куска, рубится и оглядывается.
                        float rode = since - boarded;
                        if (rode < 1.5f) RunTo(ride.Home.TransformPoint(new Vector3(ride.Piece.Start.x, 0.3f, ride.Piece.Start.y)));
                        else
                        {
                            input.Move = Vector2.zero;
                            eye.Yaw += 14f * Time.deltaTime;
                            eye.Pitch = Mathf.MoveTowards(eye.Pitch, -4f, 12f * Time.deltaTime);
                            if (frames % 14 == 0) input.AttackPressed = true;
                        }
                        if ((int)(rode / 3f) != (int)((rode - Time.deltaTime) / 3f)) Shot($"L12_ride_{(int)rode}");
                        break;
                    }
                    // Причалил к следующему: сходит.
                    if (space.Current == ride || space.IsTurning || player.IsAirborne) { eye.Pitch = 12f; RunTo(Body(last.At).Home.TransformPoint(Port(last.Port, 14f))); if (since - boarded > 90f) Next("с бродячего НЕ сошла. " + Tilt()); break; }
                    Shot("L12_left");
                    Next($"проехала на «{ride.Name}» {since - boarded:0} с от {dock.At.Piece.Name} и сошла на {space.Current.Name}. {Tilt()}");
                    break;
                case 13:
                    if (frames == 2) map.Toggle();
                    if (since > 3f) { Shot("L11_flat"); Next("ровный мир: " + map.Describe()); }
                    break;
                case 14:
                    if (frames == 2) map.Toggle();
                    if (since > 3f) { Next("снова живой: " + map.Describe()); report.AppendLine("OK"); Stop(); }
                    break;
            }
        }

        private static void Step()
        {
            if (map == null)
            {
                map = UnityEngine.Object.FindFirstObjectByType<ShoreMap>(); fall = map.GetComponent<ShoreFall>(); crowd = UnityEngine.Object.FindFirstObjectByType<EnemyCrowd>();
                player = UnityEngine.Object.FindFirstObjectByType<PlayerController>(); input = player.GetComponent<PlayerInputReader>(); eye = UnityEngine.Object.FindFirstObjectByType<PlayerCamera>(); body = player.GetComponent<CharacterController>();
                input.enabled = false;
                if (player.TryGetComponent(out PlayerVitals vitals)) vitals.Mortal = false; // иначе погибнет посреди проверки, и карта сменится
                if (flat == map.Living) map.Toggle();
                report.AppendLine($"вход в Play до первого шага проверки {Time.realtimeSinceStartup - started:0.0} с");
            }
            float dt = Time.unscaledDeltaTime;
            since += Time.deltaTime; frames++; frameSum += dt; if (--quiet < 0 && frames > 6) worst = Mathf.Max(worst, dt);
            input.JumpPressed = input.AttackPressed = input.ShotPressed = false;
            if (tide) { CountDivers(); StepTide(); return; }
            if (!flat) { StepLiving(); return; }
            ShoreLayout.Bridge At(ShoreLink link) => map.Layout.Bridges.Find(b => b.Link == link);
            switch (stage)
            {
                case 0:
                    if (since > 0.6f && since - Time.deltaTime <= 0.6f) Shot("01_start");
                    if (since > 9f) { Shot("02_crowd"); Next("толпа набралась"); }
                    break;
                case 1:
                    ShoreLayout.Bridge stones = At(ShoreLink.Stones);
                    if (frames == 1) { bool near = Vector3.Distance(player.transform.position, stones.From) < Vector3.Distance(player.transform.position, stones.To); Put((near ? stones.From : stones.To) - (near ? 1f : -1f) * stones.Way * 14f, (near ? 1f : -1f) * stones.Way); goal = (near ? stones.To : stones.From) + (near ? 1f : -1f) * stones.Way * 12f; }
                    if (jumps == 2 && player.IsAirborne) { Shot("03_stones"); jumps = 100; }
                    if (since < 25f && !RunTo(goal)) break;
                    Next(since < 25f ? "столбы пройдены" : "столбы НЕ пройдены, цель " + goal);
                    break;
                case 2:
                    input.Move = Vector2.zero;
                    if (since < 0.1f) eye.Yaw = Quaternion.LookRotation(from - goal + (from - map.Layout.Start.Center)).eulerAngles.y;
                    Vector3 back = map.Layout.Start.Center - player.transform.position; back.y = 0f; eye.Yaw = Quaternion.LookRotation(back).eulerAngles.y;
                    if (frames % 60 == 0) report.AppendLine($"     {since:0.0} с после переправы: падает в пустоту {Sunk()}, врагов {crowd.Count}");
                    if (since > 6f && since - Time.deltaTime <= 6f) Shot("04_lost");
                    if (since > 14f) { Shot("05_after"); Next("старый кусок опустел?"); }
                    break;
                case 3:
                    ShoreLayout.Bridge pipes = At(ShoreLink.Pipes);
                    var aside = new Vector3(pipes.Way.z, 0f, -pipes.Way.x);
                    if (frames == 1) { Put(pipes.From - pipes.Way * 18f + aside * 3.1f, pipes.Way); goal = pipes.To + pipes.Way * 16f + aside * 3.1f; }
                    if (since > 1.9f && since - Time.deltaTime <= 1.9f) Shot("06_pipes");
                    if (since < 20f && !RunTo(goal)) break;
                    Next(since < 20f ? "трубы пройдены" : "трубы НЕ пройдены, цель " + goal);
                    break;
                case 4:
                    ShoreLayout.Bridge glue = At(ShoreLink.Splice);
                    if (frames == 1) { Put(glue.From - glue.Way * 30f, glue.Way); goal = glue.From + glue.Way * 60f; }
                    if (since > 1.2f && since - Time.deltaTime <= 1.2f) Shot("07_splice");
                    if (since < 20f && !RunTo(goal)) break;
                    Next("склейка, передача " + player.Gear);
                    break;
                case 5:
                    ShoreLayout.Spot road = map.Layout.Spots.Find(s => s.Piece is ShoreRoad);
                    if (frames == 1) { Put(road.World(new Vector2(ShoreRoad.Middle, -40f)), road.Rotation * Vector3.forward); goal = road.World(new Vector2(ShoreRoad.Middle, 120f)); }
                    if (player.IsBullet && frames % 40 == 0) Shot("08_road");
                    if (since < 25f && !RunTo(goal)) break;
                    Next("дорога, передача " + player.Gear + ", прыжков " + jumps);
                    break;
                case 6:
                    ShoreLayout.Spot plain = map.Layout.Spots.Find(s => s.Piece is ShorePlateau);
                    if (frames == 1) { Put(plain.World(new Vector2(80f, 60f)), plain.Rotation * new Vector3(1f, 0f, 1f)); goal = plain.World(new Vector2(150f, 120f)); }
                    if (fall.Falls == fallsBefore) { RunTo(goal, false); if (player.transform.position.y < plain.Center.y - 6f && frames % 5 == 0) Shot("09_fall"); }
                    else { input.Move = Vector2.zero; if (since - Time.deltaTime < since && player.IsAirborne) Shot("10_thrown"); }
                    if (fall.Falls > fallsBefore && !player.IsAirborne && since > 4f || since > 14f) Next("падение, до ближайшего края " + (player.transform.position - map.NearestRefuge(player.transform.position).At).magnitude.ToString("0.0") + " м, на земле " + !player.IsAirborne);
                    break;
                case 7:
                    if (frames == 2) map.Next();
                    if (since > 7f) { Shot("11_next"); Next("новая карта"); }
                    break;
                case 8:
                    ShoreLayout.Spot vault = map.Layout.Spots.Find(s => s.Piece is ShoreVault);
                    if (frames == 1) Put(vault.World(new Vector2(-30f, -52f)), vault.Rotation * new Vector3(0.45f, 0f, 1f));
                    if (since > 1.5f && since - Time.deltaTime <= 1.5f) Shot("12_vault");
                    if (since > 3f) Next("хранилище");
                    break;
                case 9:
                    ShoreLayout.Spot gorge = map.Layout.Spots.Find(s => s.Piece is ShoreGorge);
                    if (frames == 1) Put(gorge.World(new Vector2(4f, -20f)), gorge.Rotation * new Vector3(-0.2f, 0f, 1f));
                    if (since > 5f && since - Time.deltaTime <= 5f) Shot("13_gorge");
                    if (since > 6f) { Next("ущелье"); report.AppendLine("OK"); Stop(); }
                    break;
            }
        }
    }
}
