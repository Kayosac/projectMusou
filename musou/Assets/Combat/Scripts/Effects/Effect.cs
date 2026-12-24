using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>Кнопка, на которую ставят эффекты.</summary>
    public enum PressKey { Attack, Shot, Dash, Jump }

    public static class PressKeys
    {
        public static readonly PressKey[] All = { PressKey.Attack, PressKey.Shot, PressKey.Dash, PressKey.Jump };

        /// <summary>Как кнопка подписана на экране.</summary>
        public static string Title(this PressKey key) => key == PressKey.Attack ? "ЛКМ" : key == PressKey.Shot ? "ПКМ" : key == PressKey.Dash ? "Shift" : "Пробел";
    }

    /// <summary>Одно сработавшее нажатие: откуда расходится эффект, куда шёл удар и кого он достал первым.</summary>
    public sealed class Press
    {
        private const float Round = 1.6f; // на таком расстоянии от приземления берёт места вокруг, м

        public readonly PressKey Key;
        /// <summary>Место на земле: первый задетый, попадание пули, приземление. У переката это его конец.</summary>
        public readonly Vector3 At;
        /// <summary>По земле, длина 1.</summary>
        public readonly Vector3 Way;
        /// <summary>Кого достало первым. Пусто, если нажатие само никого не бьёт: перекат, приземление.</summary>
        public readonly EnemyBody First;
        /// <summary>Весь путь переката, от начала к концу. У остальных пусто.</summary>
        public readonly Vector3[] Path = Array.Empty<Vector3>();

        public Press(PressKey key, Vector3 at, Vector3 way, EnemyBody first)
        {
            Key = key;
            At = at;
            Way = way.sqrMagnitude > 0.0001f ? way.normalized : Vector3.forward;
            First = first;
        }

        public Press(Vector3[] path, Vector3 way) : this(PressKey.Dash, path[path.Length - 1], way, null) => Path = path;

        /// <summary>Расходится сразу из многих мест: у Shift и Пробела.</summary>
        public bool IsWide => Key == PressKey.Dash || Key == PressKey.Jump;
        /// <summary>Тянется полосой вдоль пути, а не кругом.</summary>
        public bool IsStrip => Path.Length > 1;

        /// <summary>Место номер index из count: поровну вдоль пути, а без пути по кругу.</summary>
        public Vector3 Spot(int index, int count)
        {
            if (!IsStrip) return At + Out(index, count) * Round;
            float whole = 0f;
            for (int i = 1; i < Path.Length; i++) whole += Vector3.Distance(Path[i - 1], Path[i]);
            float left = whole * (index + 0.5f) / count;
            for (int i = 1; i < Path.Length; i++)
            {
                float piece = Vector3.Distance(Path[i - 1], Path[i]);
                if (left <= piece && piece > 0f) return Vector3.Lerp(Path[i - 1], Path[i], left / piece);
                left -= piece;
            }
            return At;
        }

        /// <summary>Ближайшее место, куда стягивать: у переката точка на пути, у остальных само место.</summary>
        public Vector3 Closest(Vector3 to)
        {
            if (!IsStrip) return At;
            Vector3 best = At;
            float nearest = float.PositiveInfinity;
            for (int i = 1; i < Path.Length; i++)
            {
                Vector3 piece = Path[i] - Path[i - 1];
                float square = piece.sqrMagnitude;
                Vector3 at = Path[i - 1] + piece * (square > 0f ? Mathf.Clamp01(Vector3.Dot(to - Path[i - 1], piece) / square) : 0f);
                float far = (to - at).sqrMagnitude;
                if (far >= nearest) continue;
                nearest = far;
                best = at;
            }
            return best;
        }

        /// <summary>Направление номер index из count: первое по ходу, остальные по кругу.</summary>
        public Vector3 Out(int index, int count) => Quaternion.AngleAxis(360f * index / count, Vector3.up) * Way;
    }

    /// <summary>Каких врагов искать. Просто Any — всех, кто не занят другим эффектом.</summary>
    [Flags]
    public enum Pick
    {
        Any = 0,
        /// <summary>Стоит на ногах и не крупный.</summary>
        Standing = 1,
        /// <summary>Не во льду.</summary>
        Warm = 2,
    }

    /// <summary>
    /// Эффект с карточки: слова и числа. Числа лежат в инспекторе на Player.prefab, компонент PlayerEffects. Что он делает, живёт в его Run.
    /// Новый эффект: файл с наследником и одна строка с полем в PlayerEffects. Порядок полей там это порядок, в котором эффекты срабатывают.
    /// </summary>
    [Serializable]
    public abstract class Effect
    {
        public abstract string Name { get; }
        /// <summary>Что он делает, одной строкой для карточки.</summary>
        public abstract string Line { get; }
        /// <summary>Во сколько раз больше врагов цепляет, чем записано в таблице кнопки.</summary>
        public virtual float Share => 1f;

        internal abstract Run Make(PlayerEffects owner, Press press, int count);
    }

    /// <summary>Одно срабатывание одного эффекта. Живёт во времени мира, пока не кончится число или враги.</summary>
    public abstract class Run
    {
        protected readonly PlayerEffects Owner;
        protected readonly Press Press;
        private int turn;

        /// <summary>Скольких ещё может зацепить.</summary>
        protected int Left { get; private set; }
        /// <summary>Скольких уже зацепил.</summary>
        public int Taken { get; private set; }

        protected Run(PlayerEffects owner, Press press, int count)
        {
            Owner = owner;
            Press = press;
            Left = count;
        }

        /// <summary>Нажатие вот-вот нанесёт урон. Кому нужны тела, занимает их сейчас: потом их разрубят.</summary>
        public virtual void Hold() { }

        /// <summary>Кадр в очереди: раньше него на этой кнопке ещё идёт другой эффект.</summary>
        public virtual void Wait() { }

        /// <summary>Подошла очередь.</summary>
        public virtual void Begin() { }

        /// <summary>Своё уже сделал и дальше доживает сам: очередь следующего. Каждый кадр зовут, как и раньше.</summary>
        public virtual bool Handed => false;

        /// <summary>Кадр. false — закончил.</summary>
        /// <param name="dt">Время мира, всегда больше нуля.</param>
        public abstract bool Step(float dt);

        /// <summary>Убрать за собой: кончился сам, началась новая вылазка или героиня на другом куске. Зовут один раз.</summary>
        public virtual void End() { }

        /// <summary>Зацепил ещё одного, без урона.</summary>
        protected void Grab()
        {
            Left--;
            Taken++;
        }

        /// <summary>Следующий ближайший к месту нажатия. У переката ищет по очереди вдоль всего пути. Не ближе from метров.</summary>
        protected EnemyBody Next(float radius, HashSet<EnemyBody> except, Pick pick, float from = 0f)
        {
            const int Places = 5;
            if (!Press.IsStrip) return Owner.Nearest(Press.At, radius, except, pick, from);
            for (int i = 0; i < Places; i++)
            {
                EnemyBody next = Owner.Nearest(Press.Spot(turn++ % Places, Places), radius, except, pick, from);
                if (next != null) return next;
            }
            return null;
        }

        /// <summary>Убивает и вычитает из числа. still — падает там, где стоит, иначе летит вдоль way.</summary>
        protected void Kill(EnemyBody enemy, Vector3 way, float push, float lift, float freeze, bool still)
        {
            Grab();
            Owner.Hurt(enemy, way, push, lift, freeze, still);
        }

        protected static Vector3 Chest(EnemyBody enemy) => enemy.transform.position + Vector3.up * (1.2f * enemy.transform.localScale.y);
    }
}
