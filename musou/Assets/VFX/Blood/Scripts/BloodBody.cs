using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Необязательная подсказка для крови на теле. Без этого компонента модель пачкается сама: система находит скелет,
    /// меряет рост и раскладывает следы по костям. Вешать, только если новую модель надо поправить руками.
    /// </summary>
    [DisallowMultipleComponent, AddComponentMenu("Musou/Кровь на теле")]
    public sealed class BloodBody : MonoBehaviour
    {
        [Tooltip("Снять галку — кровь к модели не липнет")] public bool stains = true;
        [Range(0.2f, 4f), Tooltip("Размер пятен относительно роста")] public float size = 1f;
        [Tooltip("Сколько следов держит. 0 — как в книге крови")] public int limit;
        [Tooltip("Клинок. Пусто — берём из PlayerWeapons, если он есть")] public Transform blade;
        [Tooltip("Куда ложится кровь: кости или любые точки тела. Пусто — система выберет сама")] public Transform[] spots;
    }

    /// <summary>
    /// Что система знает о модели: куда на ней может лечь кровь. Ни имён костей, ни развёртки, ни материалов не требует.
    /// Humanoid — по карте костей аватара, другой скелет — по самим костям, модель без скелета — целиком.
    /// </summary>
    public sealed class BloodSkin
    {
        /// <summary>Отрезок тела: кровь ложится в любую точку между from и to и дальше едет вместе с from.</summary>
        public struct Part
        {
            public Transform from, to;
            public float weight; // как часто сюда прилетает
            public float reach;  // от этой точки до поверхности, м. 0 — как у обычной кости
        }

        private static readonly (HumanBodyBones from, HumanBodyBones to, float weight)[] Human =
        {
            (HumanBodyBones.Hips, HumanBodyBones.Spine, 1.2f),
            (HumanBodyBones.Spine, HumanBodyBones.Neck, 3f),
            (HumanBodyBones.Head, HumanBodyBones.Head, 0.9f),
            (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 0.8f),
            (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 0.8f),
            (HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 1f),
            (HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 1f),
            (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 1.4f),
            (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 1.4f),
            (HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 1f),
            (HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 1f),
        };

        private readonly Renderer first;
        private readonly SkinnedMeshRenderer[] skins;
        private float weights;
        private Renderer shown; // кого видели на экране в прошлый раз, с него и начинаем

        public Transform Root { get; }
        public BloodBody Hint { get; }
        public List<Part> Parts { get; } = new List<Part>(16);
        /// <summary>Рост в метрах. Меряем по костям, поэтому поза и поворот не важны.</summary>
        public float Height { get; private set; } = 1.8f;
        public Transform Blade { get; }
        public float Size => Hint != null ? Hint.size : 1f;

        /// <summary>Модель сейчас на экране. Запасные тела толпы и исчезнувшие сюда не попадают.</summary>
        public bool IsShown => Root != null && first != null && Root.localScale.x > 0.01f && AnyShown();
        /// <summary>Модель подменили на ходу: старые кости пропали.</summary>
        public bool IsStale => Root == null || first == null || Parts.Count == 0 || Parts[0].from == null;

        public BloodSkin(Transform root)
        {
            Root = root;
            Hint = root.GetComponentInChildren<BloodBody>();
            skins = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            first = skins.Length > 0 ? skins[0] : (Renderer)root.GetComponentInChildren<MeshRenderer>();
            foreach (SkinnedMeshRenderer skin in skins)
            {
                if (!skin.enabled || !skin.gameObject.activeInHierarchy) continue;
                first = skin;
                break;
            }
            var weapons = root.GetComponentInChildren<PlayerWeapons>();
            Blade = Hint != null && Hint.blade != null ? Hint.blade : weapons != null ? weapons.Sword : null;

            var animator = root.GetComponentInChildren<Animator>();
            if (Hint != null && Hint.spots != null && Hint.spots.Length > 0) ByHand(Hint.spots);
            else if (animator != null && animator.isHuman) ByHuman(animator);
            if (Parts.Count == 0) ByBones(skins);
            if (first != null && (animator == null || !animator.isHuman)) Height = Mathf.Max(0.2f, Mathf.Max(first.bounds.size.x, first.bounds.size.y, first.bounds.size.z));
            if (Parts.Count == 0) Whole(root);
        }

        /// <summary>Целого врага толпа рисует одним скином, разрубленного другими, поэтому смотрим на все.</summary>
        private bool AnyShown()
        {
            if (shown == null) shown = first;
            if (shown.enabled && shown.gameObject.activeInHierarchy) return true;
            foreach (SkinnedMeshRenderer skin in skins)
            {
                if (skin == null || !skin.enabled || !skin.gameObject.activeInHierarchy) continue;
                shown = skin;
                return true;
            }
            if (first != shown && first.enabled && first.gameObject.activeInHierarchy)
            {
                shown = first;
                return true;
            }
            return false;
        }

        private void Add(Transform from, Transform to, float weight)
        {
            if (from == null) return;
            Parts.Add(new Part { from = from, to = to != null ? to : from, weight = weight });
            weights += weight;
        }

        /// <summary>Скелета нет: бочка, голем из кубов, статуя. Каждый меш — одно место, глубина по его размеру.</summary>
        private void Whole(Transform root)
        {
            float low = float.MaxValue, high = float.MinValue;
            foreach (MeshRenderer mesh in root.GetComponentsInChildren<MeshRenderer>())
            {
                Vector3 half = mesh.bounds.extents;
                low = Mathf.Min(low, mesh.bounds.center.y - half.y);
                high = Mathf.Max(high, mesh.bounds.center.y + half.y);
                Parts.Add(new Part { from = mesh.transform, to = mesh.transform, weight = half.magnitude, reach = half.magnitude });
                weights += half.magnitude;
            }
            if (high > low) Height = Mathf.Max(0.2f, high - low);
        }

        private void ByHand(Transform[] spots)
        {
            foreach (Transform spot in spots) if (spot != null) Add(spot, spot.childCount > 0 ? spot.GetChild(0) : spot, 1f);
        }

        private void ByHuman(Animator animator)
        {
            foreach (var h in Human) Add(animator.GetBoneTransform(h.from), animator.GetBoneTransform(h.to), h.weight);
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips), head = animator.GetBoneTransform(HumanBodyBones.Head);
            Transform thigh = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg), knee = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg), foot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            if (hips == null || head == null || thigh == null || knee == null || foot == null) return;
            float leg = Vector3.Distance(thigh.position, knee.position) + Vector3.Distance(knee.position, foot.position);
            Height = Mathf.Max(0.2f, (leg + Vector3.Distance(hips.position, head.position)) * 1.2f);
        }

        /// <summary>Скелет не человеческий: берём длинные кости, на пальцы и ленточки не размениваемся.</summary>
        private void ByBones(SkinnedMeshRenderer[] skins)
        {
            var seen = new HashSet<Transform>();
            var found = new List<(Transform from, Transform to, float length)>();
            foreach (SkinnedMeshRenderer skin in skins)
            foreach (Transform bone in skin.bones)
            {
                if (bone == null || !seen.Add(bone)) continue;
                for (int i = 0; i < bone.childCount; i++)
                {
                    Transform child = bone.GetChild(i);
                    found.Add((bone, child, Vector3.Distance(bone.position, child.position)));
                }
            }
            found.Sort((a, b) => b.length.CompareTo(a.length));
            for (int i = 0; i < found.Count && i < 24; i++) if (found[i].length > 0.01f) Add(found[i].from, found[i].to, found[i].length);
        }

        /// <summary>Ближайшая к точке часть тела.</summary>
        public bool Nearest(Vector3 to, out Part part, out Vector3 at)
        {
            part = default;
            at = to;
            float best = float.PositiveInfinity;
            foreach (Part p in Parts)
            {
                if (p.from == null) continue;
                Vector3 a = p.from.position, along = (p.to != null ? p.to.position : a) - a;
                float t = along.sqrMagnitude > 0.00001f ? Mathf.Clamp01(Vector3.Dot(to - a, along) / along.sqrMagnitude) : 0f;
                Vector3 near = a + along * t;
                float distance = (near - to).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                part = p;
                at = near;
            }
            return best < float.PositiveInfinity;
        }

        public bool Any(out Part part, out Vector3 at)
        {
            float left = Random.value * weights;
            foreach (Part p in Parts)
            {
                left -= p.weight;
                if (left > 0f || p.from == null) continue;
                part = p;
                at = Vector3.Lerp(p.from.position, p.to != null ? p.to.position : p.from.position, Random.value);
                return true;
            }
            part = default;
            at = default;
            return false;
        }
    }
}
