using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Musou.EditorTools
{
    /// <summary>
    /// Снимает кровь настоящим HDRP в открытой сцене и кладёт кадры в Logs/BloodShots. Игру не запускает, сцену не меняет.
    /// Нужен, чтобы проверять шейдеры и цвет без ручного запуска. Работает несколько секунд, по шагу за кадр редактора.
    /// </summary>
    public static class BloodShots
    {
        private const string Folder = "Logs/BloodShots";
        private const int Settle = 3; // HDRP нужны пара кадров на экспозицию и историю

        private static IEnumerator<object> work;
        private static BloodSystem system;
        private static GameObject host, stage;
        private static Camera camera;
        private static RenderTexture target;
        private static StringBuilder log;

        [MenuItem("Musou/Blood/Снять кадры в Logs")]
        public static void Take()
        {
            if (work != null || BloodPreview.Book == null) return;
            Directory.CreateDirectory(Folder);
            log = new StringBuilder();
            Application.logMessageReceived += Hear;
            work = Steps(BloodPreview.Book);
            AssemblyReloadEvents.beforeAssemblyReload += Finish;
            EditorApplication.update += Next;
        }

        private static void Hear(string message, string stack, LogType type)
        {
            // Чужие предупреждения от соседних инструментов не собираем.
            if (type != LogType.Log && type != LogType.Warning && log.Length < 6000) log.AppendLine(type + ": " + message + "\n" + stack.Substring(0, Mathf.Min(stack.Length, 600)));
        }

        private static void Next()
        {
            try
            {
                if (work.MoveNext()) return;
                log.AppendLine("OK");
            }
            catch (Exception e)
            {
                log.AppendLine("FAILED " + e);
                Debug.LogException(e);
            }
            Finish();
        }

        private static void Finish()
        {
            if (work == null) return;
            work = null;
            EditorApplication.update -= Next;
            Application.logMessageReceived -= Hear;
            AssemblyReloadEvents.beforeAssemblyReload -= Finish;
            system?.Dispose();
            system = null;
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
            if (stage != null) UnityEngine.Object.DestroyImmediate(stage);
            if (target != null)
            {
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
            }
            File.WriteAllText(Folder + "/log.txt", log.ToString());
            if (After != null) EditorApplication.delayCall += After.Invoke;
            After = null;
        }

        /// <summary>Что запустить, когда съёмка закончится.</summary>
        public static Action After;

        private static IEnumerator<object> Steps(BloodBook book)
        {
            var hero = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
            Vector3 at = hero != null ? hero.transform.position : Vector3.zero;
            Quaternion facing = hero != null ? Quaternion.Euler(0f, hero.transform.eulerAngles.y, 0f) : Quaternion.identity;
            at += facing * new Vector3(0f, 0f, 7f); // не на самой героине: снимаем её копию, сцену не трогаем
            if (Physics.Raycast(at + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 50f, 1) && !hit.collider.CompareTag("Player")) at = hit.point;
            log.AppendLine("hero " + (hero != null) + " at " + at);

            stage = new GameObject("Blood stage") { hideFlags = HideFlags.DontSave };
            if (!BloodArena.HasFloor(at)) BloodArena.Build(stage.transform, at, facing); // у «Берега» земля есть только в игре
            Transform her = Actor("Assets/Characters/Player/Player.prefab", "Assets/Characters/Player/Animations/Player_Katana_2.fbx", 0.3f, at, facing);
            var victims = new Transform[5];
            for (int i = 0; i < victims.Length; i++)
            {
                Vector3 way = facing * Quaternion.Euler(0f, -60f + 30f * i, 0f) * Vector3.forward;
                victims[i] = Actor("Assets/Characters/Enemy/Enemy.prefab", "Assets/Characters/Enemy/Animations/Enemy_Idle.fbx", 0.4f * i, at + way * (1.7f + 0.3f * (i % 2)), Quaternion.LookRotation(-way));
            }

            host = new GameObject("Blood camera") { hideFlags = HideFlags.DontSave };
            camera = host.AddComponent<Camera>();
            camera.enabled = false;
            camera.fieldOfView = 52f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 600f;
            target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            target.Create();
            var extra = host.AddComponent<HDAdditionalCameraData>();
            if (Camera.main != null && Camera.main.TryGetComponent(out HDAdditionalCameraData main)) main.CopyTo(extra);
            extra.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;

            system = new BloodSystem(book, at, true);
            if (her != null) system.Marks.SetHero(her);

            // Стена для следов: ближайшая вокруг площадки.
            Vector3 wall = Vector3.zero, face = Vector3.zero;
            float nearest = 60f;
            for (int i = 0; i < 36; i++)
            {
                Vector3 way = Quaternion.Euler(0f, i * 10f, 0f) * Vector3.forward;
                if (!Physics.Raycast(at + Vector3.up * 1.5f, way, out RaycastHit side, nearest, 1) || Mathf.Abs(side.normal.y) > 0.3f || side.collider.CompareTag("Player")) continue;
                nearest = side.distance;
                wall = side.point;
                face = new Vector3(side.normal.x, 0f, side.normal.z).normalized;
            }
            log.AppendLine("wall at " + nearest);

            Vector3 behind = new Vector3(1.6f, 2.6f, -4.4f), ahead = new Vector3(0f, 0.8f, 2.2f);
            (string name, string move, int blow, float freeze, float wait, Vector3 eye, Vector3 look)[] plan =
            {
                ("clean", null, 0, 0f, 0f, behind, ahead),
                ("katana1", "Katana_1", 0, 0.04f, 0.12f, behind, ahead),
                ("katana2", "Katana_2", 0, 0.05f, 0.17f, behind, ahead),
                ("bodies", null, 0, 0f, 1.4f, new Vector3(0.5f, 1.5f, -0.4f), new Vector3(0.2f, 1.1f, 2f)),
                ("katana4", "Katana_4", 0, 0.11f, 0.30f, behind, ahead),
                ("bodies_heavy", null, 0, 0f, 2.6f, new Vector3(0.5f, 1.5f, -0.4f), new Vector3(0.2f, 1.1f, 2f)),
                ("", "Katana_1", 0, 0f, 0.4f, behind, ahead), ("", "Katana_3", 1, 0f, 0.4f, behind, ahead), ("", "Katana_2", 0, 0f, 0.4f, behind, ahead),
                ("heroine", null, 0, 0f, 1.5f, new Vector3(1.1f, 1.45f, 1.9f), new Vector3(0f, 1.0f, 0f)),
                ("other_models", "others", 0, 0f, 1.2f, new Vector3(0.3f, 1.5f, -2.6f), new Vector3(0f, 0.9f, 2f)),
                ("wall", "wall", 0, 0f, 0.25f, Vector3.zero, Vector3.zero),
                ("wall_after", null, 0, 0f, 3f, Vector3.zero, Vector3.zero),
            };
            int shot = 0;
            foreach (var p in plan)
            {
                if (p.name == "heroine") foreach (Transform v in victims) if (v != null) v.gameObject.SetActive(false);
                if (p.move == "others") Others(book, at, facing, her);
                else if (p.move == "wall") AtWall(book, wall, face);
                else if (p.move != null) Hit(book, p.move, p.blow, p.freeze, at, facing, victims, her);
                bool wide = p.eye == Vector3.zero;
                Vector3 along = Vector3.Cross(Vector3.up, face);
                host.transform.position = wide ? wall + face * 5f + along * 2.2f + Vector3.up * 0.4f : at + facing * p.eye;
                host.transform.rotation = Quaternion.LookRotation((wide ? wall : at + facing * p.look) - host.transform.position);
                for (float t = 0f; t < p.wait; t += 1f / 60f) system.Tick(1f / 60f);
                if (p.name.Length == 0) continue;
                float light = 0f;
                for (int i = 0; i < Settle; i++)
                {
                    system.Draw(at);
                    var request = new RenderPipeline.StandardRequest { destination = target };
                    if (RenderPipeline.SupportsRenderRequest(camera, request)) RenderPipeline.SubmitRenderRequest(camera, request);
                    else
                    {
                        camera.targetTexture = target;
                        camera.Render();
                    }
                    yield return null;
                }
                RenderTexture before = RenderTexture.active;
                RenderTexture.active = target;
                var picture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                picture.ReadPixels(new Rect(0f, 0f, target.width, target.height), 0, 0);
                picture.Apply();
                RenderTexture.active = before;
                for (int i = 1; i < 8; i++) light += picture.GetPixel(target.width * i / 8, target.height / 2).grayscale / 7f;
                File.WriteAllBytes(Folder + "/" + (++shot).ToString("00") + "_" + p.name + ".png", picture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(picture);
                log.AppendLine(p.name + ": light " + light.ToString("0.00") + " strands " + system.StrandCount + " drops " + system.DropCount + " marks " + system.Marks.BodyCount + "/" + system.Marks.WallCount);
            }
            foreach (Shader shader in new[] { book.strandShader, book.dropShader, book.stampShader, book.groundShader, book.markShader })
            foreach (var m in ShaderUtil.GetShaderMessages(shader)) log.AppendLine(shader.name + " " + m.severity + " " + m.file + ":" + m.line + " " + m.message);
        }

        /// <summary>Копия префаба в позе из клипа. Живёт только на время съёмки.</summary>
        private static Transform Actor(string prefab, string clip, float time, Vector3 at, Quaternion turn)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(prefab);
            if (source == null) return null;
            GameObject made = UnityEngine.Object.Instantiate(source, at, turn, stage.transform);
            foreach (UnityEngine.Object part in AssetDatabase.LoadAllAssetsAtPath(clip))
            {
                if (!(part is AnimationClip pose) || pose.name.StartsWith("__preview")) continue;
                pose.SampleAnimation(made.GetComponentInChildren<Animator>().gameObject, time);
                made.transform.SetPositionAndRotation(at, turn);
                break;
            }
            return made.transform;
        }

        private static void Hit(BloodBook book, string move, int blow, float freeze, Vector3 at, Quaternion facing, Transform[] victims, Transform her)
        {
            BloodMove m = book.Find(move, blow);
            foreach (Transform victim in victims)
            {
                if (victim == null) continue;
                Vector3 way = victim.position - at;
                way.y = 0f;
                system.Wound(m, victim, way.normalized, move != "Katana_1", freeze, 1f);
                system.Marks.SplashOn(her, victim.position + Vector3.up * 1.2f, 0.7f);
                system.Marks.Bloody(her, 0.3f);
            }
            system.Play(m.swing, at + Vector3.up * m.swingHeight, facing, null, freeze);
        }

        /// <summary>Проверка на чужом арте: враг без Humanoid-аватара, болванка из мешей без скелета и увеличенный враг.</summary>
        private static void Others(BloodBook book, Vector3 at, Quaternion facing, Transform her)
        {
            if (her != null) her.gameObject.SetActive(false);
            const string enemy = "Assets/Characters/Enemy/Enemy.prefab", idle = "Assets/Characters/Enemy/Animations/Enemy_Idle.fbx";
            Quaternion turn = facing * Quaternion.Euler(0f, 180f, 0f);
            Transform bones = Actor(enemy, idle, 0.2f, at + facing * new Vector3(-1.5f, 0f, 2f), turn);
            if (bones != null) bones.GetComponentInChildren<Animator>().avatar = null;
            Transform giant = Actor(enemy, idle, 0.9f, at + facing * new Vector3(1.9f, 0f, 3f), turn);
            if (giant != null) giant.localScale = Vector3.one * 1.8f;

            var golem = new GameObject("golem").transform;
            golem.SetParent(stage.transform, false);
            golem.SetPositionAndRotation(at + facing * new Vector3(0.1f, 0f, 2f), turn);
            void Piece(PrimitiveType type, Vector3 place, Vector3 size)
            {
                GameObject piece = GameObject.CreatePrimitive(type);
                UnityEngine.Object.DestroyImmediate(piece.GetComponent<Collider>());
                piece.transform.SetParent(golem, false);
                piece.transform.localPosition = place;
                piece.transform.localScale = size;
            }
            Piece(PrimitiveType.Cube, new Vector3(0f, 1.05f, 0f), new Vector3(0.75f, 0.8f, 0.45f));
            Piece(PrimitiveType.Sphere, new Vector3(0f, 1.7f, 0f), Vector3.one * 0.45f);
            Piece(PrimitiveType.Capsule, new Vector3(0f, 0.35f, 0f), new Vector3(0.5f, 0.35f, 0.4f));

            foreach (Transform body in new[] { bones, golem, giant })
            {
                if (body == null) continue;
                foreach (string move in new[] { "Katana_1", "Katana_2" }) system.Wound(book.Find(move, 0), body, facing * Vector3.forward, false, 0f, 0.3f);
                for (int i = 0; i < 3; i++) system.Marks.SplashOn(body, at + Vector3.up * 1.3f, 1f);
                log.AppendLine("  " + body.name + " parts " + new BloodSkin(body).Parts.Count + " height " + new BloodSkin(body).Height.ToString("0.00"));
            }
        }

        /// <summary>Трое подряд у самой стены: видно, что остаётся на ней.</summary>
        private static void AtWall(BloodBook book, Vector3 wall, Vector3 face)
        {
            Vector3 along = Vector3.Cross(Vector3.up, face);
            string[] moves = { "Katana_1", "В упор", "Katana_4" };
            for (int i = 0; i < moves.Length; i++)
            {
                BloodMove m = book.Find(moves[i], 1);
                Vector3 at = wall + face * 1.1f + along * (1.7f * (i - 1)) + Vector3.down * 0.3f;
                system.Play(m.wound, at, Quaternion.LookRotation(-face));
                system.Play(m.kill, at, Quaternion.LookRotation(-face));
            }
        }
    }
}
