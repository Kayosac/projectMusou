using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Карточка «Бросок»: рядом с настоящей катаной веером летят призрачные. Рубят так же, но в крупных не застревают,
    /// ловить их не нужно: долетели обратно и пропали. Пока героиня дерётся ногами, крутятся вместе с настоящей.
    /// </summary>
    public sealed partial class KatanaFlight
    {
        private const float Fan = 12f;        // градусов между соседними
        private const float GhostLag = 0.03f; // каждая следующая чуть позже: видно, что их несколько

        private sealed class Ghost
        {
            public readonly Dictionary<EnemyBody, float> Spared = new Dictionary<EnemyBody, float>();
            public Transform Body;
            public TrailRenderer Tail;
            public State State;
            public Vector3 Start, Way, Point;
            public float Time, Distance, Angle, NextCut, Side;
        }

        private readonly List<Ghost> ghosts = new List<Ghost>();
        private Material ghostLook;

        /// <summary>Сколько призрачных катан сейчас в воздухе.</summary>
        public int GhostsFlying
        {
            get
            {
                int flying = 0;
                foreach (Ghost ghost in ghosts)
                    if (ghost.State != State.Home) flying++;
                return flying;
            }
        }

        private void ThrowGhosts(float metres)
        {
            int count = upgrades != null ? upgrades.Ghosts : 0;
            for (int i = 0; i < count; i++)
            {
                if (i == ghosts.Count) ghosts.Add(MakeGhost(i));
                Ghost ghost = ghosts[i];
                ghost.Side = i % 2 == 0 ? 1f : -1f;
                int rank = i / 2 + 1;
                ghost.Way = Quaternion.AngleAxis(ghost.Side * rank * Fan, Vector3.up) * way;
                ghost.Start = ghost.Point = start;
                ghost.Distance = metres;
                if (Physics.Raycast(start, ghost.Way, out RaycastHit wall, metres + 0.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    ghost.Distance = Mathf.Max(wall.distance - 0.6f, 0.5f);
                ghost.Time = -GhostLag * (i + 1);
                ghost.Angle = 70f * (i + 1);
                ghost.Spared.Clear();
                ghost.State = State.Out;
                Show(ghost, false);
            }
        }

        private void DropGhosts()
        {
            foreach (Ghost ghost in ghosts)
            {
                ghost.State = State.Home;
                if (ghost.Body != null) Show(ghost, false);
            }
        }

        private void StepGhosts(float dt)
        {
            foreach (Ghost ghost in ghosts)
                if (ghost.State != State.Home) Step(ghost, dt);
        }

        private void Step(Ghost ghost, float dt)
        {
            ghost.Time += dt;
            if (ghost.Time < 0f) return;
            ghost.Angle = Mathf.Repeat(ghost.Angle + spin * 360f * dt, 360f);
            Vector3 from = ghost.Point;
            switch (ghost.State)
            {
                case State.Out:
                {
                    float s = Mathf.Clamp01(ghost.Time / outTime);
                    ghost.Point = ghost.Start + ghost.Way * (ghost.Distance * (1f - (1f - s) * (1f - s)));
                    Cut(from, ghost.Point, ghost.Way, true, damage, SameEnemy, ghost.Spared, false);
                    if (s >= 1f) Turn(ghost, State.Hang);
                    break;
                }
                case State.Hang:
                    if (clock >= ghost.NextCut)
                    {
                        ghost.NextCut = clock + hangEvery;
                        Cut(from, ghost.Point, ghost.Way, false, hangDamage, 0f, ghost.Spared, false);
                    }
                    if (ghost.Time < hangTime || (Waits && state == State.Hang)) break;
                    Turn(ghost, State.Back);
                    ghost.Start = ghost.Point;
                    ghost.Spared.Clear();
                    break;
                case State.Back:
                {
                    float s = Mathf.Clamp01(ghost.Time / backTime);
                    Vector3 home = transform.position + Vector3.up * height;
                    ghost.Point = Vector3.Lerp(ghost.Start, home, Mathf.Pow(s, 1.7f));
                    Cut(from, ghost.Point, ghost.Way, false, damage, SameEnemy, ghost.Spared, false);
                    if (s < 0.92f) break; // пропадает у самой руки
                    ghost.State = State.Home;
                    Show(ghost, false);
                    return;
                }
            }
            Quaternion turn = Quaternion.LookRotation(ghost.Way) * Quaternion.AngleAxis(12f * ghost.Side, Vector3.forward) * Quaternion.AngleAxis(ghost.Angle, Vector3.up);
            ghost.Body.SetPositionAndRotation(ghost.Point - turn * Vector3.forward * Middle, turn);
            if (!ghost.Body.gameObject.activeSelf) Show(ghost, true);
        }

        private static void Turn(Ghost ghost, State next)
        {
            ghost.State = next;
            ghost.Time = 0f;
        }

        private static void Show(Ghost ghost, bool on)
        {
            ghost.Body.gameObject.SetActive(on);
            ghost.Tail.Clear();
        }

        /// <summary>Та же катана, только белая и светится: берём сетки прямо с нынешней модели.</summary>
        private Ghost MakeGhost(int index)
        {
            if (ghostLook == null)
            {
                ghostLook = new Material(Shader.Find("Musou/HD Unlit"));
                ghostLook.SetColor("_UnlitColor", new Color(1.25f, 1.45f, 1.9f));
            }
            var ghost = new Ghost { Body = new GameObject("Призрачная катана " + (index + 1)).transform };
            ghost.Body.localScale = sword.lossyScale;
            foreach (MeshFilter part in sword.GetComponentsInChildren<MeshFilter>())
            {
                var piece = new GameObject(part.name, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                piece.SetParent(ghost.Body, false);
                piece.localPosition = sword.InverseTransformPoint(part.transform.position);
                piece.localRotation = Quaternion.Inverse(sword.rotation) * part.transform.rotation;
                Vector3 whole = sword.lossyScale, own = part.transform.lossyScale;
                piece.localScale = new Vector3(own.x / whole.x, own.y / whole.y, own.z / whole.z);
                piece.GetComponent<MeshFilter>().sharedMesh = part.sharedMesh;
                var view = piece.GetComponent<MeshRenderer>();
                var looks = new Material[part.sharedMesh.subMeshCount];
                for (int i = 0; i < looks.Length; i++) looks[i] = ghostLook;
                view.sharedMaterials = looks;
                view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var tip = new GameObject("Кончик").transform;
            tip.SetParent(ghost.Body, false);
            tip.position = ghost.Body.position + ghost.Body.rotation * Vector3.forward * (BladeLength * 0.8f);
            ghost.Tail = tip.gameObject.AddComponent<TrailRenderer>();
            ghost.Tail.sharedMaterial = ghostLook;
            ghost.Tail.time = 0.07f;
            ghost.Tail.minVertexDistance = 0.04f;
            ghost.Tail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(1f, 0f));
            ghost.Tail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return ghost;
        }

        private void OnDestroy()
        {
            foreach (Ghost ghost in ghosts)
                if (ghost.Body != null) Destroy(ghost.Body.gameObject);
            if (ghostLook != null) Destroy(ghostLook);
        }
    }
}
