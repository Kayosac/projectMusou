using System;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Заряды приёма на ПКМ. У Цубаки это шесть патронов револьвера, у других персонажей будет своё, поэтому числа лежат на префабе.
    /// Одно нажатие тратит один заряд, каким бы ни вышел выстрел. Прицел, к которому она вернулась после удара, не отпуская кнопку, второй раз не платит.
    /// Перезарядки нет: заряды возвращаются сами, по одному, в драке тоже.
    /// </summary>
    [DefaultExecutionOrder(-6)] // до PlayerCombat: вернувшийся заряд доступен в том же кадре
    public sealed class PlayerCharges : MonoBehaviour
    {
        [SerializeField, Tooltip("Сколько всего")] private int most = 6;
        [SerializeField, Tooltip("За сколько секунд возвращается один")] private float refill = 2f;

        private float filling;
        private int more;
        private bool paid;

        public int Most => Mathf.Max(Whole + more, 1);
        /// <summary>Сколько всего без карточки «Заряд».</summary>
        public int Whole => most + Extra;
        /// <summary>Сколько у неё без модулей базы.</summary>
        public int Own => most;
        /// <summary>Прибавка от модулей базы, ставит BaseGear в начале вылазки.</summary>
        public int Extra { get; set; }
        /// <summary>«Заряд»: ещё столько. Прибавленный сразу готов. Ставит PlayerPerks.</summary>
        public int More
        {
            get => more;
            set
            {
                int grown = value - more;
                more = value;
                Left = Mathf.Clamp(Left + Mathf.Max(grown, 0), 0, Most);
            }
        }
        /// <summary>«Перезарядка»: возвращается на столько секунд раньше. Ставит PlayerPerks.</summary>
        public float Sooner { get; set; }
        /// <summary>За сколько возвращался бы один, если раньше на sooner секунд.</summary>
        public float RefillWith(float sooner) => Mathf.Max(refill - sooner, 0.1f);
        private float Refill => RefillWith(Sooner);
        public int Left { get; private set; }
        /// <summary>Насколько вернулся следующий заряд, от 0 до 1.</summary>
        public float Filling => Left >= Most ? 0f : Mathf.Clamp01(filling / Refill);
        /// <summary>Кнопку нажали, когда зарядов не было. Пока её не отпустят и не нажмут снова, от неё ничего не будет.</summary>
        public bool IsDud { get; private set; }
        /// <summary>Нажали впустую: сухой щелчок.</summary>
        public event Action Dry;

        private void Awake() => Fill();

        private void Update()
        {
            if (Left >= Most)
            {
                filling = 0f;
                return;
            }
            filling += Time.deltaTime;
            if (filling < Refill) return;
            filling -= Refill;
            Left++;
        }

        /// <summary>Все на месте: начало вылазки.</summary>
        public void Fill()
        {
            Left = Most;
            filling = 0f;
            IsDud = false;
        }

        /// <summary>«Трофей»: один сразу вернулся. Все и так на месте — ничего.</summary>
        public void Return() => Left = Mathf.Min(Left + 1, Most);

        /// <summary>Новое нажатие. false — зарядов нет, нажатия будто и не было.</summary>
        public bool Press()
        {
            paid = false;
            IsDud = Left <= 0;
            if (IsDud) Dry?.Invoke();
            return !IsDud;
        }

        /// <summary>Короткое нажатие стало выстрелом: платит всегда. Кнопку к этому мигу могли нажать снова, её оплату не трогает.</summary>
        public bool Spend()
        {
            if (Left <= 0) return false;
            Left--;
            return true;
        }

        /// <summary>Прицел начался: платит за нажатие, если за него ещё не заплачено. false — платить нечем.</summary>
        public bool Pay()
        {
            if (paid) return true;
            if (IsDud || Left <= 0) return false;
            Left--;
            paid = true;
            return true;
        }
    }
}
