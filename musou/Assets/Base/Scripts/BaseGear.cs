using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Что включённые модули меняют на вылазке. Поправки ложатся поверх чисел префаба и считаются заново в начале каждой вылазки.
    /// Модуль выключен или вытащен — поправка нулевая, и всё как без базы. Новому модулю дописать сюда строку.
    /// </summary>
    public static class BaseGear
    {
        public static void Equip(BaseStore store, PlayerController hero)
        {
            if (hero.TryGetComponent(out PlayerCharges charges))
            {
                BaseStore.Module drum = On(store, "drum");
                charges.Extra = drum != null ? Mathf.RoundToInt(drum.Values[0]) - charges.Own : 0;
                charges.Fill();
            }
            BaseStore.Module rush = On(store, "rush");
            hero.Ready = rush?.Values;
            if (hero.TryGetComponent(out PlayerUpgrades upgrades))
            {
                BaseStore.Module swap = On(store, "swap");
                upgrades.ExtraRerolls = swap != null ? Mathf.RoundToInt(swap.Values[0]) - upgrades.OwnRerolls : 0;
            }
            if (hero.TryGetComponent(out PlayerRobots robots))
            {
                BaseStore.Module partner = On(store, "partner");
                robots.Volleys = store == null || BaseStore.Off ? 1 : Mathf.RoundToInt(store.Bonus("drum", "partner")?.value ?? 1f);
                if (partner != null) robots.Bring(Mathf.RoundToInt(partner.Values[0]) > 1);
            }
            if (hero.TryGetComponent(out PlayerVitals vitals))
            {
                vitals.Cure = On(store, "cure")?.Values[0];
                BaseStore.Module chance = On(store, "chance");
                vitals.Lives = chance != null ? Mathf.RoundToInt(chance.Values[0]) : 0;
                vitals.RiseWith = new Vector2(BaseStore.Off ? store.Book.riseHealth : store.Bonus("cure", "chance")?.value ?? store.Book.riseHealth, store.Book.riseMateriality);
            }
        }

        private static BaseStore.Module On(BaseStore store, string id) => BaseStore.Off ? null : store.Working(id);
    }
}
