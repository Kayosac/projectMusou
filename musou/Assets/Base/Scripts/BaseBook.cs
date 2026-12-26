using System;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Все числа и всё содержимое базы одним файлом: блок питания, платы с портами и дорожками, модули. Диздок, раздел «База».
    /// Лежит в Base/Resources/BaseBook.asset, крутить в инспекторе. Новая плата или модуль в списке это новая запись; код нужен только новому действию модуля (BaseGear).
    /// </summary>
    [CreateAssetMenu(menuName = "Musou/База")]
    public sealed class BaseBook : ScriptableObject
    {
        [Serializable]
        public sealed class Step
        {
            [Tooltip("Сколько питания даёт")] public int supply;
            [Tooltip("Сколько тока стоит дойти сюда с прошлой ступени")] public int price;
        }

        [Serializable]
        public sealed class Port
        {
            public string name;
            [Tooltip("Большой порт принимает только большие модули, малый только малые")] public bool large;
            [Tooltip("Место на плате от её середины, м: вправо и вглубь")] public Vector2 at;
        }

        [Serializable]
        public sealed class Track
        {
            public string from, to;
            [Tooltip("Точки, где дорожка поворачивает. Пусто — прямая")] public Vector2[] bends = new Vector2[0];
        }

        public enum Fate { Burnt, Alive, Dead }

        public enum Found { No, Gate, Trials }

        public enum Habit { None, Hammer, Spyglass }

        /// <summary>Модуль, впаянный в плату навсегда.</summary>
        [Serializable]
        public sealed class Solder
        {
            [Tooltip("Burnt частично обгорел, Alive светится всегда, Dead мёртвый")] public Fate fate;
            public Vector2 at;
        }

        [Serializable]
        public sealed class Board
        {
            [Tooltip("Имя для сохранения: после выхода игры не менять")] public string id;
            public string title;
            [Tooltip("Есть с самого начала")] public bool given;
            [Tooltip("Где её находят: Gate лежит у ворот хранилища, пока не забрали; Trials приходит, если вышла и прошла все испытания карты")] public Found found;
            [Tooltip("Что пишет плашка, когда её подобрали")] public string about;
            [Tooltip("Модель из Base/Art. Пусто — плата соберётся сама из коробок по портам и дорожкам")] public GameObject model;
            [Tooltip("Модуль, который приходит вместе с платой, и порт, где он уже стоит")] public string brings, bringsTo;
            [Tooltip("Где на плате ходят жители: прямоугольники от её середины, м. Соседние должны перекрываться")] public Rect[] walks = new Rect[0];
            [Tooltip("Сколько питания ест сама плата")] public int draw;
            [Tooltip("Место середины и размер, м. Плата шириной 6 это примерно треть экрана")] public Vector2 at, size;
            public Port[] ports = new Port[0];
            public Track[] tracks = new Track[0];
            public Solder[] solders = new Solder[0];
        }

        [Serializable]
        public sealed class Module
        {
            [Tooltip("Имя для сохранения и для BaseGear: не менять")] public string id;
            public string title;
            [Tooltip("Знак на модуле")] public string sign;
            public bool large;
            [Tooltip("Модель из Base/Art, низ на нуле. Пусто — коробка со знаком")] public GameObject model;
            [Tooltip("Житель, который появляется вместе с модулем")] public GameObject resident;
            [Tooltip("Цвет его голограммы")] public Color tint = Color.white;
            [Tooltip("Чем занят, когда не гуляет")] public Habit habit;
            [Tooltip("Сколько ест: сейчас и после прокачки")] public int draw, drawGrown;
            [Tooltip("Что даёт. {0} и {1} это числа из списков ниже")] public string gives;
            [Tooltip("Что даёт прокачка, коротко")] public string grows;
            [Tooltip("Числа до прокачки")] public float[] values = new float[0];
            [Tooltip("Числа после прокачки. Пусто — не прокачивается")] public float[] grown = new float[0];
            public bool Grows => grown.Length > 0;

            /// <summary>Что даёт, с числами.</summary>
            public string About(float[] numbers) => Say(gives, numbers);
            /// <summary>Что даст прокачка, с числами.</summary>
            public string Grown => Say(grows, grown);

            private static readonly System.Globalization.CultureInfo Russian = new System.Globalization.CultureInfo("ru-RU");
            private static string Say(string words, float[] numbers) => string.Format(Russian, words, Array.ConvertAll(numbers, v => (object)v));
        }

        /// <summary>Два модуля на портах, соединённых дорожкой: пока оба работают, есть бонус.</summary>
        [Serializable]
        public sealed class Pair
        {
            [Tooltip("Имена модулей. b пустое — тот, кого a сейчас прокачивает")] public string a, b;
            [Tooltip("Что пишет база, когда дорожка загорелась")] public string gives;
            [Tooltip("Число бонуса, см. BaseGear и BaseStore")] public float value;
        }

        [Header("Питание")]
        [Tooltip("Ступени блока питания, первая есть сразу")]
        public Step[] power =
        {
            new Step { supply = 3 }, new Step { supply = 4, price = 10 }, new Step { supply = 5, price = 15 }, new Step { supply = 6, price = 20 }, new Step { supply = 7, price = 25 },
        };

        [Header("«Второй шанс»: с чем встаёт, доли от полного")]
        [Range(0f, 1f)] public float riseHealth = 1f / 3f;
        [Range(0f, 1f)] public float riseMateriality = 0.5f;

        [Header("Прокачка у Механика")]
        [Tooltip("Сколько тока стоит: малый модуль и большой")] public Vector2Int growPrice = new Vector2Int(10, 15);
        [Tooltip("Сколько минут настоящего времени")] public float growMinutes = 8f;

        [Header("Камера")]
        [Range(30f, 89f), Tooltip("Насколько смотрит сверху вниз, градусы: 89 — отвесно")] public float pitch = 57f;
        [Range(10f, 60f), Tooltip("Угол обзора. Меньше — ровнее, без перспективы")] public float lens = 24f;

        [Tooltip("Всё вокруг плат: корпус, свет, картинка")] public GameObject scene;

        [Header("Содержимое")]
        public Board[] boards =
        {
            new Board
            {
                id = "sealed", title = "Запаянная", given = true, at = new Vector2(-3.35f, 0f), size = new Vector2(3.3f, 4.4f),
                solders = new[]
                {
                    new Solder { fate = Fate.Burnt, at = new Vector2(-0.7f, 0.85f) }, new Solder { fate = Fate.Alive, at = new Vector2(0.7f, 0.85f) },
                    new Solder { fate = Fate.Dead, at = new Vector2(-0.7f, -0.3f) }, new Solder { fate = Fate.Dead, at = new Vector2(0.7f, -0.3f) },
                    new Solder { fate = Fate.Dead, at = new Vector2(-0.7f, -1.45f) }, new Solder { fate = Fate.Dead, at = new Vector2(0.7f, -1.45f) },
                },
            },
            new Board
            {
                id = "work1", title = "Рабочая 1", found = Found.Gate, about = "Плата для базы, теперь твоя", draw = 1, at = new Vector2(1.7f, 0f), size = new Vector2(5.9f, 4.72f), brings = "mechanic", bringsTo = "C",
                walks = new[] { new Rect(-2.55f, -0.33f, 3.93f, 0.1f), new Rect(-2.55f, -1.75f, 0.75f, 1.52f), new Rect(1.26f, -1.3f, 0.12f, 1.07f), new Rect(1.26f, -1.75f, 1.05f, 0.7f) },
                ports = new[]
                {
                    new Port { name = "A", at = new Vector2(-2.05f, 0.65f) }, new Port { name = "B", at = new Vector2(-0.2f, 0.65f) }, new Port { name = "C", at = new Vector2(2.05f, 0.65f) },
                    new Port { name = "D", large = true, at = new Vector2(-0.2f, -1.2f) },
                },
                tracks = new[] { new Track { from = "A", to = "B" }, new Track { from = "B", to = "D" } },
            },
            new Board
            {
                id = "work2", title = "Рабочая 2", found = Found.Trials, about = "За оба испытания", draw = 1, at = new Vector2(6.85f, 0.29f), size = new Vector2(3.7f, 5.3f),
                walks = new[] { new Rect(1.22f, -2.1f, 0.1f, 4f), new Rect(0.15f, 1f, 1.17f, 0.5f) },
                ports = new[]
                {
                    new Port { name = "E", at = new Vector2(-0.95f, 1.65f) }, new Port { name = "F", large = true, at = new Vector2(-0.35f, -0.05f) }, new Port { name = "G", large = true, at = new Vector2(-0.35f, -1.75f) },
                },
                tracks = new[] { new Track { from = "E", to = "F" }, new Track { from = "F", to = "G" } },
            },
        };

        public Pair[] pairs =
        {
            new Pair { a = "cure", b = "chance", gives = "встаёт с полным здоровьем", value = 1f },
            new Pair { a = "drum", b = "partner", gives = "на каждый ПКМ робот даёт два залпа", value = 2f },
            new Pair { a = "mechanic", b = "", gives = "прокачка вдвое быстрее", value = 2f },
        };

        public Module[] modules =
        {
            new Module { id = "drum", title = "Барабан", sign = "弾", draw = 1, drawGrown = 2, gives = "{0} патронов вместо 6", grows = "{0} патронов", values = new[] { 8f }, grown = new[] { 10f } },
            new Module { id = "swap", title = "Переброс", sign = "換", draw = 1, drawGrown = 2, gives = "{0} перебросов карточек вместо 3", grows = "{0} перебросов", values = new[] { 5f }, grown = new[] { 7f } },
            new Module { id = "rush", title = "Форсаж", sign = "速", draw = 1, drawGrown = 2, gives = "«Разгон» через {0} с бега вместо 1,5, «Пуля» через {1} с вместо 4", grows = "через {0} и {1} с", values = new[] { 1f, 2.5f }, grown = new[] { 0.5f, 1.5f } },
            new Module { id = "cure", title = "Аптечка", sign = "癒", draw = 1, drawGrown = 2, gives = "Испытание лечит половину здоровья вместо трети", grows = "лечит три четверти", values = new[] { 0.5f }, grown = new[] { 0.75f } },
            new Module { id = "partner", title = "Напарник", sign = "友", large = true, draw = 2, drawGrown = 3, gives = "Вылазка начинается с выбора одного робота", grows = "сразу оба робота", values = new[] { 1f }, grown = new[] { 2f } },
            new Module { id = "chance", title = "Второй шанс", sign = "命", large = true, draw = 2, drawGrown = 3, gives = "Встаёт вместо смерти, {0} раз за вылазку", grows = "{0} раза за вылазку", values = new[] { 1f }, grown = new[] { 2f } },
            new Module { id = "mechanic", title = "Механик", sign = "工", draw = 1, drawGrown = 1, gives = "Житель. Прокачивает модули", tint = new Color(1f, 0.36f, 0.05f), habit = Habit.Hammer },
            new Module { id = "mapper", title = "Картограф", sign = "図", draw = 1, drawGrown = 1, gives = "Житель. Показывает, где остался ток", tint = new Color(0.08f, 0.55f, 1f), habit = Habit.Spyglass },
        };

        private static BaseBook open;

        /// <summary>Файл автора. Пропал — числа из кода.</summary>
        public static BaseBook Open()
        {
            if (open == null) open = Resources.Load<BaseBook>("BaseBook");
            if (open == null) open = CreateInstance<BaseBook>();
            return open;
        }

        public Board BoardOf(string id) => Array.Find(boards, b => b.id == id);
        public int PriceOf(Module module) => module.large ? growPrice.y : growPrice.x;
        public Module ModuleOf(string id) => Array.Find(modules, m => m.id == id);
    }
}
