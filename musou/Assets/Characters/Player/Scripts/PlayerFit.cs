using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Подгоняет клипы под фигуру героини. Все клипы записаны на X Bot, а у неё другие ноги, каблук и толщина тела.
    /// Поправки лежат в самих клипах кривыми. FitTilt — на сколько градусов подвернуть таз, чтобы бедро не складывалось с животом.
    /// FitBody, FitLeft и FitRight — на сколько метров поднять таз и лодыжки, чтобы подошвы стояли на полу.
    /// FitHandX, Y и Z — куда отвести левую кисть: руки у неё короче, и клинок на плече иначе проходит сквозь затылок.
    /// Их считает PlayerFitting в редакторе при пересборке клипов, руками ничего вписывать не нужно. Как поправки двигают кости — в HeroFigure.
    /// </summary>
    [DefaultExecutionOrder(11)] // после PlayerFlight, до PlayerFeet: тот должен видеть уже верные стопы
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerFit : MonoBehaviour
    {
        [SerializeField, Range(0f, 1f), Tooltip("0 — клип как есть, каблук действует всегда")] private float strength = 1f;

        private static readonly int BodyId = Animator.StringToHash("FitBody"), LeftId = Animator.StringToHash("FitLeft"), RightId = Animator.StringToHash("FitRight"), TiltId = Animator.StringToHash("FitTilt");
        private static readonly int HandXId = Animator.StringToHash("FitHandX"), HandYId = Animator.StringToHash("FitHandY"), HandZId = Animator.StringToHash("FitHandZ");

        private PlayerController player;
        private Animator animator;
        private float weight = 1f, weightSpeed;

        public HeroFigure Figure { get; private set; }

        private void Awake()
        {
            player = GetComponent<PlayerController>();
            animator = GetComponentInChildren<Animator>();
            Figure = new HeroFigure(animator); // аниматор ещё не работал, модель стоит в исходной позе
            if (!Figure.IsWhole) enabled = false;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            // В воздухе пола под ней нет, поднимать стопы не от чего.
            bool air = player.IsAirborne;
            weight = Mathf.SmoothDamp(weight, air ? 0f : strength, ref weightSpeed, air ? 0.04f : 0.06f, Mathf.Infinity, dt);

            Transform model = animator.transform;
            Figure.Tuck(animator.GetFloat(TiltId) * strength);
            Figure.Heels();
            if (weight > 0.005f) Figure.Stand(model.up * weight, model.right, animator.GetFloat(BodyId), animator.GetFloat(LeftId), animator.GetFloat(RightId));
            var way = new Vector3(animator.GetFloat(HandXId), animator.GetFloat(HandYId), animator.GetFloat(HandZId)) * strength;
            if (way.sqrMagnitude > 0.000001f) Figure.Reach(model.TransformVector(way), model.right);
        }
    }
}
