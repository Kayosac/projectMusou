using UnityEngine;

namespace Musou
{
    /// <summary>Ставит кости сгиба в бёдрах, когда ноги уже на своих местах. Сама работа в HeroFigure.Creases.</summary>
    [DefaultExecutionOrder(39)] // после PlayerFeet и всех, кто двигает таз и ноги
    [RequireComponent(typeof(PlayerFit))]
    public sealed class PlayerCreases : MonoBehaviour
    {
        private PlayerFit fit;

        private void Awake() => fit = GetComponent<PlayerFit>();

        private void LateUpdate()
        {
            if (Time.deltaTime > 0f) fit.Figure.Creases();
        }
    }
}
