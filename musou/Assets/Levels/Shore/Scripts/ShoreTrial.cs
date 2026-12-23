using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Одно испытание вылазки. Место записано в координатах куска: кусок плавает и крутится, испытание вместе с ним.
    /// Водит его ShoreRun: зовёт Tick каждый кадр и OnKill на каждого убитого, а когда IsOver, раздаёт награду.
    /// Новое испытание: наследник, который сам решает, когда позвать End, и строчка в ShoreRun.Open.
    /// </summary>
    public abstract class ShoreTrial
    {
        /// <summary>Кусок, на котором оно стоит.</summary>
        public readonly Transform Home;
        /// <summary>Середина, в координатах куска.</summary>
        public readonly Vector3 At;
        public readonly float Radius;

        protected ShoreTrial(Transform home, Vector3 at, float radius)
        {
            Home = home;
            At = at;
            Radius = radius;
        }

        /// <summary>Закончилось, пройдено оно или нет. Выход открывается, когда закончились все.</summary>
        public bool IsOver { get; private set; }
        public bool HasPassed { get; private set; }
        /// <summary>Сколько уже сделано, от 0 до 1.</summary>
        public abstract float Share { get; }
        /// <summary>Что написать игроку внутри значка: сколько осталось.</summary>
        public abstract string Left { get; }
        /// <summary>Во сколько раз гуще обычного лезет толпа, пока героиня рядом.</summary>
        public virtual float Press => 1f;
        /// <summary>Середина в сцене.</summary>
        public Vector3 Middle => Home.TransformPoint(At);

        /// <summary>Внутри ли это место. Высоту берём с запасом: убитый в воздухе тоже внутри.</summary>
        public bool Covers(Vector3 place, float spare = 0f)
        {
            Vector3 off = Home.InverseTransformPoint(place) - At;
            float reach = Radius + spare;
            return off.y > -4f && off.y < 14f && off.x * off.x + off.z * off.z < reach * reach;
        }

        /// <param name="dt">Время мира: на «Сквозь» и в прицеле оно вязнет.</param>
        public virtual void Tick(float dt) { }
        public virtual void OnKill(EnemyBody enemy) { }
        /// <summary>Ещё одно испытание позади: оставшиеся становятся труднее.</summary>
        /// <param name="over">Сколько их уже закончилось.</param>
        public virtual void Raise(int over) { }

        /// <summary>Пройти сразу, для проб.</summary>
        public void Skip() => End(true);

        protected void End(bool passed)
        {
            if (IsOver) return;
            IsOver = true;
            HasPassed = passed;
        }
    }

    /// <summary>
    /// Удержание. Круг заполняется от убийств внутри него, а не от времени, и сам медленно пустеет: вылететь на разгоне и вернуться можно,
    /// надолго уйти нельзя. Чем он полнее, тем гуще толпа. Диздок, раздел «Удержание».
    /// </summary>
    public sealed class HoldTrial : ShoreTrial
    {
        private readonly ShoreRun.Rules rules;
        private float filled, need;

        /// <summary>Вспыхивает на каждом убийстве внутри и гаснет, от 0 до 1.</summary>
        public float Flash { get; private set; }

        public HoldTrial(Transform home, Vector3 at, in ShoreRun.Rules rules) : base(home, at, rules.radius)
        {
            this.rules = rules;
            need = Mathf.Max(rules.need, 1);
        }

        public override float Share => IsOver ? 1f : Mathf.Clamp01(filled / need);
        public override string Left => Mathf.CeilToInt(Mathf.Max(need - filled, 0f)).ToString();
        public override float Press => Share < 0.75f ? Mathf.Lerp(1f, rules.press.x, Share / 0.75f) : Mathf.Lerp(rules.press.x, rules.press.y, (Share - 0.75f) / 0.25f);

        public override void Tick(float dt)
        {
            Flash = Mathf.MoveTowards(Flash, 0f, dt / 0.3f);
            if (!IsOver) filled = Mathf.Max(filled - need / Mathf.Max(rules.empties, 1f) * dt, 0f);
        }

        public override void OnKill(EnemyBody enemy)
        {
            if (IsOver || enemy.KilledBy == HitBy.Body && !rules.countsRam || !Covers(enemy.transform.position)) return;
            filled += 1f;
            Flash = 1f;
            if (filled >= need) End(true);
        }

        /// <summary>Уже набранная доля остаётся прежней, растёт только то, сколько ещё убить.</summary>
        public override void Raise(int over)
        {
            float share = Share;
            need = Mathf.Max(rules.need + rules.needStep * over, 1);
            filled = share * need;
        }
    }
}
