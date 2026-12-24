using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Musou
{
    /// <summary>Остров, над которым сейчас работаем.</summary>
    public enum ShoreIsle
    {
        [InspectorName("Как выпадет")] Any,
        [InspectorName("Плато")] Plateau,
        [InspectorName("Ущелье")] Gorge,
        [InspectorName("Дорога")] Road,
        [InspectorName("Морское дно")] Seabed,
    }

    /// <summary>
    /// Список всех островов берега. Новый остров вписать сюда: в Big, если он большой, или в Wandering, если бродячий.
    /// Отсюда его возьмут и вылазка, и площадка, где острова стоят по сетке (ShoreYard).
    /// </summary>
    public static class ShoreIsles
    {
        /// <summary>Большие острова. Первое всегда хранилище, дальше в том же порядке, что в ShoreIsle.</summary>
        public static List<ShorePiece> Big() => new List<ShorePiece> { new ShoreVault(), new ShorePlateau(), new ShoreGorge(), new ShoreRoad(), new ShoreSeabed() };
        public static List<ShorePiece> Wandering() => new List<ShorePiece> { new ShoreBeacon(), new ShoreScrap(), new ShoreOrgan(), new ShoreDepot() };

        /// <summary>Кто попал на карту: хранилище и ещё трое, вперемешку. Остров, над которым работаем, есть всегда и стоит первым: с него начинается вылазка.</summary>
        public static List<ShorePiece> Draw(Random random, ShoreIsle focus, int seed)
        {
            List<ShorePiece> others = Big();
            ShorePiece vault = others[0], first = focus == ShoreIsle.Any ? null : others[(int)focus];
            others.RemoveAt(0);
            others.Remove(first);
            ShoreLayout.Shuffle(others, random);
            var drawn = new List<ShorePiece> { vault };
            if (first != null) drawn.Add(first);
            for (int i = 0; drawn.Count < 4; i++) drawn.Add(others[i]);
            ShoreLayout.Shuffle(drawn, random);
            if (first != null)
            {
                drawn.Remove(first);
                drawn.Insert(0, first);
            }
            foreach (ShorePiece piece in drawn) piece.Seed = Own(piece, seed);
            return drawn;
        }

        /// <summary>Своё число острова на карте с таким числом: от него зависят рваные края, камни и всё случайное.</summary>
        public static int Own(ShorePiece piece, int seed) => seed * 101 + piece.Name.Length * 7;
    }
}
