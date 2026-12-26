using UnityEngine;

namespace Musou
{
    public enum RobotKind { Gun, Saw }

    /// <summary>
    /// Парящий робот с одной пушкой. Держит его PlayerRobots: зовёт Tick каждый кадр и Volley на каждый выстрел героини по ПКМ.
    /// Живёт в её времени, а не во времени мира: когда враги вязнут, он нет.
    /// Убитые им считаются как её собственные: он бьёт тем же EnemyBody.TakeHit, оттуда же приходят опыт и материальность.
    /// Своих карточек у роботов нет: бьют они эффектами, которые стоят на ПКМ, числа берут из строки ЛКМ.
    /// Новый робот: наследник, значение в RobotKind, строка в PlayerRobots.Known и строка в PlayerRobots.Make.
    /// </summary>
    public abstract class Robot
    {
        protected readonly PlayerRobots Owner;

        public readonly RobotKind Kind;
        /// <summary>Сам робот на сцене. Коллайдеров у него нет: ни камере, ни врагам он не мешает.</summary>
        public readonly Transform Body;
        /// <summary>Скольких убил сам и скольких залпом на ПКМ.</summary>
        public int OwnKills { get; private set; }
        public int VolleyKills { get; private set; }

        protected Robot(PlayerRobots owner, RobotKind kind, Transform body)
        {
            Owner = owner;
            Kind = kind;
            Body = body;
            body.position = owner.Feet + Vector3.up * 7f; // прилетает сверху
        }

        /// <summary>Через сколько секунд он убивает очередного базового врага сам.</summary>
        protected float Every => Owner.Every;

        /// <param name="dt">Время героини.</param>
        /// <param name="fights">Можно ли бить самому. Летает он всегда.</param>
        public abstract void Tick(float dt, bool fights);

        /// <summary>Героиня выстрелила: залп туда же.</summary>
        /// <param name="mark">В кого попала. Пусто — ни в кого.</param>
        /// <param name="at">Куда пришлась пуля.</param>
        public abstract void Volley(EnemyBody mark, Vector3 at);

        /// <summary>Героиню перенесло: вместе с ней сразу и он.</summary>
        public virtual void Shift(Vector3 by) => Body.position += by;

        public virtual void Dispose()
        {
            if (Body != null) Object.Destroy(Body.gameObject);
        }

        protected static Vector3 Chest(EnemyBody enemy) => enemy.transform.position + Vector3.up * (1.2f * enemy.transform.localScale.y);

        /// <summary>
        /// Всё ещё тот самый враг, что был у этого места. Живые тела у толпы наперечёт: дальнего она в конце кадра забирает обратно
        /// и может отдать другому. Поэтому цель помним местом, а тело ей ищем заново в миг удара (PlayerRobots.Nearest).
        /// </summary>
        protected static bool Holds(EnemyBody enemy, Vector3 chest) =>
            enemy != null && enemy.isActiveAndEnabled && enemy.IsAlive && (Chest(enemy) - chest).sqrMagnitude < 1.5f * 1.5f;

        /// <summary>Попал.</summary>
        /// <param name="move">Имя удара для крови и разрезов.</param>
        /// <param name="cuts">Режет, а не дырявит: убитый разваливается.</param>
        /// <param name="sparks">Этот выстрел запускает эффекты с ПКМ. Залп вместе с ней не запускает: их уже запустила она.</param>
        protected void Hit(EnemyBody enemy, Vector3 way, int damage, float push, float lift, string move, bool cuts, bool volley, bool sparks)
        {
            if (sparks && enemy.IsAlive) Owner.Spark(enemy, way, Body.position); // до урона: бомбе и ядру нужно целое тело
            bool alive = enemy.IsAlive;
            enemy.TakeHit(way, damage, push, lift, 0f);
            bool killed = alive && !enemy.IsAlive;
            Transform rest = killed && cuts ? EnemyPieces.Cut(enemy, move, 0, way, push, lift, 0f) : null;
            BloodFx.Wound(move, 0, rest != null ? rest : enemy.transform, way, killed && rest == null, 0f);
            if (!killed) return;
            if (volley) VolleyKills++;
            else OwnKills++;
        }
    }
}
