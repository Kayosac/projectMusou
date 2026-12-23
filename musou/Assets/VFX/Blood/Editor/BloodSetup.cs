using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>
    /// Собирает кровь: создаёт ассеты эффектов и книгу крови. То, что уже лежит на диске, не трогает.
    /// Запускается сам, пока рядом лежит setup.pending.txt, дальше только из меню Musou/Blood.
    /// </summary>
    public static class BloodSetup
    {
        private const string Root = "Assets/VFX/Blood";
        private const string EffectsPath = Root + "/Effects";
        public const string BookPath = Root + "/Resources/BloodBook.asset";
        private const string PendingPath = Root + "/Editor/setup.pending.txt";
        private const string LogPath = "Logs/BloodSetup.log";

        [InitializeOnLoadMethod]
        private static void RunOnce()
        {
            if (File.Exists(PendingPath)) EditorApplication.update += WaitAndRun;
        }

        /// <summary>Файл-просьба появился без пересборки скриптов — замечаем и так.</summary>
        private sealed class Watch : AssetPostprocessor
        {
            private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
            {
                if (!imported.Contains(PendingPath)) return;
                EditorApplication.update -= WaitAndRun;
                EditorApplication.update += WaitAndRun;
            }
        }

        private static void WaitAndRun()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorApplication.update -= WaitAndRun;
            if (!File.Exists(PendingPath)) return;
            // Строка «reset Имя» в файле возвращает к заводским только эффекты с таким именем: так обновляют часть набора, не трогая чужие правки.
            // Строка «bench» вместо кадров меряет скорость.
            string[] lines = File.ReadAllLines(PendingPath);
            string line = lines.FirstOrDefault(l => l.StartsWith("reset "));
            AssetDatabase.DeleteAsset(PendingPath);
            Build(false, line?.Substring(6).Trim());
            bool picture = lines.Contains("picture");
            if (lines.Contains("shots") && lines.Contains("bench")) BloodShots.After = () => BloodBench.Run(picture);
            if (lines.Contains("bench") && !lines.Contains("shots")) BloodBench.Run(picture);
            else BloodShots.Take(); // сразу проверяем картинку
        }

        [MenuItem("Musou/Blood/Собрать (создать недостающее)")]
        private static void BuildMissing() => Build(false);

        [MenuItem("Musou/Blood/Вернуть заводские настройки…")]
        private static void BuildAll()
        {
            if (EditorUtility.DisplayDialog("Кровь", "Все эффекты в Assets/VFX/Blood/Effects и книга крови вернутся к заводским. Ваши правки пропадут.", "Вернуть", "Отмена")) Build(true);
        }

        private static void Build(bool overwrite, string only = null)
        {
            var report = new StringBuilder();
            try
            {
                Directory.CreateDirectory(EffectsPath);
                Directory.CreateDirectory(Path.GetDirectoryName(BookPath));
                AssetDatabase.Refresh();
                int made = 0;
                foreach (var pair in BloodPresets.Effects())
                {
                    bool again = overwrite || !string.IsNullOrEmpty(only) && pair.Key.Contains(only);
                    if (Save(pair.Value, EffectsPath + "/" + pair.Key + ".asset", again)) made++;
                }
                AssetDatabase.SaveAssets();
                report.AppendLine("effects written: " + made + (overwrite ? ", reset" : ""));

                bool fresh = AssetDatabase.LoadAssetAtPath<BloodBook>(BookPath) == null;
                if (fresh || overwrite)
                {
                    var made2 = ScriptableObject.CreateInstance<BloodBook>();
                    made2.moves = BloodPresets.Moves(Effect);
                    made2.other = new BloodMove { name = "Любой другой", wound = Effect("Katana1_Wound"), kill = Effect("Kill_Fountain") };
                    made2.bodyFall = Effect("Body_Fall");
                    made2.step = Effect("Step");
                    Save(made2, BookPath, true);
                }
                var book = AssetDatabase.LoadAssetAtPath<BloodBook>(BookPath);
                Upgrade(book);
                book.strandShader = Load("BloodStrand");
                book.dropShader = Load("BloodDrop");
                book.stampShader = Load("BloodStamp");
                book.groundShader = Load("BloodGround");
                book.markShader = Load("BloodMark");
                book.keep = new[] { "Ground", "Mark" }.Select(n => AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/Blood/Shaders/Blood_" + n + ".mat")).ToArray();
                EditorUtility.SetDirty(book);
                AssetDatabase.SaveAssets();
                report.AppendLine("book: " + (fresh ? "created" : overwrite ? "reset" : "kept") + ", moves " + book.moves.Length);

                foreach (Shader shader in new[] { book.strandShader, book.dropShader, book.stampShader, book.groundShader, book.markShader })
                {
                    report.AppendLine(shader.name + (ShaderUtil.ShaderHasError(shader) ? " ERROR" : " ok"));
                    foreach (var m in ShaderUtil.GetShaderMessages(shader).Take(5)) report.AppendLine("  " + m.severity + " " + m.file + ":" + m.line + " " + m.message);
                }
                report.AppendLine("OK");
                Debug.Log("[Blood] Готово");
            }
            catch (Exception e)
            {
                report.AppendLine("FAILED " + e);
                Debug.LogException(e);
            }
            finally
            {
                Directory.CreateDirectory("Logs");
                File.WriteAllText(LogPath, report.ToString());
            }
        }

        /// <summary>Книга из прошлой версии: дописываем только то, чего в ней ещё не было. Правки автора остаются.</summary>
        private static void Upgrade(BloodBook book)
        {
            if (book.version >= 2) return;
            foreach (BloodMove made in BloodPresets.Moves(_ => null))
            foreach (BloodMove mine in book.moves)
            {
                if (mine.name != made.name || mine.blow != made.blow) continue;
                mine.cut = made.cut;
                mine.cutTurn = made.cutTurn;
            }
            book.version = 2;
        }

        private static Shader Load(string name)
        {
            string path = Root + "/Shaders/" + name + ".shader";
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            return shader != null ? shader : throw new FileNotFoundException("Нет шейдера", path);
        }

        private static BloodEffect Effect(string name) => AssetDatabase.LoadAssetAtPath<BloodEffect>(EffectsPath + "/" + name + ".asset");

        /// <summary>Пишет поверх старого ассета, а не вместо него: ссылки на него остаются целы.</summary>
        private static bool Save<T>(T made, string path, bool overwrite) where T : ScriptableObject
        {
            var old = AssetDatabase.LoadAssetAtPath<T>(path);
            if (old == null)
            {
                AssetDatabase.CreateAsset(made, path);
                return true;
            }
            if (overwrite)
            {
                made.name = old.name;
                EditorUtility.CopySerialized(made, old);
                EditorUtility.SetDirty(old);
            }
            UnityEngine.Object.DestroyImmediate(made);
            return overwrite;
        }
    }
}
