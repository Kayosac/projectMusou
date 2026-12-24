using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Как чувствуется, что мир рвёт: дрожь камеры перед толчком, сам толчок и обломки, которые срываются с краёв.
    /// Висит на камере рядом с остальными реакциями, ставит его ShoreMap.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShoreQuake : MonoBehaviour, ICameraReaction
    {
        [SerializeField, Tooltip("Дрожь перед толчком, градусы")] private float rumble = 0.35f;
        [SerializeField, Tooltip("Тряска от толчка, градусы")] private float shake = 1.5f;
        [SerializeField, Tooltip("За сколько секунд стихает")] private float shakeTime = 0.55f;
        [SerializeField, Tooltip("Рывок кадра на толчке")] private CameraFrame kick = new CameraFrame { distance = 0.35f, nod = 1.1f, fov = 3f, shift = new Vector3(0f, -0.14f, 0f) };

        private const float KickRate = 2.2f, KickDamping = 0.55f;

        private sealed class Crumb
        {
            public Transform Home;
            public Vector3 Speed, Axis;
            public float Spin, Left;
        }

        private readonly List<Crumb> crumbs = new List<Crumb>();
        private CameraFrame push, pushSpeed;
        private float power, clock;
        private int next;

        /// <summary>Чья дрожь сейчас под ногами.</summary>
        public ShoreTide Tide { get; set; }

        public void React(PlayerCamera look, float dt, ref CameraFrame frame)
        {
            if (dt < 0f)
            {
                push = pushSpeed = new CameraFrame();
                power = 0f;
            }
            else if (dt > 0f)
            {
                CameraSpring.Step(ref push, ref pushSpeed, new CameraFrame(), KickRate, KickDamping, dt);
                power *= Mathf.Exp(-3f * dt / Mathf.Max(shakeTime, 0.01f));
                clock += dt * 17f;
            }
            float all = power * shake + (Tide != null ? Tide.Rumble * rumble : 0f);
            frame += push;
            frame.nod += Noise(5f) * all;
            frame.roll += Noise(23f) * all;
        }

        private float Noise(float row) => Mathf.PerlinNoise(clock, row) * 2f - 1f;

        /// <param name="strength">1 — обычный толчок.</param>
        public void Jolt(float strength)
        {
            power = Mathf.Max(power, strength);
            pushSpeed += kick * (strength / CameraSpring.KickPeak(KickRate, KickDamping));
        }

        // ───────── Обломки ─────────

        /// <summary>Заготавливает обломки. Живут на карте и пропадают вместе с ней.</summary>
        public void Stock(ShoreKit kit, Transform root)
        {
            crumbs.Clear();
            next = 0;
            for (int i = 0; i < 170; i++)
            {
                kit.Parent = root;
                float size = Mathf.Lerp(0.16f, 0.95f, Mathf.Pow(ShoreNoise.Hash(i, 3, 71), 2f));
                GameObject thing = kit.Shape("Осколок", ShoreKit.PrismMesh(size * Mathf.Lerp(1.6f, 4.5f, ShoreNoise.Hash(i, 4, 71)), size), kit.Rock, false);
                thing.SetActive(false);
                crumbs.Add(new Crumb { Home = thing.transform });
            }
        }

        /// <summary>Осыпает край куска: осколки подпрыгивают и валятся в пустоту. Всё в координатах куска.</summary>
        public void Shed(Transform piece, ShorePort port, int count, float reach)
        {
            if (crumbs.Count == 0) return;
            Vector2 flat = ShoreLayout.Out(port.Side);
            Vector3 way = new Vector3(flat.x, 0f, flat.y), along = Vector3.Cross(Vector3.up, way), at = new Vector3(port.At.x, 0f, port.At.y);
            for (int i = 0; i < count; i++)
            {
                Crumb crumb = crumbs[next++ % crumbs.Count];
                crumb.Home.gameObject.SetActive(true);
                crumb.Home.SetParent(piece, false);
                crumb.Home.localPosition = at + along * Random.Range(-reach, reach) - way * Random.Range(-0.4f, 1.2f) + Vector3.down * Random.Range(0f, 2.5f);
                crumb.Home.localRotation = Random.rotationUniform;
                crumb.Speed = way * Random.Range(0.6f, 4.5f) + Vector3.up * Random.Range(1f, 8f) + along * Random.Range(-1.5f, 1.5f);
                crumb.Axis = Random.onUnitSphere;
                crumb.Spin = Random.Range(60f, 340f);
                crumb.Left = 4.5f;
            }
        }

        /// <summary>Выбивает осколки из места удара. Место и сторона, куда летят, в координатах куска.</summary>
        public void Burst(Transform piece, Vector3 at, Vector3 way, int count, float power)
        {
            if (crumbs.Count == 0) return;
            for (int i = 0; i < count; i++)
            {
                Crumb crumb = crumbs[next++ % crumbs.Count];
                crumb.Home.gameObject.SetActive(true);
                crumb.Home.SetParent(piece, false);
                Vector3 side = Vector3.ProjectOnPlane(Random.onUnitSphere, way).normalized;
                crumb.Home.localPosition = at + side * Random.Range(0f, 5f + 6f * power);
                crumb.Home.localRotation = Random.rotationUniform;
                crumb.Speed = side * Random.Range(4f, 16f + 12f * power) + way * Random.Range(2f, 14f);
                crumb.Axis = Random.onUnitSphere;
                crumb.Spin = Random.Range(60f, 420f);
                crumb.Left = 4.5f;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            foreach (Crumb crumb in crumbs)
            {
                if (crumb.Left <= 0f || crumb.Home == null) continue;
                crumb.Left -= dt;
                if (crumb.Left <= 0f)
                {
                    crumb.Home.gameObject.SetActive(false);
                    continue;
                }
                crumb.Speed.y -= 17f * dt;
                crumb.Home.localPosition += crumb.Speed * dt;
                crumb.Home.localRotation = Quaternion.AngleAxis(crumb.Spin * dt, crumb.Axis) * crumb.Home.localRotation;
            }
        }
    }
}
