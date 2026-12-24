using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>
    /// Снимает героиню для окон в разных позах, без запуска игры: проверить новую позу или нового персонажа. Список в Logs/pause/poses.txt, по строке на снимок:
    /// имя, состояние аниматора, поза, лицо, поворот, метров по высоте, середина вбок и вверх, камера снизу, взгляд вправо и вверх, ширина, высота.
    /// Вместо позы можно «сцена:имя@секунда» или «сцена:имя@секунда@настроение»: проиграет до этой секунды. Имя «удар» — взмах катаной из игры. Строка «книга путь» берёт позы из другого файла, чтобы пробовать, не трогая игровой.
    /// </summary>
    internal static class HeroPoses
    {
        private const string Folder = "Logs/pause", PrefabPath = "Assets/Characters/Player/Player.prefab";
        private const float Frame = 1f / 30f;

        [MenuItem("Musou/Player/Снять позы для окон")]
        private static string Shoot()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            string list = Folder + "/poses.txt";
            if (prefab == null || !File.Exists(list)) return "нет префаба или " + list;
            HeroStage stage = HeroStage.Make(prefab.GetComponent<PlayerWeapons>());
            stage.gameObject.hideFlags = HideFlags.DontSave;
            int done = 0;
            string said = "";
            try
            {
                Animator body = stage.GetComponentInChildren<Animator>(true);
                foreach (string line in File.ReadAllLines(list))
                {
                    string[] part = line.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                    if (part.Length == 2 && part[0] == "книга") stage.Actor.Moods = HeroMoods.Read(File.ReadAllText(part[1]));
                    if (part.Length < 13 || line[0] == '#') continue;
                    float Number(string word) => float.Parse(word, CultureInfo.InvariantCulture);
                    var view = new HeroStage.View { Pose = part[1], Mood = "", Turn = Number(part[4]), Tall = Number(part[5]), Middle = new Vector2(Number(part[6]), Number(part[7])), Rise = Number(part[8]), Neck = new Vector2(-0.8f, 0.12f) };
                    var size = new Vector2(Number(part[11]), Number(part[12])) * 0.5f;
                    string[] scene = part[2].Split(':', '@');
                    if (scene[0] == "сцена") view.Mood = scene.Length > 3 ? scene[3] : scene[1];
                    stage.LookAt(new Vector2(Number(part[9]), Number(part[10])));
                    stage.Show(view, size);
                    body.Update(0f);
                    if (scene[0] == "сцена")
                    {
                        if (scene.Length > 3 && scene[1] == "удар") stage.Strike("Katana_1", 0.13f, 0.03f, 0.55f);
                        else if (scene.Length > 3) stage.Play(scene[1]);
                        for (float left = Number(scene[2]); left > 0f; left -= Frame)
                        {
                            body.Update(Mathf.Min(left, Frame));
                            stage.Draw(Mathf.Min(left, Frame));
                        }
                    }
                    else stage.Actor.Put(part[2], part[3]);
                    for (int i = 0; i < 2; i++) // первый раз видеокарта ещё не готова
                    {
                        body.Update(0f);
                        stage.Draw(0f);
                    }
                    Save((RenderTexture)stage.Picture, Folder + "/" + part[0] + ".png");
                    said += "\n" + part[0] + ": " + stage.Actor.Strain;
                    done++;
                }
            }
            finally
            {
                Object.DestroyImmediate(stage.gameObject);
            }
            File.WriteAllText(Folder + "/poses.log", said);
            return "снято " + done;
        }

        private static void Save(RenderTexture from, string path)
        {
            RenderTexture was = RenderTexture.active;
            RenderTexture.active = from;
            var picture = new Texture2D(from.width, from.height, TextureFormat.RGBA32, false);
            picture.ReadPixels(new Rect(0f, 0f, from.width, from.height), 0, 0);
            RenderTexture.active = was;
            File.WriteAllBytes(path, picture.EncodeToPNG());
            Object.DestroyImmediate(picture);
        }
    }
}
