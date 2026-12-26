using System;
using System.Collections.Generic;

namespace Musou
{
    /// <summary>
    /// Добыча вылазки для базы: модули за испытания. Пройденное испытание даёт один случайный, которого ещё нет. Вышла — он её, погибла — он снова среди наград.
    /// Модуль, который приходит вместе с платой (Механик), здесь не выпадает. Водит это ShoreRun, показывает RunHud.
    /// </summary>
    public sealed class BaseLoot
    {
        private readonly BaseStore store;
        private readonly List<BaseBook.Module> carried = new List<BaseBook.Module>();
        private readonly Random dice = new Random();

        public BaseLoot(BaseStore store) => this.store = store;

        /// <summary>Что она несёт.</summary>
        public IReadOnlyList<BaseBook.Module> Carried => carried;

        /// <summary>Досталось что-то для базы: название и что оно даёт.</summary>
        public event Action<string, string> Found;

        /// <summary>Из чего сейчас выпадает награда.</summary>
        public List<BaseBook.Module> Left()
        {
            var left = new List<BaseBook.Module>();
            if (BaseStore.Off) return left;
            foreach (BaseBook.Module row in store.Book.modules)
                if (store.Find(row.id) == null && !carried.Contains(row) && !Array.Exists(store.Book.boards, b => b.brings == row.id)) left.Add(row);
            return left;
        }

        /// <summary>Испытание пройдено. Все модули уже есть — ничего не даёт.</summary>
        public void Draw()
        {
            List<BaseBook.Module> left = Left();
            if (left.Count == 0) return;
            BaseBook.Module row = left[dice.Next(left.Count)];
            carried.Add(row);
            Found?.Invoke(row.title, row.About(row.values));
        }

        /// <summary>Нашла плату: она её сразу и насовсем.</summary>
        public void Take(BaseBook.Board board)
        {
            Give(board);
            Found?.Invoke(board.title, board.about);
        }

        private void Give(BaseBook.Board board)
        {
            store.Missed.AddRange(store.GiveBoard(board));
            store.Fresh.Add(board);
        }

        /// <summary>Вышла: всё, что несла, теперь на базе.</summary>
        /// <param name="all">Прошла все испытания карты: за это есть плата.</param>
        public void Bank(bool all)
        {
            if (all && !BaseStore.Off)
                foreach (BaseBook.Board board in store.Book.boards) if (board.found == BaseBook.Found.Trials && !store.Has(board)) { Give(board); break; }
            foreach (BaseBook.Module row in carried) store.GiveModule(row);
            carried.Clear();
        }

        /// <summary>Погибла или бросила вылазку.</summary>
        public void Drop() => carried.Clear();
    }
}
