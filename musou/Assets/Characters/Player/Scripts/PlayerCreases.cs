using UnityEngine;

namespace Musou
{
    /// <summary>Каждый кадр ставит кости сгиба в бёдрах, чтобы шорты не сминались. Сама работа в HeroCreases.</summary>
    [DefaultExecutionOrder(39)] // после PlayerFeet и всех, кто двигает таз и ноги
    public sealed class PlayerCreases : MonoBehaviour
    {
        private HeroCreases creases;

        private void Awake() => creases = new HeroCreases(GetComponentInChildren<Animator>()); // аниматор ещё не работал, модель стоит в исходной позе

        private void LateUpdate()
        {
            if (Time.deltaTime > 0f) creases.Fold();
        }
    }
}
