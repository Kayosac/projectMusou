using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Позы, лица и сцены героини для окон. Всё лежит в Resources/HeroMoods.txt, как писать — объяснено в его начале. Код от правки не пересобирается.
    /// </summary>
    public sealed class HeroMoods
    {
        // Числа позы подряд. Тройка: у корпуса и головы наклон вперёд, поворот и крен вправо в градусах, у мест метры вправо, вверх и к зрителю.
        public const int Hips = 0, HipsTurn = 3, Chest = 6, Head = 9, LeftFoot = 12, RightFoot = 15, Right = 18, Left = 32, Count = 46;
        // Внутри руки: насколько она наша, а не из клипа; кисть от груди; куда смотрит ствол или клинок; куда верх оружия; куда локоть; плечо вверх.
        public const int Own = 0, At = 1, Way = 4, Top = 7, Elbow = 10, Shrug = 13;

        public sealed class Face
        {
            public readonly Dictionary<string, float> Shapes = new Dictionary<string, float>();
            public Vector2 Eyes; // добавка к взгляду, градусы
        }

        public sealed class Step
        {
            public float At, Pace = 1f, Turns;
            public string Pose, Face;
            public Vector2? Look;  // куда смотрит: вправо и вверх на картинке. Нет — куда попросило окно
            public bool Free, Shut; // снова слушается окна; моргнула
        }

        public sealed class Scene
        {
            public readonly List<Step> Steps = new List<Step>();
            public float Time, From;  // сколько длится и с какой секунды идёт по кругу
            public int First;         // шаг, с которого по кругу
            public bool Loops;
        }

        private static readonly Dictionary<string, int> Triples = new Dictionary<string, int> { ["таз"] = Hips, ["бёдра"] = HipsTurn, ["корпус"] = Chest, ["голова"] = Head, ["стопа_л"] = LeftFoot, ["стопа_п"] = RightFoot };

        public readonly Dictionary<string, float[]> Poses = new Dictionary<string, float[]>();
        public readonly Dictionary<string, Face> Faces = new Dictionary<string, Face>();
        public readonly Dictionary<string, Scene> Scenes = new Dictionary<string, Scene>();

        private static HeroMoods book;

        public static HeroMoods Book
        {
            get
            {
                if (book != null) return book;
                var text = Resources.Load<TextAsset>("HeroMoods");
                if (text == null) Debug.LogWarning("[Hero] Нет поз для окон: Assets/Combat/Resources/HeroMoods.txt");
                return book = Read(text != null ? text.text : "");
            }
        }

        public static HeroMoods Read(string text)
        {
            var made = new HeroMoods();
            float[] pose = null;
            Face face = null;
            Scene scene = null;
            int number = 0;
            foreach (string raw in text.Split('\n'))
            {
                number++;
                int note = raw.IndexOf('#');
                string[] word = (note < 0 ? raw : raw.Substring(0, note)).Split(new[] { ' ', '\t', '\r', '|' }, System.StringSplitOptions.RemoveEmptyEntries);
                if (word.Length == 0) continue;
                try
                {
                    if (word[0] == "поза")
                    {
                        (pose, face, scene) = (new float[Count], null, null);
                        if (word.Length > 2) made.Poses[word[2]].CopyTo(pose, 0);
                        made.Poses[word[1]] = pose;
                    }
                    else if (word[0] == "лицо")
                    {
                        (pose, face, scene) = (null, new Face(), null);
                        if (word.Length > 2)
                        {
                            foreach (KeyValuePair<string, float> one in made.Faces[word[2]].Shapes) face.Shapes[one.Key] = one.Value;
                            face.Eyes = made.Faces[word[2]].Eyes;
                        }
                        made.Faces[word[1]] = face;
                    }
                    else if (word[0] == "сцена")
                    {
                        (pose, face, scene) = (null, null, new Scene());
                        made.Scenes[word[1]] = scene;
                    }
                    else if (pose != null) Pose(pose, word);
                    else if (face != null)
                    {
                        if (word[0] == "глаза") face.Eyes = new Vector2(Number(word[1]), Number(word[2]));
                        else face.Shapes[word[0]] = Number(word[1]);
                    }
                    else if (scene != null) Add(scene, word);
                    else Debug.LogWarning("[Hero] HeroMoods.txt, строка " + number + ": непонятно, к чему это");
                }
                catch (System.Exception problem)
                {
                    Debug.LogWarning("[Hero] HeroMoods.txt, строка " + number + ": " + problem.Message);
                }
            }
            return made;
        }

        private static float Number(string word) => float.Parse(word, NumberStyles.Float, CultureInfo.InvariantCulture);

        private static void Pose(float[] pose, string[] word)
        {
            if (Triples.TryGetValue(word[0], out int from))
                for (int i = 0; i < 3; i++) pose[from + i] = Number(word[1 + i]);
            else if (word[0] == "правая" || word[0] == "левая")
            {
                int arm = word[0] == "правая" ? Right : Left;
                pose[arm + Own] = word.Length > 1 ? 1f : 0f;
                for (int i = 1; i < word.Length; i++) pose[arm + i - 1] = Number(word[i]);
            }
            else throw new System.FormatException("нет такой части тела: " + word[0]);
        }

        private static void Add(Scene scene, string[] word)
        {
            var step = new Step { At = Number(word[0]) };
            scene.Time = Mathf.Max(scene.Time, step.At);
            for (int i = 1; i < word.Length; i++)
                switch (word[i])
                {
                    case "поза": step.Pose = word[++i]; break;
                    case "лицо": step.Face = word[++i]; break;
                    case "темп": step.Pace = Number(word[++i]); break;
                    case "крутит": step.Turns = Number(word[++i]); break;
                    case "взгляд": step.Look = new Vector2(Number(word[i + 1]), Number(word[i + 2])); i += 2; break;
                    case "свободно": step.Free = true; break;
                    case "моргнула": step.Shut = true; break;
                    case "отсюда": (scene.From, scene.First) = (step.At, scene.Steps.Count); break;
                    case "сначала": scene.Loops = true; break;
                    case "конец": break;
                    default: throw new System.FormatException("нет такого слова: " + word[i]);
                }
            scene.Steps.Add(step);
        }
    }
}
