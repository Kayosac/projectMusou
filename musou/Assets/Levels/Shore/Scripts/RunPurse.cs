using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Ток, который уже вынесен, и источники, которые от этого пусты насовсем. Лежит в файле и переживает перезапуск игры.
    /// Пишется только на выходе из вылазки и по F12. Проверки до начала игры ставят в Place свой файл: файл автора не трогать.
    /// </summary>
    public sealed class RunPurse
    {
        [Serializable]
        private sealed class Page
        {
            public int total;
            public List<string> spent = new List<string>();
        }

        /// <summary>Другой файл вместо обычного. Пусто — обычный, current.json в persistentDataPath.</summary>
        public static string Place { get; set; }
        public static string Home => string.IsNullOrEmpty(Place) ? Path.Combine(Application.persistentDataPath, "current.json") : Place;

        private readonly HashSet<string> spent = new HashSet<string>();
        private string path;

        /// <summary>Ток обнулили, для проб. База забывает и потраченное.</summary>
        public event Action Cleared;

        public RunPurse() => Open(Home);

        public int Total { get; private set; }

        public bool IsSpent(string source) => spent.Contains(source);

        /// <summary>Читает другой файл и дальше пишет в него. Нет такого — всё с нуля.</summary>
        public void Open(string file)
        {
            path = file;
            Total = 0;
            spent.Clear();
            if (!File.Exists(path)) return;
            try
            {
                Page page = JsonUtility.FromJson<Page>(File.ReadAllText(path));
                Total = page.total;
                spent.UnionWith(page.spent);
            }
            catch (Exception e)
            {
                // Испорченный файл не затираем: вдруг его можно спасти руками.
                string aside = path + ".broken";
                Debug.LogWarning($"[Run] Не прочитать {path}, начинаю с нуля, прежний отложен в {aside}: {e.Message}");
                try { File.Copy(path, aside, true); }
                catch (IOException) { }
            }
        }

        /// <summary>Вынесла: ток её, взятые источники больше не наполнятся.</summary>
        public void Bank(int amount, IEnumerable<string> sources)
        {
            int before = spent.Count;
            Total += amount;
            spent.UnionWith(sources);
            if (amount != 0 || spent.Count != before) Save();
        }

        /// <summary>Всё сначала, для проб.</summary>
        public void Clear()
        {
            Total = 0;
            spent.Clear();
            Save();
            Cleared?.Invoke();
        }

        private void Save()
        {
            var page = new Page { total = Total, spent = new List<string>(spent) };
            page.spent.Sort(StringComparer.Ordinal);
            try
            {
                // Сначала рядом, потом на место: оборвётся посреди записи — прежний файл цел.
                string draft = path + ".new";
                File.WriteAllText(draft, JsonUtility.ToJson(page, true));
                if (File.Exists(path)) File.Replace(draft, path, null);
                else File.Move(draft, path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[Run] Ток не сохранился в {path}: {e.Message}");
            }
        }
    }
}
