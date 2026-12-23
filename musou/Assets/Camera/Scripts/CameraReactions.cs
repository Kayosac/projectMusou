using Unity.Cinemachine;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Складывает поправки всех ICameraReaction на этом же объекте и отдаёт их Cinemachine.
    /// Поправки живут один кадр и кладутся в сам Third Person Follow и в поворот Pivot, поэтому обход стен и земли
    /// считается уже с ними, а базовые дистанцию, плечо и обзор можно крутить в инспекторе прямо во время игры.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CinemachineThirdPersonFollow))]
    public sealed class CameraReactions : CinemachineExtension
    {
        [SerializeField, Tooltip("Ниже этого наклона удары камеру не опускают, градусы. Иначе она уходит в землю")] private float lowestPitch = -12f;

        private PlayerCamera look;
        private CinemachineThirdPersonFollow follow;
        private ICameraReaction[] reactions;

        private bool changed;
        private Vector3 baseShoulder;
        private float baseSide, baseDistance;
        private Quaternion baseView;
        private float nod;

        public override void PrePipelineMutateCameraStateCallback(CinemachineVirtualCameraBase vcam, ref CameraState state, float deltaTime)
        {
            if (!Application.isPlaying || !FindParts(vcam)) return;

            var frame = new CameraFrame();
            foreach (ICameraReaction reaction in reactions)
                if (((Behaviour)reaction).enabled) reaction.React(look, deltaTime, ref frame);

            baseShoulder = follow.ShoulderOffset;
            baseSide = follow.CameraSide;
            baseDistance = follow.CameraDistance;
            changed = true;

            // Облёт: на время расчёта кадра поворачиваем саму точку слежения, взгляд игрока при этом не меняется.
            float tilt = Mathf.Max(frame.tilt, Mathf.Min(lowestPitch - look.Pitch, 0f));
            baseView = look.Pivot.rotation;
            look.Pivot.rotation = Quaternion.Euler(look.Pitch + tilt, look.Yaw - frame.swing, 0f);
            Vector3 shift = Quaternion.Euler(0f, frame.swing, 0f) * frame.shift;

            follow.CameraSide = 1f;
            follow.ShoulderOffset = new Vector3(Mathf.Lerp(-baseShoulder.x, baseShoulder.x, baseSide), baseShoulder.y, baseShoulder.z) + shift;
            follow.CameraDistance = Mathf.Max(baseDistance + frame.distance, 0.9f);
            state.Lens.FieldOfView += frame.fov;
            state.Lens.Dutch += frame.roll;
            nod = frame.nod;
        }

        protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
        {
            if (stage != CinemachineCore.Stage.Body || !changed) return;
            changed = false;
            follow.ShoulderOffset = baseShoulder;
            follow.CameraSide = baseSide;
            follow.CameraDistance = baseDistance;
            look.Pivot.rotation = baseView;
            state.OrientationCorrection = state.OrientationCorrection * Quaternion.Euler(nod, 0f, 0f);
        }

        private bool FindParts(CinemachineVirtualCameraBase vcam)
        {
            if (follow == null) follow = GetComponent<CinemachineThirdPersonFollow>();
            if (reactions == null) reactions = GetComponents<ICameraReaction>();
            if (look == null && vcam.Follow != null) look = vcam.Follow.GetComponentInParent<PlayerCamera>();
            return follow != null && look != null;
        }
    }
}
