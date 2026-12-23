using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>
    /// Заводской набор крови под мувсет цундере. Из него BloodSetup один раз создаёт ассеты, дальше крутят уже ассеты.
    /// Вперёд (+Z) летит кровь, вправо +X, вверх +Y. Крен 90 ставит дугу вертикально: плюсовой размах рубит снизу вверх.
    /// </summary>
    public static class BloodPresets
    {
        public static Dictionary<string, BloodEffect> Effects()
        {
            var all = new Dictionary<string, BloodEffect>();
            void Add(string name, string note, BloodSpray[] sprays, BloodStain[] stains)
            {
                var e = ScriptableObject.CreateInstance<BloodEffect>();
                e.name = name;
                e.note = note;
                e.sprays = sprays;
                e.stains = stains;
                all.Add(name, e);
            }

            // ───────── Катана: основная серия ─────────
            Add("Katana1_Swing", "Росчерк. Кровь срывается с клинка широкой дугой справа налево",
                A(Blade(46, 120, 1.45f, -200f, 0.05f, 3f, 9f, s => s.turn = V(-3f, -10f, 7f))),
                A(Trail(4, 0.16f, 0.24f, 9f, s => { s.offset = V(-0.8f, 0f, 2.2f); s.scatter = 0.9f; s.turn = -60f; s.turnScatter = 16f; s.delay = 0.2f; })));
            Add("Katana1_Wound", "Росчерк. Горло: плоский веер вбок, следом за головой",
                A(Wound(22, 90, 26f, 7f, 4f, 12f, s => s.turn = V(-10f, 0f, 0f)), Mist(50, 5f)),
                A(Splat(1, 0.7f, 1.1f, s => { s.offset = V(0f, 0f, 1.2f); s.delay = 0.22f; s.stretch = 1.6f; s.turnScatter = 12f; })));

            Add("Katana2_Swing", "Перехват. Рез снизу вверх: кровь уходит вертикальной дугой над головой",
                A(Blade(44, 110, 1.3f, 190f, 0.055f, 4f, 10f, s => s.turn = V(0f, 0f, 78f))),
                A(Trail(3, 0.14f, 0.22f, 10f, s => { s.offset = V(0f, 0f, 2.6f); s.scatter = 0.5f; s.turnScatter = 10f; s.delay = 0.4f; })));
            Add("Katana2_Wound", "Перехват. Вспорот от бедра до плеча, бьёт вверх и назад",
                A(Wound(26, 100, 20f, 20f, 4f, 12f, s => { s.turn = V(-58f, 0f, 0f); s.line = V(0.1f, 0.5f, 0f); }), Mist(50, 5f)),
                A(Splat(2, 0.6f, 1.1f, s => { s.offset = V(0f, 0f, 1.5f); s.scatter = 0.7f; s.delay = 0.5f; s.stagger = 0.08f; })));

            Add("Katana3_Low_Swing", "Пируэт, первый оборот. Стелется кругом у самой земли",
                A(Blade(40, 110, 1.35f, -340f, 0.07f, 3f, 8f, s => { s.turn = V(0f, 0f, 3f); s.spread = R(10f, 4f); })),
                A(Trail(7, 0.12f, 0.2f, 9f, s => { s.scatter = 2.4f; s.delay = 0.1f; })));
            Add("Katana3_Low_Wound", "Пируэт, по ногам. Низко и сразу мажет",
                A(Wound(14, 55, 34f, 5f, 3f, 9f, s => s.turn = V(-6f, 0f, 0f))),
                A(Splat(1, 0.6f, 0.9f, s => { s.offset = V(0f, 0f, 0.7f); s.stretch = 2f; s.turnScatter = 25f; s.delay = 0.06f; })));
            Add("Katana3_High_Swing", "Пируэт, второе касание. Рубит сверху вниз с разворота, удар о землю раскидывает кровь кругом",
                A(Blade(56, 130, 1.45f, -195f, 0.05f, 4f, 10f, s => { s.turn = V(0f, 0f, 82f); s.offset = V(0f, 0.25f, 0f); }),
                  Wound(46, 150, 180f, 12f, 4f, 11f, s => { s.name = "От земли кругом"; s.turn = V(-20f, 0f, 0f); s.offset = V(0f, -1.1f, 0.9f); s.radius = 0.45f; s.delay = 0.02f; })),
                A(Splat(1, 1.8f, 2.4f, s => { s.offset = V(0f, 0f, 1.3f); s.delay = 0.03f; }), Trail(10, 0.14f, 0.24f, 10f, s => { s.scatter = 3.4f; s.delay = 0.24f; s.stagger = 0.012f; })));
            Add("Katana3_High_Wound", "Пируэт, второе касание. Вскрыт от ключицы вниз, хлещет наружу от героини",
                A(Wound(26, 100, 24f, 18f, 4f, 12f, s => { s.turn = V(-18f, 0f, 0f); s.line = V(0f, -0.7f, 0.1f); }), Mist(50, 6f)),
                A(Splat(2, 0.6f, 1.1f, s => { s.offset = V(0f, 0f, 1.3f); s.scatter = 0.7f; s.delay = 0.28f; })));

            Add("Katana4_Swing", "Гильотина. Дуга сверху вниз, из-под клинка бьёт вверх, по трещине вперёд один за другим фонтаны",
                A(Blade(50, 120, 1.4f, -185f, 0.045f, 3f, 9f, s => { s.turn = V(0f, 0f, 90f); s.offset = V(0f, 0.2f, 0f); }),
                  Wound(40, 170, 180f, 22f, 3f, 10f, s => { s.name = "Из-под клинка"; s.turn = V(-52f, 0f, 0f); s.offset = V(0f, -1f, 1.4f); s.radius = 0.25f; }),
                  Pour(60, 260, 0.26f, 0, 180f, 10f, 4f, 12f, s => { s.name = "Из трещины"; s.turn = V(-84f, 0f, 0f); s.offset = V(0f, -1.05f, 1.6f); s.line = V(0f, 0f, 4.2f); s.delay = 0.03f; })),
                A(Splat(1, 2.8f, 3.3f, s => s.offset = V(0f, 0f, 1.4f)),
                  Pool(8, 0.8f, 1.4f, 0.5f, s => { s.name = "Кровь в трещине"; s.offset = V(0f, 0f, 1.6f); s.line = V(0f, 0f, 4.3f); s.scatter = 0.25f; s.stagger = 0.03f; s.stretch = 1.6f; s.turnScatter = 20f; })));
            Add("Katana4_Wound", "Гильотина. Разрублен сверху донизу: хлещет в обе стороны, лужа на месте",
                A(Wound(26, 120, 14f, 34f, 3f, 11f, s => { s.name = "Влево"; s.turn = V(-24f, -62f, 0f); s.line = V(0f, 0.7f, 0f); }),
                  Wound(26, 120, 14f, 34f, 3f, 11f, s => { s.name = "Вправо"; s.turn = V(-24f, 62f, 0f); s.line = V(0f, 0.7f, 0f); }), Mist(90, 7f)),
                A(Splat(1, 1.8f, 2.4f, s => { }), Pool(1, 1.6f, 2.2f, 1.2f, s => s.amount = 1.4f)));

            // ───────── Катана: приёмы ─────────
            Add("HundredCuts_Wound", "Сто порезов. Сначала сочатся тонкие строчки, через 0,42 с раскрываются все разом",
                A(Wound(14, 20, 180f, 60f, 0.4f, 1.2f, s => { s.name = "Строчки"; s.radius = 0.45f; s.thick = R(0.005f, 0.012f); s.size = R(0.004f, 0.01f); s.gravity = 5f; }),
                  Wound(90, 330, 180f, 60f, 4f, 14f, s => { s.name = "Раскрылись"; s.delay = 0.42f; s.radius = 0.5f; }), Mist(150, 9f, s => s.delay = 0.42f)),
                A(Splat(3, 1.8f, 2.8f, s => { s.scatter = 0.8f; s.delay = 0.6f; }), Trail(14, 0.12f, 0.22f, 10f, s => { s.scatter = 2.4f; s.delay = 0.62f; s.stagger = 0.012f; })));
            Add("Throw_Wound", "Бросок. Катана прошла диском: круг и длинный хвост вслед за ней",
                A(Blade(30, 60, 0.4f, 520f, 0.08f, 3f, 9f, s => s.whip = 0.8f), Wound(12, 50, 6f, 5f, 8f, 16f, s => s.turn = V(-7f, 0f, 0f))),
                A(Trail(2, 0.14f, 0.2f, 12f, s => { s.offset = V(0f, 0f, 2f); s.turnScatter = 8f; s.delay = 0.18f; s.scatter = 0.3f; })));
            Add("Catch_Swing", "Возврат. Поймала катану оборотом: с клинка уходит кольцо",
                A(Blade(60, 150, 1.05f, 430f, 0.11f, 6f, 12f, s => { s.whip = 0.3f; s.spread = R(8f, 5f); })),
                A(Trail(9, 0.1f, 0.18f, 10f, s => { s.scatter = 3.2f; s.delay = 0.26f; })));
            Add("Stab_Wound", "Укол, Ответ. Тонкая длинная струя из спины",
                A(Wound(16, 70, 5f, 4f, 7f, 18f, s => s.turn = V(-5f, 0f, 0f)), Mist(24, 4f)),
                A(Trail(2, 0.14f, 0.2f, 13f, s => { s.offset = V(0f, 0f, 2.4f); s.turnScatter = 5f; s.scatter = 0.2f; s.delay = 0.18f; })));
            Add("Nail_Shot_Wound", "Гвоздик. Пуля вгоняет клинок глубже: брызжет навстречу и пробивает насквозь",
                A(Wound(26, 110, 8f, 7f, 8f, 20f, s => { s.name = "Насквозь"; s.turn = V(-5f, 0f, 0f); }), Wound(18, 90, 60f, 50f, 2f, 8f, s => { s.name = "Навстречу"; s.turn = V(0f, 180f, 0f); }), Mist(80, 7f)),
                A(Trail(4, 0.16f, 0.26f, 11f, s => { s.offset = V(0f, 0f, 2.6f); s.turnScatter = 7f; s.scatter = 0.4f; s.delay = 0.16f; }), Splat(1, 1.2f, 1.6f, s => s.delay = 0.1f)));
            Add("Kick_Wound", "Ноги, рукоять. Тупой удар: мало, густо, крупными каплями изо рта",
                A(Wound(7, 26, 18f, 12f, 3f, 8f, s => { s.turn = V(-18f, 0f, 0f); s.size = R(0.01f, 0.045f); s.thick = R(0.015f, 0.04f); })),
                A(Splat(1, 0.35f, 0.6f, s => { s.offset = V(0f, 0f, 1.2f); s.scatter = 0.4f; s.delay = 0.3f; })));

            // ───────── Сквозняк ─────────
            Add("Draught_Swing", "Сквозняк, щелчок. Весь след длиной 4,5 м раскрывается разом. Звать в момент «Рез», 0,41 с",
                A(Wound(80, 260, 12f, 13f, 4f, 14f, s => { s.offset = V(0f, 0f, -4.5f); s.line = V(0f, 0f, 4.2f); s.turn = V(-14f, 0f, 0f); s.radius = 0.4f; })),
                A(Trail(9, 0.18f, 0.3f, 11f, s => { s.offset = V(0f, 0f, -4.2f); s.line = V(0f, 0f, 5f); s.scatter = 0.7f; s.turnScatter = 6f; s.delay = 0.16f; s.stagger = 0.01f; })));
            Add("Draught_Wound", "Сквозняк, каждый задетый. Раскрыт поперёк, хлещет по ходу бега",
                A(Wound(30, 130, 34f, 16f, 4f, 13f, s => { s.turn = V(-20f, 0f, 0f); s.line = V(0.3f, 0.1f, 0f); }), Mist(60, 6f)),
                A(Splat(1, 1.2f, 1.7f, s => { s.offset = V(0f, 0f, 1.1f); s.stretch = 1.8f; s.turnScatter = 8f; s.delay = 0.24f; })));

            // ───────── Пистолет ─────────
            Add("Shot_Hip_Wound", "Не глядя. Короткий конус из спины",
                A(Wound(11, 55, 12f, 10f, 5f, 15f, s => s.turn = V(-7f, 0f, 0f)), Mist(50, 6f)),
                A(Splat(1, 0.5f, 0.8f, s => { s.offset = V(0f, 0f, 1.9f); s.scatter = 0.3f; s.stretch = 1.8f; s.turnScatter = 8f; s.delay = 0.2f; })));
            Add("Shot_Up_Wound", "Подброс. Из-под подбородка столбом вверх, потом дождь",
                A(Wound(28, 130, 180f, 11f, 6f, 15f, s => s.turn = V(-82f, 0f, 0f)), Mist(70, 7f)),
                A(Splat(3, 0.5f, 0.9f, s => { s.scatter = 1.3f; s.delay = 0.9f; s.stagger = 0.08f; })));
            Add("Shot_Close_Wound", "В упор. Спина вылетает широким конусом и накрывает задних",
                A(Wound(60, 280, 21f, 15f, 6f, 20f, s => { s.turn = V(-7f, 0f, 0f); s.size = R(0.006f, 0.05f); }), Mist(160, 11f)),
                A(Trail(8, 0.18f, 0.32f, 8f, s => { s.offset = V(0f, 0f, 1.4f); s.line = V(0f, 0f, 3.4f); s.scatter = 0.8f; s.turnScatter = 16f; s.delay = 0.14f; s.stagger = 0.015f; }), Splat(1, 1.9f, 2.5f, s => { s.offset = V(0f, 0f, 2.4f); s.stretch = 1.5f; s.turnScatter = 6f; s.delay = 0.2f; })));
            Add("Curtain_Swing", "Занавес. Взрыв за спиной: всё вокруг в крови и ещё секунду льёт сверху. Ставить в центр взрыва",
                A(Wound(200, 900, 180f, 42f, 4f, 18f, s => { s.turn = V(-48f, 0f, 0f); s.size = R(0.006f, 0.055f); s.thick = R(0.015f, 0.055f); s.radius = 0.7f; }), Mist(350, 14f)),
                A(Splat(5, 3f, 4.5f, s => { s.scatter = 1.8f; s.delay = 0.05f; s.stagger = 0.03f; }), Pool(7, 1.8f, 3f, 1.4f, s => { s.scatter = 3.2f; s.delay = 0.3f; }), Trail(24, 0.18f, 0.34f, 10f, s => { s.scatter = 5.5f; s.delay = 0.45f; s.stagger = 0.012f; })));

            Add("Boil_Burst", "Лопнул нарыв. Во все стороны и низким кольцом по земле, дальше лужа на месте врага. Ставить в середину нарыва",
                A(Wound(150, 650, 180f, 55f, 4f, 17f, s => { s.name = "Во все стороны"; s.turn = V(-26f, 0f, 0f); s.radius = 0.2f; s.size = R(0.006f, 0.055f); s.thick = R(0.014f, 0.055f); }),
                  Wound(60, 260, 180f, 6f, 8f, 19f, s => { s.name = "Кольцо по земле"; s.turn = V(-7f, 0f, 0f); s.offset = V(0f, -0.6f, 0f); s.radius = 0.3f; s.drag = 1.1f; }), Mist(380, 14f)),
                A(Splat(3, 2.4f, 3.6f, s => { s.scatter = 0.9f; s.delay = 0.05f; s.stagger = 0.03f; }), Pool(3, 1.6f, 2.4f, 1.4f, s => { s.scatter = 1.3f; s.delay = 0.25f; }), Trail(18, 0.16f, 0.3f, 10f, s => { s.scatter = 4.2f; s.delay = 0.3f; s.stagger = 0.01f; })));

            // ───────── Воздух ─────────
            Add("Air1_Wound", "Воздух, рез в закрутке. Поднимается винтом вокруг тела",
                A(Blade(36, 90, 0.55f, 620f, 0.14f, 2f, 7f, s => { s.turn = V(-14f, 0f, 0f); s.line = V(0f, 1.2f, 0f); s.whip = 0.75f; })),
                A(Splat(2, 0.5f, 0.8f, s => { s.scatter = 1f; s.delay = 0.75f; s.stagger = 0.1f; })));
            Add("Air2_Wound", "Воздух, горизонтальный оборот. Ровный диск на высоте",
                A(Blade(44, 100, 0.45f, 380f, 0.06f, 5f, 11f, s => { s.whip = 0.3f; s.spread = R(8f, 4f); })),
                A(Trail(5, 0.1f, 0.18f, 9f, s => { s.scatter = 2.3f; s.delay = 0.65f; s.stagger = 0.04f; })));
            Add("Air3_Wound", "Воздух, каблук сверху. Всё летит вниз и разбивается о землю",
                A(Wound(22, 90, 180f, 9f, 9f, 18f, s => s.turn = V(80f, 0f, 0f))),
                A(Splat(1, 1.9f, 2.5f, s => s.delay = 0.12f)));
            Add("Rain_Wound", "Дождь. Пули сверху прибивают кровь к земле",
                A(Wound(10, 45, 24f, 18f, 5f, 12f, s => s.turn = V(52f, 0f, 0f)), Mist(30, 5f)),
                A(Splat(1, 0.6f, 0.9f, s => { s.offset = V(0f, 0f, 0.4f); s.scatter = 0.4f; s.delay = 0.08f; })));
            Add("Nail_Swing", "Гвоздь. Приземлилась на колено: волна кругом по земле",
                A(Wound(90, 330, 180f, 18f, 5f, 14f, s => { s.turn = V(-28f, 0f, 0f); s.offset = V(0f, -0.95f, 0f); s.radius = 0.5f; }), Mist(120, 10f, s => s.offset = V(0f, -0.8f, 0f))),
                A(Splat(3, 2.6f, 3.6f, s => s.scatter = 0.8f), Trail(16, 0.16f, 0.28f, 10f, s => { s.scatter = 3.8f; s.delay = 0.18f; s.stagger = 0.01f; })));

            // ───────── Смерть, земля, пафос ─────────
            Add("Kill_Fountain", "Убит. Артерия бьёт толчками и тянется за летящим телом",
                A(Pour(46, 210, 1.05f, 4, 40f, 8f, 3.5f, 9f, s => { s.turn = V(-70f, 0f, 0f); s.offset = V(0f, 0.25f, 0f); s.radius = 0.04f; })),
                A(Splat(2, 0.6f, 1f, s => { s.offset = V(0f, 0f, 1.4f); s.scatter = 0.9f; s.delay = 0.5f; s.stagger = 0.2f; })));
            Add("Kill_Burst", "Убит тяжёлым ударом. Лопается целиком",
                A(Wound(70, 300, 180f, 45f, 3f, 14f, s => { s.turn = V(-38f, 0f, 0f); s.size = R(0.006f, 0.05f); s.thick = R(0.012f, 0.048f); s.radius = 0.3f; }), Mist(150, 9f)),
                A(Splat(2, 2f, 2.8f, s => { s.scatter = 0.5f; s.delay = 0.05f; }), Pool(1, 1.9f, 2.5f, 1.6f, s => { s.amount = 1.5f; s.delay = 0.15f; })));
            Add("Body_Fall", "Тело упало. Брызги из-под него и лужа, которая растекается",
                A(Wound(8, 45, 180f, 14f, 1.5f, 5f, s => { s.turn = V(-24f, 0f, 0f); s.radius = 0.35f; s.offset = V(0f, 0.08f, 0f); })),
                A(Splat(1, 1.1f, 1.6f, s => { }), Pool(2, 1.4f, 2.2f, 1.9f, s => { s.scatter = 0.35f; s.amount = 1.4f; })));
            Add("Step", "Бег по луже. Брызги из-под ног",
                A(Wound(3, 22, 45f, 12f, 1.5f, 5f, s => { s.turn = V(-32f, 180f, 0f); s.stain = 0.2f; s.size = R(0.004f, 0.016f); s.thick = R(0.006f, 0.014f); })),
                A<BloodStain>());
            Add("Blade_Flick", "После боя. Стряхнула клинок: один тонкий веер и дорожка капель на земле",
                A(Blade(16, 60, 1f, 100f, 0.05f, 6f, 11f, s => { s.turn = V(22f, 40f, 0f); s.whip = 0.8f; s.thick = R(0.006f, 0.016f); s.size = R(0.004f, 0.016f); s.spread = R(5f, 3f); })),
                A(Trail(1, 0.16f, 0.18f, 15f, s => { s.offset = V(1.1f, 0f, 1.6f); s.turn = 65f; s.turnScatter = 4f; s.delay = 0.16f; })));
            Add("Red_Tide", "Мусоу. Море встаёт дыбом: стена крови кругом, ливень и залитая земля",
                A(Wound(260, 900, 180f, 26f, 6f, 17f, s => { s.turn = V(-42f, 0f, 0f); s.radius = 1.2f; s.offset = V(0f, -0.9f, 0f); s.size = R(0.008f, 0.055f); s.thick = R(0.02f, 0.06f); }),
                  Pour(260, 900, 0.7f, 0, 180f, 24f, 6f, 15f, s => { s.turn = V(-66f, 0f, 0f); s.radius = 2.4f; s.offset = V(0f, -0.8f, 0f); }), Mist(400, 14f)),
                A(Pool(16, 2.6f, 4.4f, 1.2f, s => { s.scatter = 6f; s.stagger = 0.03f; s.amount = 1.5f; }), Splat(8, 2.6f, 4.2f, s => { s.scatter = 5f; s.delay = 0.1f; s.stagger = 0.03f; })));
            return all;
        }

        public static BloodMove[] Moves(Func<string, BloodEffect> of)
        {
            BloodMove M(string name, int blow, string swing, string wound, string kill, float side = 0f, float wh = 1.15f, float sh = 1.1f, float cut = 0.26f, float turn = 8f) => new BloodMove
            {
                cut = cut, cutTurn = turn, name = name, blow = blow, side = side, woundHeight = wh, swingHeight = sh,
                swing = swing == null ? null : of(swing), wound = wound == null ? null : of(wound), kill = kill == null ? null : of(kill),
            };
            return new[]
            {
                M("Katana_1", -1, "Katana1_Swing", "Katana1_Wound", "Kill_Fountain", -50f, 1.4f, 1.25f, 0.24f, 8f),
                M("Katana_2", -1, "Katana2_Swing", "Katana2_Wound", "Kill_Fountain", 0f, 1.05f, 1.05f, 0.34f, 62f),
                M("Katana_3", 0, "Katana3_Low_Swing", "Katana3_Low_Wound", "Kill_Fountain", -30f, 0.45f, 0.4f, 0.16f, -6f),
                M("Katana_3", 1, "Katana3_High_Swing", "Katana3_High_Wound", "Kill_Fountain", 0f, 1.4f, 1.15f, 0.32f, 74f),
                M("Katana_4", -1, "Katana4_Swing", "Katana4_Wound", "Kill_Burst", 0f, 1.15f, 1.1f, 0.42f, 88f),
                M("Katana_Flurry", 0, null, "HundredCuts_Wound", "Kill_Burst"),
                M("Katana_Flurry", 1, null, "Katana4_Wound", "Kill_Burst"),
                M("Katana_Throw", -1, null, "Throw_Wound", "Kill_Fountain"),
                M("Katana_Catch", -1, "Catch_Swing", "Draught_Wound", "Kill_Fountain"),
                M("Katana_Reply", -1, null, "Stab_Wound", "Kill_Fountain"),
                M("Gun_Nail", -1, null, "Nail_Shot_Wound", "Kill_Burst"),
                M("Kick_1", -1, null, "Kick_Wound", "Kill_Fountain", 0f, 1.45f, cut: 0f),
                M("Kick_2", -1, null, "Kick_Wound", "Kill_Fountain", 0f, 1.45f, cut: 0f),
                M("Kick_3", -1, null, "Kick_Wound", "Kill_Fountain", 0f, 1.45f, cut: 0f),
                M("Gun_Shot", -1, null, "Shot_Hip_Wound", "Kill_Fountain", cut: 0f),
                M("Draft", -1, "Draught_Swing", "Draught_Wound", "Kill_Fountain", 0f, 1.0f, 1.0f),
                M("Draft_Katana", -1, "Katana2_Swing", "Katana2_Wound", "Kill_Fountain", 0f, 1.05f, 1.05f, 0.34f, 62f),
                // «name» это имя состояния аниматора. У «Мусоу» клипа ещё нет.
                M("Gun_0", -1, null, "Shot_Hip_Wound", "Kill_Fountain", cut: 0f),
                M("Gun_1", -1, null, "Shot_Up_Wound", "Kill_Fountain", 0f, 1.45f, cut: 0f),
                M("Gun_2", -1, null, "Shot_Hip_Wound", "Kill_Fountain", cut: 0f),
                M("Gun_3", 0, null, "Stab_Wound", "Kill_Fountain"),
                M("Gun_3", 1, null, "Shot_Close_Wound", "Kill_Burst", cut: 0f),
                M("Aim_Shot", -1, null, "Shot_Close_Wound", "Kill_Burst", cut: 0f),
                M("Gun_4", -1, "Curtain_Swing", "Shot_Close_Wound", "Kill_Burst", cut: 0f),
                M("Air_1", -1, null, "Air1_Wound", "Kill_Fountain", 0f, 0.9f),
                M("Air_Launch", -1, null, "Air1_Wound", "Kill_Fountain", 0f, 0.9f),
                M("Air_Launch_Run", -1, null, "Air1_Wound", "Kill_Fountain", 0f, 0.9f),
                M("Air_2", -1, null, "Air2_Wound", "Kill_Fountain", 0f, 1.0f),
                M("Air_3", -1, null, "Air3_Wound", "Kill_Burst", 0f, 1.0f),
                M("Air_Slam", -1, null, "Kick_Wound", "Kill_Fountain", 0f, 1.45f, cut: 0f),
                M("Air_Rain", -1, null, "Rain_Wound", "Kill_Fountain", 0f, 1.3f, cut: 0f),
                M("Air_Nail_Land", -1, "Nail_Swing", "Kick_Wound", "Kill_Burst", cut: 0f),
                M("After_Fight", -1, "Blade_Flick", null, null, cut: 0f),
                M("Мусоу", -1, "Red_Tide", "Katana4_Wound", "Kill_Burst"),
            };
        }

        // ───────── Короткие заготовки ─────────
        private static T[] A<T>(params T[] items) => items;
        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        private static Vector2 R(float from, float to) => new Vector2(from, to);

        /// <summary>Срывается с клинка по дуге.</summary>
        private static BloodSpray Blade(int strands, int drops, float radius, float span, float sweep, float slow, float fast, Action<BloodSpray> more)
        {
            var s = new BloodSpray { name = "С клинка", strands = strands, drops = drops, blade = radius, span = span, sweep = sweep, speed = R(slow, fast), spread = R(12f, 7f), radius = 0.06f, thick = R(0.010f, 0.042f) };
            more?.Invoke(s);
            return s;
        }

        /// <summary>Бьёт из раны.</summary>
        private static BloodSpray Wound(int strands, int drops, float wide, float high, float slow, float fast, Action<BloodSpray> more)
        {
            var s = new BloodSpray { name = "Из раны", strands = strands, drops = drops, spread = R(wide, high), speed = R(slow, fast) };
            more?.Invoke(s);
            return s;
        }

        /// <summary>Льёт какое-то время, может толчками.</summary>
        private static BloodSpray Pour(int strands, int drops, float seconds, int pulses, float wide, float high, float slow, float fast, Action<BloodSpray> more)
        {
            var s = new BloodSpray { name = "Льёт", strands = strands, drops = drops, duration = seconds, pulses = pulses, spread = R(wide, high), speed = R(slow, fast) };
            more?.Invoke(s);
            return s;
        }

        /// <summary>Мелкая пыль, быстро тормозит и висит.</summary>
        private static BloodSpray Mist(int drops, float speed, Action<BloodSpray> more = null)
        {
            var s = new BloodSpray { name = "Взвесь", strands = 0, drops = drops, spread = R(180f, 80f), speed = R(speed * 0.3f, speed), size = R(0.003f, 0.009f), gravity = 5f, drag = 5f, stain = 0f };
            more?.Invoke(s);
            return s;
        }

        private static BloodStain Splat(int count, float from, float to, Action<BloodStain> more)
        {
            var s = new BloodStain { name = "Удар с брызгами", kind = BloodStainKind.Splat, count = count, size = R(from, to) };
            more?.Invoke(s);
            return s;
        }

        private static BloodStain Pool(int count, float from, float to, float grow, Action<BloodStain> more)
        {
            var s = new BloodStain { name = "Лужа", kind = BloodStainKind.Pool, count = count, size = R(from, to), grow = grow, amount = 1.2f };
            more?.Invoke(s);
            return s;
        }

        /// <param name="from">Ширина дорожки, длина во stretch раз больше.</param>
        private static BloodStain Trail(int count, float from, float to, float stretch, Action<BloodStain> more)
        {
            var s = new BloodStain { name = "Дорожка капель", kind = BloodStainKind.Trail, count = count, size = R(from, to), stretch = stretch };
            more?.Invoke(s);
            return s;
        }
    }
}
