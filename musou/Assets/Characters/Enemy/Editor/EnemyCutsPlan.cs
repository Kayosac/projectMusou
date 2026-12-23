using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>
    /// Где резать врага. Всё считается от костей человеческого скелета в исходной позе, поэтому подойдёт любой новой модели:
    /// ни имён костей, ни размеров здесь нет.
    /// </summary>
    internal static class EnemyCutsPlan
    {
        /// <summary>Скелет в исходной позе и то, насколько каждая вершина принадлежит голове, рукам и ногам.</summary>
        public sealed class Figure
        {
            public Func<HumanBodyBones, Vector3> Bone;
            /// <summary>Сумма весов кости и всего, что на ней висит: шея, левая и правая рука, левая и правая нога.</summary>
            public float[] Head, LeftArm, RightArm, LeftLeg, RightLeg;
            public Vector3[] At;
        }

        public sealed class Line
        {
            public string Name;
            public EnemyCuts.Kind Kind;
            /// <summary>За какой костью едет отрезанное. Для половин это верх.</summary>
            public HumanBodyBones Bone;
            /// <summary>Как разрез идёт для того, кто бьёт врага в лицо: 0 поперёк, 90 сверху вниз, плюс поднимается вправо от него.</summary>
            public float Turn;
            public Vector3 Point, Normal;
            public float[] Field;
        }

        private const float Outside = -1f;

        public static List<Line> Build(Figure f)
        {
            Vector3 Mid(HumanBodyBones a, HumanBodyBones b, float t) => Vector3.Lerp(f.Bone(a), f.Bone(b), t);
            Vector3 hips = f.Bone(HumanBodyBones.Hips), neck = f.Bone(HumanBodyBones.Neck), head = f.Bone(HumanBodyBones.Head);
            Vector3 leftShoulder = f.Bone(HumanBodyBones.LeftUpperArm), rightShoulder = f.Bone(HumanBodyBones.RightUpperArm);
            Vector3 leftHip = f.Bone(HumanBodyBones.LeftUpperLeg), rightHip = f.Bone(HumanBodyBones.RightUpperLeg);
            Vector3 up = (neck - hips).normalized, right = (rightShoulder - leftShoulder).normalized, ahead = Vector3.Cross(right, up).normalized;

            var lines = new List<Line>
            {
                Limb(f, "Head", EnemyCuts.Kind.Head, HumanBodyBones.Head, f.Head, Mid(HumanBodyBones.Neck, HumanBodyBones.Head, 0.45f), Tilt(head - neck, ahead, 14f)),
                Limb(f, "LeftArm", EnemyCuts.Kind.LeftArm, HumanBodyBones.LeftUpperArm, f.LeftArm,
                    Mid(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 0.4f), Tilt(f.Bone(HumanBodyBones.LeftLowerArm) - leftShoulder, ahead, 18f)),
                Limb(f, "RightArm", EnemyCuts.Kind.RightArm, HumanBodyBones.RightUpperArm, f.RightArm,
                    Mid(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 0.4f), Tilt(f.Bone(HumanBodyBones.RightLowerArm) - rightShoulder, ahead, -18f)),
                Limb(f, "LeftLeg", EnemyCuts.Kind.LeftLeg, HumanBodyBones.LeftUpperLeg, f.LeftLeg,
                    Mid(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 0.5f), Tilt(f.Bone(HumanBodyBones.LeftLowerLeg) - leftHip, ahead, 12f)),
                Limb(f, "RightLeg", EnemyCuts.Kind.RightLeg, HumanBodyBones.RightUpperLeg, f.RightLeg,
                    Mid(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 0.5f), Tilt(f.Bone(HumanBodyBones.RightLowerLeg) - rightHip, ahead, -12f)),
            };

            // Пояс: чуть ниже рёбер, с лёгким наклоном.
            lines.Add(Half(f, "Waist", 0f, Vector3.Lerp(hips, neck, 0.36f), Tilt(up, ahead, 7f)));
            // Диагонали: от шеи у одного плеча до бедра напротив. Для бьющего спереди левое плечо врага справа.
            lines.Add(Slope(f, "SlopeRight", 60f, neck, leftShoulder, rightHip, right, up, ahead, 1f));
            lines.Add(Slope(f, "SlopeLeft", -60f, neck, rightShoulder, leftHip, right, up, ahead, -1f));
            // Сверху вниз: чуть в стороне от середины, иначе разрез пройдёт ровно по шву модели.
            Vector3 crown = head + up * 0.2f + right * 0.03f, groin = (leftHip + rightHip) * 0.5f - right * 0.012f;
            lines.Add(Half(f, "Split", 90f, groin, Vector3.Cross(ahead, crown - groin).normalized));
            return lines;
        }

        /// <summary>Наклоняет плоскость вокруг направления взгляда: ровный срез смотрится как у пластиковой куклы.</summary>
        private static Vector3 Tilt(Vector3 normal, Vector3 around, float degrees) => Quaternion.AngleAxis(degrees, around) * normal.normalized;

        /// <summary>Отрезанное лежит за плоскостью и принадлежит этой конечности. Всё остальное за плоскостью не трогаем.</summary>
        private static Line Limb(Figure f, string name, EnemyCuts.Kind kind, HumanBodyBones bone, float[] chain, Vector3 point, Vector3 normal)
        {
            var field = new float[f.At.Length];
            for (int v = 0; v < field.Length; v++) field[v] = chain[v] > 0.05f ? Safe(Vector3.Dot(f.At[v] - point, normal)) : Outside;
            return new Line { Name = name, Kind = kind, Bone = bone, Point = point, Normal = normal, Field = field };
        }

        /// <summary>
        /// Режет туловище. Руки и ноги целиком остаются там, куда попал их сустав: в исходной позе руки раскинуты,
        /// и плоскость отхватила бы их заодно.
        /// </summary>
        private static Line Half(Figure f, string name, float turn, Vector3 point, Vector3 normal)
        {
            var limbs = new (float[] chain, float side)[]
            {
                (f.LeftArm, Side(HumanBodyBones.LeftUpperArm)), (f.RightArm, Side(HumanBodyBones.RightUpperArm)),
                (f.LeftLeg, Side(HumanBodyBones.LeftUpperLeg)), (f.RightLeg, Side(HumanBodyBones.RightUpperLeg)),
            };
            float Side(HumanBodyBones bone)
            {
                float side = Vector3.Dot(f.Bone(bone) - point, normal);
                return Mathf.Abs(side) < 0.02f ? 0.02f * Mathf.Sign(side) : side;
            }
            var field = new float[f.At.Length];
            for (int v = 0; v < field.Length; v++)
            {
                float value = Vector3.Dot(f.At[v] - point, normal);
                foreach ((float[] chain, float side) in limbs) value = Mathf.Lerp(value, side, chain[v]);
                field[v] = Safe(value);
            }
            return new Line { Name = name, Kind = EnemyCuts.Kind.Half, Bone = HumanBodyBones.Spine, Turn = turn, Point = point, Normal = normal, Field = field };
        }

        private static Line Slope(Figure f, string name, float turn, Vector3 neck, Vector3 shoulder, Vector3 hip, Vector3 right, Vector3 up, Vector3 ahead, float side)
        {
            Vector3 high = Vector3.Lerp(neck, shoulder, 0.5f), low = hip + right * (side * 0.05f) + up * 0.1f;
            Vector3 normal = Vector3.Cross(high - low, ahead).normalized;
            if (Vector3.Dot(neck + up * 0.2f - low, normal) < 0f) normal = -normal; // отрезанное там, где голова
            return Half(f, name, turn, (high + low) * 0.5f, normal);
        }

        /// <summary>Вершина ровно на границе сбивает резку, поэтому чуть сдвигаем.</summary>
        private static float Safe(float value) => Mathf.Abs(value) < 0.0004f ? -0.0004f : value;
    }
}
