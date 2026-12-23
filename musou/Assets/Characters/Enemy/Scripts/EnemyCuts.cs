using System;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Расчленёнка: настройки и заранее нарезанная модель врага. Лежит в Resources и подхватывается сама в любой сцене.
    /// Режет EnemyCutsBaker, сразу после запекания толпы. Настройки при этом сохраняются. В игре куски ведёт EnemyPieces.
    /// Нарезанные модели лежат отдельно, у каждого облика свой файл в папке Cuts.
    /// </summary>
    [PreferBinarySerialization]
    public sealed class EnemyCuts : ScriptableObject
    {
        public enum Kind { Head, LeftArm, RightArm, LeftLeg, RightLeg, Half }

        /// <summary>Что делает с убитым этот удар. Удары, которых нет в списке, не режут: пули, ноги, таран.</summary>
        [Serializable]
        public struct Strike
        {
            [Tooltip("Имя удара, как в Combat.json")] public string name;
            [Tooltip("Рубит пополам. Без галки сносит голову, руку или ногу")] public bool heavy;
            [Tooltip("Сначала стоит как целый, потом верх съезжает по срезу")] public bool slow;
        }

        /// <summary>Один разрез. Меши лежат по порядку SkinnedMeshRenderer в префабе врага.</summary>
        [Serializable]
        public sealed class Cut
        {
            public string name;
            public Kind kind;
            /// <summary>Наклон разреза для того, кто бьёт врага в лицо: 0 поперёк, 90 сверху вниз, плюс поднимается вправо.</summary>
            public float turn;
            /// <summary>За какой костью едут кусок и срез.</summary>
            public HumanBodyBones bone;
            /// <summary>То, что осталось: те же кости, срез закрыт последним сабмешем.</summary>
            public Mesh[] rest;
            /// <summary>Половины: отрезанное, на тех же костях.</summary>
            public Mesh[] off;
            /// <summary>Голова, рука, нога: жёсткий кусок. Начало координат в его середине, оси как у кости.</summary>
            public Mesh piece;
            /// <summary>Материал каждого сабмеша куска, номером в EnemyGuiseCuts.materials.</summary>
            public int[] pieceParts;
            /// <summary>Середина куска, середина среза и направление от тела. Всё в осях кости, метры.</summary>
            public Vector3 middle, stump, away;
            /// <summary>Самая длинная ось куска, половина его длины и толщины.</summary>
            public Vector3 along;
            public float half, thick;
        }

        [Tooltip("Главный выключатель")] public bool on = true;

        [Header("Сколько лежит")]
        [Tooltip("Голов, рук и ног сразу. Лишние старые тонут в земле")] public int maxPieces = 300;
        [Tooltip("Разрубленных пополам сразу. Лишние старые тонут в земле")] public int maxHalves = 20;

        [Header("Разлёт")]
        [Tooltip("Куски, м/с по земле: от и до")] public Vector2 fling = new Vector2(1.5f, 4.5f);
        [Tooltip("Куски, м/с вверх: от и до")] public Vector2 toss = new Vector2(3f, 6f);
        [Tooltip("Вращение кусков, градусы в секунду: от и до")] public Vector2 spin = new Vector2(250f, 900f);
        [Tooltip("Сила, с которой верхнюю половину сносит с нижней. 1 как обычный удар")] public float halves = 1f;
        [Tooltip("Медленные удары: сколько секунд стоит как целый, от и до")] public Vector2 doubt = new Vector2(0.02f, 0.3f);

        [Header("Что чем рубим")]
        public Strike[] strikes =
        {
            new Strike { name = "Katana_1" }, new Strike { name = "Katana_2" }, new Strike { name = "Katana_3" }, new Strike { name = "Draft_Katana" },
            new Strike { name = "Katana_4", heavy = true }, new Strike { name = "Katana_Throw", heavy = true }, new Strike { name = "Katana_Catch", heavy = true },
            new Strike { name = "Katana_Flurry", heavy = true, slow = true }, new Strike { name = "Katana_Reply", heavy = true, slow = true },
            new Strike { name = "Draft", heavy = true, slow = true },
            new Strike { name = "Air_Launch", heavy = true }, new Strike { name = "Air_Launch_Run", heavy = true }, new Strike { name = "Air_1", heavy = true },
            new Strike { name = "Air_2" },
        };

        [Header("Служебное, собирается само")]
        public EnemyGuiseCuts[] guises = Array.Empty<EnemyGuiseCuts>();
        /// <summary>Доли обликов: по ним готовится запас половин.</summary>
        public EnemyGuises list;
        /// <summary>Срез. Цвет берёт из книги крови.</summary>
        public Material flesh;
        public BloodEffect pieceFall;
        [HideInInspector] public int version;

        public bool Find(string move, out Strike strike)
        {
            foreach (Strike s in strikes)
                if (s.name == move)
                {
                    strike = s;
                    return true;
                }
            strike = default;
            return false;
        }
    }
}
