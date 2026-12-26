using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Источники тока на берегу: где стоят и сколько дают. Весь список здесь, новый источник — это новая строка.
    /// Числа из диздока, раздел «Ток, выход и орда». Как источник выглядит и как его берут, решает RunSources.
    /// </summary>
    public static class ShoreSources
    {
        public sealed class Row
        {
            /// <summary>Постоянное имя: по нему помним, что источник пуст. У стоящего в игре не менять.</summary>
            public readonly string Name;
            /// <summary>На каком острове.</summary>
            public readonly Type Isle;
            /// <summary>Место в координатах острова. По высоте можно ошибиться на метр: на пол он опускается сам.</summary>
            public readonly Vector3 At;
            /// <summary>Сколько в нём тока.</summary>
            public readonly int Amount;
            /// <summary>Насколько он толст вместе с тем, на чём стоит, м: ближе к середине героине не подойти.</summary>
            public readonly float Size;
            /// <summary>Стоит на крыше вещи с таким именем, на ближайшей к At. Пусто — прямо в At. Для вещей, которые остров каждый раз ставит по-своему.</summary>
            public readonly string On;
            /// <summary>Вещь острова с таким именем горит от него и гаснет вместе с ним. Пусто — никакая.</summary>
            public readonly string Feeds;

            public Row(string name, Type isle, Vector3 at, int amount, float size, string on = null, string feeds = null)
            {
                Name = name;
                Isle = isle;
                At = at;
                Amount = amount;
                Size = size;
                On = on;
                Feeds = feeds;
            }
        }

        public static readonly Row[] All =
        {
            // Крыша надстройки большого траулера, у задней стенки рубки. С палубы сюда запрыгивают.
            new Row("seabed.trawler", typeof(ShoreSeabed), ShoreSeabed.Ship.Point(new Vector3(2.6f, 3.2f, 3f)), 30, 1f),
            // Палуба маленького, ближе к корме. Достать можно и с песка.
            new Row("seabed.boat", typeof(ShoreSeabed), new Vector3(57.4f, 1.95f, -61.7f), 10, 1.6f),
            new Row("road.car.south", typeof(ShoreRoad), new Vector3(ShoreRoad.Middle, 0f, -98f), 5, 1.6f, "Машина"),
            new Row("road.car.middle", typeof(ShoreRoad), new Vector3(ShoreRoad.Middle, 0f, 4f), 5, 1.6f, "Машина"),
            new Row("road.car.north", typeof(ShoreRoad), new Vector3(ShoreRoad.Middle, 0f, 104f), 5, 1.6f, "Машина"),
            // До самой лампы не допрыгнуть, поэтому берут её у подножия башни, на скале. Лампа гаснет вместе с источником.
            new Row("beacon.lamp", typeof(ShoreBeacon), new Vector3(0f, 4.6f, -4f), 25, 1f, feeds: "Огонь"),
            // Верхняя крыша обломка, рядом с огнём. Наверх в два прыжка.
            new Row("depot.shield", typeof(ShoreDepot), new Vector3(-12.6f, 6.4f, 9.6f), 20, 1f, feeds: "Огонь"),
            // У опоры дорожного щита, на земле.
            new Row("scrap.sign", typeof(ShoreScrap), new Vector3(8.4f, 0.1f, 8.6f), 10, 1f),
        };
    }
}
