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

        private PlayerUpgrades upgrades;
        private float filling;
        private bool paid;

        public int Most => most;
        public int Left { get; private set; }
        /// <summary>Насколько вернулся следующий заряд, от 0 до 1.</summary>
        public float Filling => Left >= most ? 0f : Mathf.Clamp01(filling / Mathf.Max(refill, 0.01f));
        /// <summary>За сколько секунд возвращается один, без усилений.</summary>
        public float RefillTime => refill;
        /// <summary>Кнопку нажали, когда зарядов не было. Пока её не отпустят и не нажмут снова, от неё ничего не будет.</summary>
        public bool IsDud { get; private set; }
        /// <summary>Нажали впустую: сухой щелчок.</summary>
        public event Action Dry;

        private void Awake()
        {
            upgrades = GetComponent<PlayerUpgrades>();
            Fill();
        }

        private void Update()
        {
            if (Left >= most)
            {
                filling = 0f;
                return;
            }
            filling += Time.deltaTime * (upgrades != null ? upgrades.Refill : 1f); // «Быстрые руки»
            if (filling < refill) return;
            filling -= refill;
            Left++;
        }

        /// <summary>Все на месте: начало вылазки.</summary>
        public void Fill()
        {
            Left = most;
            filling = 0f;
            IsDud = false;
        }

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
