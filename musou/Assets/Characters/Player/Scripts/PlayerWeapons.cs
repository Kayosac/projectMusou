using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Оружие в руках: пистолет справа, катана слева. Сами объекты лежат внутри костей кистей,
    /// их можно заменить на финальные модели (начало координат в середине рукояти, ствол и клинок вдоль +Z).
    /// В клипах записаны две кривые: GunSpin (прокрутка пистолета на пальце, обороты)
    /// и SwordTilt (угол катаны в ладони, градусы: плюс — клинок вдоль предплечья, минус — поперёк, 180 — обратный хват).
    /// Когда катана уходит из руки (подброс, бросок, воткнута в землю), клип ведёт её сам: SwordFree = 1,
    /// а SwordX/Y/Z и SwordQX/QY/QZ/QW задают положение и поворот относительно модели. Значения уже умножены на SwordFree,
    /// поэтому при переходах между клипами их нужно делить обратно на него.
    /// Так же GunFree, GunX/Y/Z и GunQX/QY/QZ/QW ведут пистолет на пальце раскрытой ладони, только относительно хвата, а не модели.
    /// Подброшенный пистолет ведут GunAir, GunAirX/Y/Z и GunAirQX/QY/QZ/QW: относительно модели, как у катаны.
    /// </summary>
    public sealed class PlayerWeapons : MonoBehaviour
    {
        [SerializeField] private Transform gun;
        [SerializeField] private Transform sword;
        [SerializeField, Tooltip("Ось прокрутки в координатах револьвера: указательный палец в спусковой скобе")] private Vector3 gunSpinPivot = new Vector3(0f, 0.0225f, 0.0625f);

        private static readonly int GunSpinId = Animator.StringToHash("GunSpin");
        private static readonly int SwordTiltId = Animator.StringToHash("SwordTilt");

        private static readonly int SwordFreeId = Animator.StringToHash("SwordFree");
        private static readonly int[] SwordPositionIds = { Animator.StringToHash("SwordX"), Animator.StringToHash("SwordY"), Animator.StringToHash("SwordZ") };
        private static readonly int[] SwordTurnIds = { Animator.StringToHash("SwordQX"), Animator.StringToHash("SwordQY"), Animator.StringToHash("SwordQZ"), Animator.StringToHash("SwordQW") };

        private static readonly int GunFreeId = Animator.StringToHash("GunFree");
        private static readonly int[] GunPositionIds = { Animator.StringToHash("GunX"), Animator.StringToHash("GunY"), Animator.StringToHash("GunZ") };
        private static readonly int[] GunTurnIds = { Animator.StringToHash("GunQX"), Animator.StringToHash("GunQY"), Animator.StringToHash("GunQZ"), Animator.StringToHash("GunQW") };

        private static readonly int GunAirId = Animator.StringToHash("GunAir");
        private static readonly int[] GunAirPositionIds = { Animator.StringToHash("GunAirX"), Animator.StringToHash("GunAirY"), Animator.StringToHash("GunAirZ") };
        private static readonly int[] GunAirTurnIds = { Animator.StringToHash("GunAirQX"), Animator.StringToHash("GunAirQY"), Animator.StringToHash("GunAirQZ"), Animator.StringToHash("GunAirQW") };

        private Animator animator;
        private Vector3 gunPosition;
        private Quaternion gunRotation;
        private Vector3 swordPosition;
        private Quaternion swordRotation;

        public Transform Gun => gun;
        public Transform Sword => sword;
        /// <summary>Катаны нет в руке: она летит или торчит во враге, и двигает её код боя. Пока true, скрипт её не трогает.</summary>
        public bool SwordAway { get; set; }

        private void Awake()
        {
            animator = GetComponentInChildren<Animator>();
            gunPosition = gun.localPosition;
            gunRotation = gun.localRotation;
            swordPosition = sword.localPosition;
            swordRotation = sword.localRotation;
        }

        private void LateUpdate()
        {
            Quaternion spin = Quaternion.AngleAxis(animator.GetFloat(GunSpinId) * 360f, Vector3.right);
            gun.localRotation = gunRotation * spin;
            gun.localPosition = gunPosition + gunRotation * (gunSpinPivot - spin * gunSpinPivot);
            if (Read(GunFreeId, GunPositionIds, GunTurnIds, out float held, out Vector3 gunShift, out Quaternion gunTurn))
            {
                gun.localPosition = Vector3.Lerp(gun.localPosition, gunPosition + gunRotation * gunShift, held);
                gun.localRotation = Quaternion.Slerp(gun.localRotation, gunRotation * gunTurn, held);
            }

            if (Read(GunAirId, GunAirPositionIds, GunAirTurnIds, out float flying, out Vector3 gunPoint, out Quaternion gunTumble)) Place(gun, gunPoint, gunTumble, flying);

            if (SwordAway) return;
            sword.localPosition = swordPosition;
            sword.localRotation = swordRotation * Quaternion.AngleAxis(animator.GetFloat(SwordTiltId), Vector3.right);

            if (Read(SwordFreeId, SwordPositionIds, SwordTurnIds, out float free, out Vector3 position, out Quaternion turn)) Place(sword, position, turn, free);
        }

        /// <summary>Ставит оружие в точку, заданную относительно модели. Вес меньше единицы оставляет его частично в руке.</summary>
        private void Place(Transform weapon, Vector3 position, Quaternion turn, float weight)
        {
            Transform model = animator.transform;
            weapon.SetPositionAndRotation(
                Vector3.Lerp(weapon.position, model.TransformPoint(position), weight),
                Quaternion.Slerp(weapon.rotation, model.rotation * turn, weight));
        }

        /// <summary>Читает кривые «оружие вне хвата». Возвращает false, если клип оружием сейчас не управляет.</summary>
        private bool Read(int weightId, int[] positionIds, int[] turnIds, out float weight, out Vector3 position, out Quaternion turn)
        {
            weight = animator.GetFloat(weightId);
            position = Vector3.zero;
            turn = Quaternion.identity;
            if (weight < 0.01f) return false;
            position = new Vector3(animator.GetFloat(positionIds[0]), animator.GetFloat(positionIds[1]), animator.GetFloat(positionIds[2])) / weight;
            turn = new Quaternion(animator.GetFloat(turnIds[0]), animator.GetFloat(turnIds[1]), animator.GetFloat(turnIds[2]), animator.GetFloat(turnIds[3])).normalized;
            return true;
        }
    }
}
