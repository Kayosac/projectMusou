using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Musou
{
    /// <summary>
    /// Камера в прицеле: подъезжает к правому плечу, сужает обзор и уводит героиню в лёгкое размытие, пока зажата ПКМ.
    /// Взгляд не поворачивает: середина экрана это место, куда полетит пуля. Отдачу делает StrikeCameraReaction, кадр Aim_Shot.
    /// </summary>
    [SaveDuringPlay]
    [DisallowMultipleComponent]
    public sealed class AimCameraReaction : MonoBehaviour, ICameraReaction
    {
        [SerializeField, Tooltip("Кадр в прицеле, поправка к обычному")] private CameraFrame close = new CameraFrame { distance = -3.1f, shift = new Vector3(-0.24f, 0.16f, 0f), fov = -11f };
        [SerializeField, Tooltip("То же в воздухе: она лежит боком, и голова ближе к середине экрана")] private CameraFrame afloat = new CameraFrame { distance = -2.45f, shift = new Vector3(0.04f, 0.1f, 0f), fov = -8f };
        [SerializeField, Tooltip("Ещё чуть ближе, пока держит: столько наберётся за две секунды")] private CameraFrame creep = new CameraFrame { fov = -4f };
        [SerializeField, Range(0.3f, 6f), Tooltip("Как быстро подъезжает, колебаний в секунду")] private float inRate = 2.1f;
        [SerializeField, Range(0.3f, 6f), Tooltip("Как быстро отъезжает")] private float outRate = 0.9f;
        [SerializeField, Tooltip("Сколько секунд после выстрела ещё стоит у плеча: видно, кого пробило")] private float linger = 0.35f;

        [Header("Размытие героини")]
        [SerializeField, Range(0f, 8f), Tooltip("Сила размытия вблизи. 0 — выключить")] private float blur = 6f;
        [SerializeField, Tooltip("Дальше этого от камеры всё резко, м. Пистолет на вытянутой руке почти у этой границы")] private float sharpFrom = 2.1f;

        private CameraFrame place, placeSpeed;
        private float held, loosed = 99f, soft;
        private bool floated;
        private Volume volume;
        private DepthOfField focus;

        public void React(PlayerCamera look, float dt, ref CameraFrame frame)
        {
            if (dt < 0f)
            {
                place = placeSpeed = new CameraFrame();
                Focus(soft = 0f);
                return;
            }
            bool aims = look.Combat != null && look.Combat.IsAiming;
            Focus(soft = Mathf.MoveTowards(soft, aims ? 1f : 0f, dt / (aims ? 0.35f : 0.25f)));
            if (aims) floated = look.Combat.Floats;
            held = aims ? held + dt : 0f;
            // Прицел сорвали прыжком или перекатом: ждать нечего, сразу назад. В воздухе отдача бросает её в сальто прямо на камеру, там тоже не ждём.
            loosed = aims ? 0f : !floated && look.Combat != null && look.Combat.StrikeName == PlayerCombat.AimShot ? loosed + dt : 99f;
            aims |= loosed < linger;
            CameraFrame target = aims ? (floated ? afloat : close) + creep * Mathf.SmoothStep(0f, 1f, held / 2f) : new CameraFrame();
            CameraSpring.Step(ref place, ref placeSpeed, target, aims ? inRate : floated ? outRate * 1.8f : outRate, 0.95f, dt);
            frame += place;
        }

        /// <summary>Глубина резкости HDRP, только ближняя зона: размыто то, что у самой камеры, враги остаются резкими.</summary>
        private void Focus(float amount)
        {
            if (!Application.isPlaying) return;
            if (volume == null)
            {
                if (amount <= 0f || blur <= 0f) return;
                volume = new GameObject("Размытие в прицеле").AddComponent<Volume>();
                volume.transform.SetParent(transform, false);
                volume.isGlobal = true;
                volume.priority = 60f;
                focus = volume.profile.Add<DepthOfField>(true);
                focus.quality.value = ScalableSettingLevelParameter.LevelCount; // свои числа, а не из уровня качества
                focus.focusMode.value = DepthOfFieldMode.Manual;
                focus.farFocusStart.value = 9000f;
                focus.farFocusEnd.value = 10000f;
                focus.farMaxBlur = 0f;
                focus.nearSampleCount = 7;
                focus.nearFocusStart.value = 0.4f;
            }
            volume.enabled = amount > 0f && blur > 0f;
            focus.nearFocusEnd.value = sharpFrom;
            focus.nearMaxBlur = blur * Mathf.SmoothStep(0f, 1f, amount);
        }

        private void OnDisable()
        {
            if (volume != null) volume.enabled = false;
        }

        private void OnDestroy()
        {
            if (volume == null) return;
            Destroy(volume.profile);
            Destroy(volume.gameObject);
        }
    }
}
