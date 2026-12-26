using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Что есть на базе и как это считается: платы, модули в портах, блок питания, потраченный ток, перегруз. Без картинки: её рисует BaseScreen.
    /// Ток приходит из RunPurse, а потраченное лежит здесь отдельно, поэтому от трат пустые источники не меняются.
    /// Сохраняется после каждого изменения в base.json рядом с current.json. Проверка ставит RunPurse.Place, и база уходит туда же.
    /// </summary>
    public sealed class BaseStore : IDisposable
    {
        /// <summary>Модуль, который есть у игрока.</summary>
        public sealed class Module
        {
            public BaseBook.Module Row;
            /// <summary>Прокачан.</summary>
            public bool IsGrown;
            /// <summary>Порт вида «work1/A». Пусто — лежит рядом с платами.</summary>
            public string Port = "";
            public bool IsOn;
            /// <summary>Ток за прокачку уже отдан: сорвалась, и вторая попытка бесплатна.</summary>
            public bool IsPaid;
            public bool IsSet => Port.Length > 0;
            public int Draw => IsGrown ? Row.drawGrown : Row.draw;
            public float[] Values => IsGrown ? Row.grown : Row.values;
        }

        /// <summary>Задача Механика: что прокачивает и сколько осталось.</summary>
        public sealed class Job
        {
            public Module What;
            /// <summary>Секунды настоящего времени. Ноль — готово, но новый уровень встанет только на базе.</summary>
            public float Left;
            /// <summary>В каких портах стояли он сам и модуль: вытащили любого — прогресс потерян.</summary>
            internal string By, At;
        }

        [Serializable]
        private sealed class Page
        {
            public int spent, power;
            public bool met;
            public string job;
            public float left;
            public List<string> boards = new List<string>();
            public List<Line> modules = new List<Line>();
        }

        [Serializable]
        private sealed class Line
        {
            public string id, port;
            public bool grown, on, paid;
        }

        /// <summary>Базы будто нет: вылазка начинается сразу и без модулей. Ставят проверки, которые её не касаются (BaseGuard).</summary>
        public static bool Off { get; set; }

        private readonly RunPurse purse;
        private readonly string path;
        private readonly List<BaseBook.Board> boards = new List<BaseBook.Board>();
        private readonly List<Module> modules = new List<Module>();
        private readonly System.Random dice = new System.Random();
        private int spent, power;
        private const string Worker = "mechanic";
        private const float Step = 0.1f;   // больше за кадр не засчитываем: свёрнутое окно не должно докачать одним прыжком, с
        private const float Rest = 10f;    // раз во столько секунд остаток пишется в файл: вдруг игра упадёт
        private float unsaved;

        public BaseStore(BaseBook book, RunPurse bank)
        {
            Book = book;
            purse = bank;
            path = FileFor(RunPurse.Home);
            Load();
            purse.Cleared += OnCleared;
        }

        public BaseBook Book { get; }
        public IReadOnlyList<BaseBook.Board> Boards => boards;
        public IReadOnlyList<Module> Modules => modules;
        /// <summary>Сколько тока можно потратить.</summary>
        public int Current => Mathf.Max(purse.Total - spent, 0);
        /// <summary>Сколько питания даёт блок и сколько просят платы с включёнными модулями.</summary>
        public int Supply => Book.power[power].supply;
        public int Demand
        {
            get
            {
                int sum = BoardDraw;
                foreach (Module module in modules) if (module.IsOn) sum += module.Draw;
                return sum;
            }
        }
        public int BoardDraw
        {
            get
            {
                int sum = 0;
                foreach (BaseBook.Board board in boards) sum += board.draw;
                return sum;
            }
        }
        /// <summary>Следующая ступень блока питания. Пусто — дальше некуда.</summary>
        public BaseBook.Step NextPower => power + 1 < Book.power.Length ? Book.power[power + 1] : null;
        /// <summary>Чем занят Механик. Пусто — ничем.</summary>
        public Job Task { get; private set; }
        /// <summary>Первое возвращение на базу с рабочей платой уже показано.</summary>
        public bool IsMet { get; private set; }
        /// <summary>Платы, которых игрок на базе ещё не видел.</summary>
        public List<BaseBook.Board> Fresh { get; } = new List<BaseBook.Board>();
        /// <summary>Кого вырубило, пока игрок был на вылазке: база покажет это, когда откроется.</summary>
        public List<Module> Missed { get; } = new List<Module>();
        /// <summary>Прокачка сорвалась.</summary>
        public event Action<Module> Broke;
        /// <summary>Есть хоть одна плата, куда можно что-то вставить.</summary>
        public bool CanBuild => boards.Exists(b => b.ports.Length > 0);

        public static string FileFor(string current)
        {
            string name = Path.GetFileName(current);
            return Path.Combine(Path.GetDirectoryName(current) ?? "", name.EndsWith("current.json") ? name.Substring(0, name.Length - "current.json".Length) + "base.json" : name + ".base.json");
        }

        public void Dispose()
        {
            purse.Cleared -= OnCleared;
            if (Task != null) Save();
        }

        /// <summary>Источник пуст насовсем.</summary>
        public bool IsSpent(string source) => purse.IsSpent(source);

        public Module Find(string id) => modules.Find(m => m.Row.id == id);
        public Module In(string port) => modules.Find(m => m.Port == port);

        /// <summary>Действует ли модуль. Пока его прокачивают, он ест, но не действует.</summary>
        public Module Working(string id)
        {
            Module module = Find(id);
            return module != null && module.IsOn && Task?.What != module ? module : null;
        }

        // ───────── Соседи ─────────

        /// <summary>Бонус, который сейчас даёт эта дорожка. Пусто — никакого.</summary>
        public BaseBook.Pair PairOn(BaseBook.Board board, BaseBook.Track track)
        {
            Module a = In(board.id + "/" + track.from), b = In(board.id + "/" + track.to);
            if (a == null || b == null) return null;
            foreach (BaseBook.Pair pair in Book.pairs) if (Match(pair, a, b) || Match(pair, b, a)) return pair;
            return null;
        }

        private bool Match(BaseBook.Pair pair, Module a, Module b)
        {
            if (a.Row.id != pair.a || Working(pair.a) == null) return false;
            return string.IsNullOrEmpty(pair.b) ? Task != null && Task.What == b : b.Row.id == pair.b && Working(pair.b) != null;
        }

        /// <summary>Действует ли пара хоть на одной дорожке.</summary>
        public BaseBook.Pair Bonus(string a, string b)
        {
            foreach (BaseBook.Board board in boards)
                foreach (BaseBook.Track track in board.tracks)
                {
                    BaseBook.Pair pair = PairOn(board, track);
                    if (pair != null && pair.a == a && (pair.b ?? "") == b) return pair;
                }
            return null;
        }

        // ───────── Прокачка ─────────

        /// <summary>Есть кому поручить: Механик вставлен, включён и свободен.</summary>
        public bool CanAsk => Task == null && Working(Worker) != null;
        /// <summary>Сколько тока он возьмёт. Уже заплачено — ноль.</summary>
        public int PriceOf(Module module) => module.IsPaid ? 0 : Book.PriceOf(module.Row);
        /// <summary>Этого можно отдать Механику, хватило бы тока.</summary>
        public bool Fits(Module module) => module.IsSet && module.IsOn && module.Row.Grows && !module.IsGrown;

        public bool Ask(Module module)
        {
            int price = PriceOf(module);
            if (!CanAsk || !Fits(module) || Current < price) return false;
            spent += price;
            module.IsPaid = true;
            Task = new Job { What = module, Left = Book.growMinutes * 60f, By = Find(Worker).Port, At = module.Port };
            Save();
            return true;
        }

        /// <summary>Время настоящее, идёт на базе, на вылазке и в паузе.</summary>
        public void Tick(float dt)
        {
            if (Task == null || Task.Left <= 0f) return;
            dt = Mathf.Min(dt, Step);
            Task.Left = Mathf.Max(Task.Left - dt * (Bonus(Worker, "")?.value ?? 1f), 0f);
            unsaved += dt;
            if (unsaved >= Rest || Task.Left <= 0f) Save();
        }

        /// <summary>Срок вышел: новый уровень и проверка перегруза. Звать только на базе. Возвращает, кого прокачал.</summary>
        public Module Finish(out List<Module> blown)
        {
            blown = null;
            if (Task == null || Task.Left > 0f) return null;
            Module done = Task.What;
            Task = null;
            done.IsGrown = true;
            blown = Settle();
            return done;
        }

        /// <summary>Механика или модуль вытащили либо вырубило: прогресс потерян.</summary>
        private void Guard()
        {
            if (Task == null) return;
            Module worker = Find(Worker), what = Task.What;
            if (worker != null && worker.IsOn && worker.Port == Task.By && what.IsOn && what.Port == Task.At) return;
            Task = null;
            Broke?.Invoke(what);
        }

        /// <summary>Первое возвращение показано, больше не повторится.</summary>
        public void Meet()
        {
            if (IsMet) return;
            IsMet = true;
            Save();
        }

        private BaseBook.Port PortOf(string key)
        {
            foreach (BaseBook.Board board in boards)
                foreach (BaseBook.Port port in board.ports)
                    if (Key(board, port) == key) return port;
            return null;
        }

        public static string Key(BaseBook.Board board, BaseBook.Port port) => board.id + "/" + port.name;

        public bool Fits(Module module, string port)
        {
            BaseBook.Port place = PortOf(port);
            return place != null && place.large == module.Row.large;
        }

        // ───────── Что делает игрок ─────────
        // Возвращают выключенных перегрузом, по порядку.

        /// <summary>Вставить в порт и включить. Кто там стоял, выходит из платы.</summary>
        public List<Module> Insert(Module module, string port)
        {
            if (!Fits(module, port) || module.Port == port) return new List<Module>();
            Module other = In(port);
            if (other != null) Drop(other);
            module.Port = port;
            module.IsOn = true;
            return Settle();
        }

        public void Remove(Module module)
        {
            Drop(module);
            Guard();
            Save();
        }

        /// <summary>Включить обратно то, что вырубило.</summary>
        public List<Module> TurnOn(Module module)
        {
            if (!module.IsSet || module.IsOn) return new List<Module>();
            module.IsOn = true;
            return Settle();
        }

        /// <summary>Следующая ступень блока питания. false — не хватает тока или дальше некуда.</summary>
        public bool BuyPower()
        {
            BaseBook.Step next = NextPower;
            if (next == null || Current < next.price) return false;
            spent += next.price;
            power++;
            Save();
            return true;
        }

        // ───────── Что приходит ─────────

        public bool Has(BaseBook.Board board) => boards.Contains(board);

        public List<Module> GiveBoard(BaseBook.Board board)
        {
            if (board == null || Has(board)) return new List<Module>();
            boards.Add(board);
            // Жилец платы уже стоит на своём месте и включён.
            BaseBook.Module guest = string.IsNullOrEmpty(board.brings) ? null : Book.ModuleOf(board.brings);
            if (guest != null)
            {
                Module made = Find(guest.id) ?? GiveModule(guest);
                string port = board.id + "/" + board.bringsTo;
                if (!made.IsSet && Fits(made, port)) (made.Port, made.IsOn) = (port, true);
            }
            return Settle();
        }

        public Module GiveModule(BaseBook.Module row)
        {
            if (Find(row.id) != null) return null;
            var made = new Module { Row = row };
            modules.Add(made);
            Save();
            return made;
        }

        // ───────── Для проб ─────────

        /// <summary>Закончить прокачку сейчас.</summary>
        public void Hasten()
        {
            if (Task != null) Task.Left = 0f;
        }

        public void Grant(int current) => purse.Bank(current, Array.Empty<string>());

        /// <summary>Всё сначала вместе с током и источниками.</summary>
        public void Reset()
        {
            Blank();
            purse.Clear();
            Save();
        }

        // ───────── Внутри ─────────

        private static void Drop(Module module)
        {
            module.Port = "";
            module.IsOn = false;
        }

        /// <summary>Перегруз: пока просят больше, чем есть, гаснет случайный из включённых. Только что вставленный тоже может попасть.</summary>
        private List<Module> Settle()
        {
            var blown = new List<Module>();
            while (Demand > Supply)
            {
                List<Module> on = modules.FindAll(m => m.IsOn);
                if (on.Count == 0) break; // одни платы просят больше, чем есть: выключать нечего
                Module unlucky = on[dice.Next(on.Count)];
                unlucky.IsOn = false;
                blown.Add(unlucky);
            }
            Guard();
            Save();
            return blown;
        }

        /// <summary>Ток обнулили клавишей для проб: потраченное тоже ноль, иначе получился бы долг.</summary>
        private void OnCleared()
        {
            spent = 0;
            Save();
        }

        private void Blank()
        {
            spent = power = 0;
            Task = null;
            IsMet = false;
            Fresh.Clear();
            Missed.Clear();
            boards.Clear();
            modules.Clear();
            foreach (BaseBook.Board board in Book.boards) if (board.given) boards.Add(board);
        }

        private void Load()
        {
            Blank();
            if (Off || !File.Exists(path)) return;
            try
            {
                Page page = JsonUtility.FromJson<Page>(File.ReadAllText(path));
                spent = page.spent;
                power = Mathf.Clamp(page.power, 0, Book.power.Length - 1);
                IsMet = page.met;
                foreach (string id in page.boards)
                {
                    BaseBook.Board board = Book.BoardOf(id);
                    if (board != null && !Has(board)) boards.Add(board);
                }
                foreach (Line line in page.modules)
                {
                    BaseBook.Module row = Book.ModuleOf(line.id);
                    if (row == null || Find(line.id) != null) continue;
                    var module = new Module { Row = row, IsGrown = line.grown && row.Grows, IsPaid = line.paid };
                    string port = line.port ?? "";
                    if (Fits(module, port) && In(port) == null) (module.Port, module.IsOn) = (port, line.on);
                    modules.Add(module);
                }
                Module what = string.IsNullOrEmpty(page.job) ? null : Find(page.job), worker = Find(Worker);
                if (what != null && worker != null && worker.IsOn && what.IsOn && !what.IsGrown) Task = new Job { What = what, Left = Mathf.Max(page.left, 0f), By = worker.Port, At = what.Port };
                if (Demand > Supply) Settle(); // числа в BaseBook поменяли, и прежняя расстановка больше не помещается
            }
            catch (Exception e)
            {
                // Испорченный файл не затираем: вдруг его можно спасти руками.
                string aside = path + ".broken";
                Debug.LogWarning($"[Base] Не прочитать {path}, начинаю с нуля, прежний отложен в {aside}: {e.Message}");
                try { File.Copy(path, aside, true); }
                catch (IOException) { }
                Blank();
            }
        }

        private void Save()
        {
            if (Off) return;
            unsaved = 0f;
            var page = new Page { spent = spent, power = power, met = IsMet, job = Task?.What.Row.id ?? "", left = Task?.Left ?? 0f };
            foreach (BaseBook.Board board in boards) page.boards.Add(board.id);
            foreach (Module module in modules) page.modules.Add(new Line { id = module.Row.id, port = module.Port, grown = module.IsGrown, on = module.IsOn, paid = module.IsPaid });
            try
            {
                string draft = path + ".new";
                File.WriteAllText(draft, JsonUtility.ToJson(page, true));
                if (File.Exists(path)) File.Replace(draft, path, null);
                else File.Move(draft, path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[Base] База не сохранилась в {path}: {e.Message}");
            }
        }
    }
}
