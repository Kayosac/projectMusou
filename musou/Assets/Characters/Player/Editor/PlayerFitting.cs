using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Musou.EditorTools
{
    /// <summary>
    /// Подгонка клипов под фигуру героини. Проигрывает каждый клип на X Bot и на ней, сравнивает, что стоит на полу,
    /// и считает поправки: на сколько подвернуть таз, чтобы бедро не складывалось с животом (кривая FitTilt),
    /// на сколько поднять или опустить таз и лодыжки (FitBody, FitLeft, FitRight), всё это применяет PlayerFit,
    /// куда отвести левую кисть, чтобы клинок шёл мимо головы так же, как у X Bot (FitHandX, Y, Z),
    /// и на сколько сдвинуть путь подброшенного оружия, чтобы оно выходило из её ладони и возвращалось в неё.
    /// Итог в Animations/Fit.json, в клипы его вписывает PlayerSetup. Считает сама, когда поменялся клип, модель или этот файл.
    /// </summary>
    internal static class PlayerFitting
    {
        private const string DataPath = "Assets/Characters/Player/Animations/Fit.json", Version = "5";
        private const float Rate = 60f;

        [Serializable] private sealed class Data { public Fit[] clips = Array.Empty<Fit>(); }
        [Serializable] internal sealed class Fit
        {
            public string name, key;
            public float[] tilt, body, left, right, handX, handY, handZ;       // градусы и метры, 60 раз в секунду
            public Vector3[] sword = new Vector3[2], gun = new Vector3[2];     // сдвиг пути в миг, когда оружие вышло из руки и когда вернулось

            public float[] Of(string curve) => curve switch { "FitTilt" => tilt, "FitBody" => body, "FitLeft" => left, "FitRight" => right, "FitHandX" => handX, "FitHandY" => handY, _ => handZ };
        }

        public static readonly string[] Curves = { "FitTilt", "FitBody", "FitLeft", "FitRight", "FitHandX", "FitHandY", "FitHandZ" };

        private static Data data;

        private static Data Load() => data ??= File.Exists(DataPath) ? JsonUtility.FromJson<Data>(File.ReadAllText(DataPath)) : new Data();

        public static Fit Of(string clip) => Load().clips.FirstOrDefault(c => c.name == clip && c.key.EndsWith("v" + Version)); // посчитанное прошлой версией не годится

        public static void Forget() => data = null;

        /// <summary>Какие клипы пора пересчитать.</summary>
        public static string[] Stale(IEnumerable<string> names, Func<string, string> path, string source, string heroine)
        {
            string figure = Hash(source, heroine, heroine + ".meta");
            return names.Where(n => Of(n)?.key != Key(path(n), figure)).ToArray();
        }

        private static string Key(string clip, string figure) => Hash(clip).Substring(0, 12) + figure.Substring(0, 12) + "v" + Version;

        private static string Hash(params string[] files)
        {
            using var md5 = MD5.Create();
            foreach (string f in files)
            {
                byte[] bytes = File.ReadAllBytes(f);
                md5.TransformBlock(bytes, 0, bytes.Length, null, 0);
            }
            md5.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return BitConverter.ToString(md5.Hash).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>weight(клип, кривая) — покадровые значения SwordFree или GunAir, null, если оружие из руки не выходит.</summary>
        public static void Measure(string[] names, Func<string, string> path, Func<string, AnimationClip> load, Func<string, string, float[]> weight, Func<string, float, AnimationCurve> tilt, string source, string heroine)
        {
            string figure = Hash(source, heroine, heroine + ".meta");
            var all = Load().clips.ToDictionary(c => c.name);
            using (var from = new Doll(source, false))
            using (var to = new Doll(heroine, true))
                foreach (string name in names)
                {
                    AnimationClip clip = load(name);
                    Fit fit = Solve(from, to, clip, weight(name, "SwordFree"), weight(name, "GunAir"), tilt(name, clip.length));
                    fit.name = name;
                    fit.key = Key(path(name), figure);
                    all[name] = fit;
                }
            data = new Data { clips = all.Values.OrderBy(c => c.name, StringComparer.Ordinal).ToArray() };
            Save();
        }

        private static void Save()
        {
            string F(float v) => Math.Round(v, 4).ToString("0.####", CultureInfo.InvariantCulture);
            string A(float[] v) => "[" + string.Join(",", v.Select(F)) + "]";
            string V(Vector3[] v) => "[" + string.Join(",", v.Select(p => $"{{\"x\":{F(p.x)},\"y\":{F(p.y)},\"z\":{F(p.z)}}}")) + "]";
            var text = new StringBuilder("{\"clips\":[\n");
            text.Append(string.Join(",\n", data.clips.Select(c =>
                $"{{\"name\":\"{c.name}\",\"key\":\"{c.key}\",\"tilt\":{A(c.tilt)},\"body\":{A(c.body)},\"left\":{A(c.left)},\"right\":{A(c.right)},\"handX\":{A(c.handX)},\"handY\":{A(c.handY)},\"handZ\":{A(c.handZ)},\"sword\":{V(c.sword)},\"gun\":{V(c.gun)}}}")));
            File.WriteAllText(DataPath, text.Append("\n]}\n").ToString());
            AssetDatabase.ImportAsset(DataPath);
        }

        // ---------------------------------------------------------------- расчёт

        /// <summary>Чем может касаться пола, кроме стоп: голени, таз с бёдрами, корпус, голова.</summary>
        private const int Parts = 4;

        private struct Pose
        {
            public float[] sole, part;           // нижние точки подошв и частей тела над полом
            public Vector3[] hip, ankle;
            public float[] length, full;         // от бедра до лодыжки сейчас и у прямой ноги
            public Vector3 sword, gun;           // где в этот миг хват
            public Vector3 blade, head, palm;    // куда смотрит клинок, середина головы, правая ладонь
        }

        private static Fit Solve(Doll from, Doll to, AnimationClip clip, float[] swordFree, float[] gunAir, AnimationCurve tilt)
        {
            int n = Mathf.Max(2, Mathf.RoundToInt(clip.length * Rate) + 1);
            var x = new Pose[n];
            var h = new Pose[n];
            from.Use(clip);
            to.Use(clip);
            bool loop = clip.isLooping;
            float At(int i) => Mathf.Min(i / Rate, clip.length - 0.0005f);
            float[] tuck = Tuck(Enumerable.Range(0, n).Select(i => to.Fold(At(i))).ToArray(), loop);
            for (int i = 0; i < n; i++)
            {
                float angle = tilt.Evaluate(At(i) / clip.length);
                x[i] = from.Look(At(i), angle, 0f);
                h[i] = to.Look(At(i), angle, tuck[i]);
            }

            var lift = new float[n];
            var sure = new float[n];
            var stand = new float[n, 2];
            var wish = new float[n, 2];
            for (int i = 0; i < n; i++)
            {
                float sum = 0f, total = 0f, most = 0f;
                for (int k = 0; k < 2; k++)
                {
                    stand[i, k] = 1f - Smooth(0.03f, 0.12f, x[i].sole[k]);
                    wish[i, k] = Floor(x[i].sole[k]) - h[i].sole[k];
                    // Прямую ногу поправка таза сгибать не должна, согнутой всё равно.
                    float w = stand[i, k] * (1f + 15f * Smooth(0.93f, 0.995f, h[i].length[k] / h[i].full[k]));
                    sum += w * wish[i, k];
                    total += w;
                    most = Mathf.Max(most, stand[i, k]);
                }
                float legs = total > 0f ? sum / total : 0f, body = 0f, lies = 0f;
                sum = total = 0f;
                for (int p = 0; p < Parts; p++)
                {
                    float touch = 1f - Smooth(0.01f, 0.05f, x[i].part[p]), w = touch * (p == 0 ? 0.5f : 1f);
                    sum += w * (Mathf.Max(x[i].part[p], -0.01f) - h[i].part[p]);
                    total += w;
                    lies = Mathf.Max(lies, touch);
                }
                if (total > 0f) body = sum / total;
                lift[i] = Mathf.Lerp(legs, body, lies);
                sure[i] = Mathf.Max(most, lies);
            }

            // Пока ничего не касается пола, поправка перетекает от одной опоры к другой.
            float[] weighed = lift.Select((v, i) => v * sure[i]).ToArray();
            float[] near = Blur(weighed, 3f, loop), nearSure = Blur(sure, 3f, loop), far = Blur(weighed, 10f, loop), farSure = Blur(sure, 10f, loop);
            for (int i = 0; i < n; i++) lift[i] = (near[i] + 0.05f * far[i]) / (nearSure[i] + 0.05f * farSure[i] + 0.002f);

            // Таз не выше, чем пускает нога, которая стоит.
            for (int i = 0; i < n; i++)
                for (int k = 0; k < 2; k++)
                {
                    Vector3 leg = h[i].ankle[k] + Vector3.up * wish[i, k] - h[i].hip[k];
                    float reach = Mathf.Max(h[i].length[k] + 0.002f, h[i].full[k] * 0.992f), across = leg.x * leg.x + leg.z * leg.z;
                    float limit = leg.y + Mathf.Sqrt(Mathf.Max(reach * reach - across, 0f));
                    // Вторая нога стоит прямая — её не подгибаем: пусть лучше вытянутый носок не достанет до пола пару сантиметров.
                    float firm = stand[i, 1 - k] * Smooth(0.95f, 0.99f, h[i].length[1 - k] / h[i].full[1 - k]);
                    if (lift[i] > limit) lift[i] = Mathf.Lerp(lift[i], limit, stand[i, k] * (1f - firm));
                }
            lift = Blur(lift, 3f, loop); // таз не должен дрожать: разницу доберут колени

            var foot = new[] { new float[n], new float[n] };
            for (int k = 0; k < 2; k++)
            {
                for (int i = 0; i < n; i++) foot[k][i] = Deep(Mathf.Lerp(lift[i], wish[i, k], stand[i, k]), i, k);
                foot[k] = Blur(foot[k], 1f, loop);
                for (int i = 0; i < n; i++) foot[k][i] = Deep(foot[k][i], i, k);
            }

            // Ниже пола стопа не уходит, даже когда нога летит.
            float Deep(float up, int i, int k) => Mathf.Max(up, Mathf.Min(Floor(x[i].sole[k]), 0f) - h[i].sole[k]);

            Vector3[] hand = Clear(x, h, swordFree, loop);
            return new Fit
            {
                tilt = tuck, body = lift, left = foot[0], right = foot[1], handX = hand.Select(v => v.x).ToArray(), handY = hand.Select(v => v.y).ToArray(), handZ = hand.Select(v => v.z).ToArray(),
                sword = Way(swordFree, i => h[i].sword - x[i].sword, n),
                gun = Way(gunAir, i => h[i].gun - x[i].gun, n),
            };
        }

        /// <summary>
        /// Манекен складывает бедро с животом до 177°, у живого тела сгиб кончается раньше. Лишнее забирает таз: подворачивается под себя заранее и держится,
        /// пока колено наверху. На бегу колени поднимаются по очереди, поэтому он там просто подвёрнут, а не качается.
        /// </summary>
        private static float[] Tuck(float[] fold, bool loop)
        {
            const float Free = 128f, Most = 40f;
            const int Early = 7; // кадров до и после
            int n = fold.Length, cycle = Mathf.Max(n - 1, 1);
            var need = new float[n];
            for (int i = 0; i < n; i++)
                for (int d = -Early; d <= Early; d++)
                {
                    int j = loop ? ((i + d) % cycle + cycle) % cycle : Mathf.Clamp(i + d, 0, n - 1);
                    need[i] = Mathf.Max(need[i], Mathf.Min(fold[j] - Free, Most));
                }
            return Blur(need, 4f, loop);
        }

        /// <summary>
        /// Клинок рядом с головой. Голова у неё ниже, а рука короче, поэтому тот же поворот кисти ведёт лезвие ближе к затылку.
        /// Отводим кисть в ту сторону, где клинок у X Bot, пока зазор не станет таким же и ещё чуть больше: у неё волосы.
        /// </summary>
        private static Vector3[] Clear(Pose[] x, Pose[] h, float[] free, bool loop)
        {
            const float Hair = 0.02f, Near = 0.17f, Far = 0.28f, Most = 0.09f;
            int n = x.Length;
            var way = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                if (free != null && free[Mathf.RoundToInt((float)i / (n - 1) * (free.Length - 1))] > 0f) continue;
                Vector3 there = Closest(x[i]), here = Closest(h[i]);
                float gap = there.magnitude, care = 1f - Smooth(Near, Far, gap);
                if (gap < 0.01f || care <= 0f) continue;
                Vector3 grip = x[i].palm - x[i].sword;
                care *= Smooth(0.12f, 0.2f, (grip - x[i].blade * Mathf.Clamp(Vector3.Dot(grip, x[i].blade), -0.2f, 0f)).magnitude); // вторая рука на рукояти: одну кисть не уводим
                way[i] = there / gap * (Mathf.Clamp(gap + Hair - Vector3.Dot(here, there / gap), 0f, Most) * care);
            }
            float[] a = Blur(way.Select(v => v.x).ToArray(), 2.5f, loop), b = Blur(way.Select(v => v.y).ToArray(), 2.5f, loop), c = Blur(way.Select(v => v.z).ToArray(), 2.5f, loop);
            return Enumerable.Range(0, n).Select(i => new Vector3(a[i], b[i], c[i])).ToArray();

            // От середины головы до ближайшего места на лезвии.
            Vector3 Closest(Pose p) => p.sword + p.blade * Mathf.Clamp(Vector3.Dot(p.head - p.sword, p.blade), 0.03f, 0.98f) - p.head;
        }

        /// <summary>Куда должна прийти подошва, если у X Bot она на такой высоте. Чуть ниже пола — это погрешность клипа, глубоко — прыжок, где вверх едет корень.</summary>
        private static float Floor(float sole) => sole >= 0f ? sole : Mathf.Lerp(0f, sole, Smooth(0.03f, 0.06f, -sole));

        private static Vector3[] Way(float[] free, Func<int, Vector3> miss, int n)
        {
            var way = new Vector3[2];
            if (free == null) return way;
            bool Away(int i) => free[Mathf.Clamp(Mathf.RoundToInt((float)i / (n - 1) * (free.Length - 1)), 0, free.Length - 1)] > 0.5f;
            int first = -1, last = -1;
            for (int i = 0; i < n; i++)
            {
                if (!Away(i)) continue;
                if (first < 0) first = i;
                last = i;
            }
            if (first < 0) return way;
            if (first > 0) way[0] = way[1] = miss(first - 1);
            if (last < n - 1) way[1] = miss(last + 1);
            if (first == 0) way[0] = way[1];
            return way;
        }

        /// <summary>Сдвигает записанный путь оружия. Значения в клипе уже умножены на вес.</summary>
        public static float[] Shift(float[] values, float[] free, Vector3[] way, int axis)
        {
            int first = Array.FindIndex(free, f => f > 0.5f), last = Array.FindLastIndex(free, f => f > 0.5f);
            if (first < 0 || free.Length != values.Length) return values;
            return values.Select((v, i) => v + free[i] * Vector3.Lerp(way[0], way[1], last > first ? (float)(i - first) / (last - first) : 0f)[axis]).ToArray();
        }

        private static float Smooth(float a, float b, float v) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, v));

        private static float[] Blur(float[] v, float sigma, bool loop)
        {
            int n = v.Length, wide = Mathf.CeilToInt(sigma * 3f), cycle = Mathf.Max(n - 1, 1); // у петли последний кадр равен первому
            var made = new float[n];
            for (int i = 0; i < n; i++)
            {
                float sum = 0f, total = 0f;
                for (int d = -wide; d <= wide; d++)
                {
                    int j = loop ? ((i + d) % cycle + cycle) % cycle : Mathf.Clamp(i + d, 0, n - 1);
                    float w = Mathf.Exp(-0.5f * d * d / (sigma * sigma));
                    sum += v[j] * w;
                    total += w;
                }
                made[i] = sum / total;
            }
            return made;
        }

        // ---------------------------------------------------------------- куклы

        /// <summary>Невидимая модель, на которой проигрывается клип.</summary>
        private sealed class Doll : IDisposable
        {
            private readonly GameObject body;
            private readonly Animator animator;
            private readonly Transform[] hip, knee, ankle;
            private readonly HeroFigure figure;
            private readonly bool hers;
            private readonly Transform swordHand, gunHand;
            private readonly Vector3 swordAt, gunAt, crown;
            private readonly Quaternion swordTurn;
            private readonly Transform head, palm;
            private readonly SkinnedMeshRenderer[] skins;
            private readonly int[][] kinds;
            private readonly Mesh baked;
            private readonly List<Vector3> points = new List<Vector3>();
            private PlayableGraph graph;
            private AnimationPlayableOutput output;
            private AnimationClipPlayable playable;

            public Doll(string path, bool heroine)
            {
                body = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                body.hideFlags = HideFlags.HideAndDontSave;
                body.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                animator = body.GetComponent<Animator>();
                animator.runtimeAnimatorController = null;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                figure = new HeroFigure(animator);
                hers = heroine;
                hip = Pair(HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg);
                knee = Pair(HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg);
                ankle = Pair(HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot);
                (swordHand, swordAt, swordTurn) = PlayerSetup.Grip(animator, true);
                (gunHand, gunAt, _) = PlayerSetup.Grip(animator, false);
                head = animator.GetBoneTransform(HumanBodyBones.Head);
                crown = head.InverseTransformPoint(head.position + Vector3.up * 0.1f);
                palm = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                skins = body.GetComponentsInChildren<SkinnedMeshRenderer>();
                kinds = skins.Select(Kinds).ToArray();
                baked = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                graph = PlayableGraph.Create("PlayerFitting");
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                output = AnimationPlayableOutput.Create(graph, "a", animator);
            }

            private Transform[] Pair(HumanBodyBones a, HumanBodyBones b) => new[] { animator.GetBoneTransform(a), animator.GetBoneTransform(b) };

            /// <summary>К чему относится вершина: 0 и 1 стопы, 2 голени, 3 таз с бёдрами, 4 корпус, 5 голова, −1 руки и волосы.</summary>
            private int[] Kinds(SkinnedMeshRenderer skin)
            {
                var roots = new (HumanBodyBones bone, int kind)[]
                {
                    (HumanBodyBones.LeftFoot, 0), (HumanBodyBones.RightFoot, 1), (HumanBodyBones.LeftLowerLeg, 2), (HumanBodyBones.RightLowerLeg, 2),
                    (HumanBodyBones.LeftUpperArm, -1), (HumanBodyBones.RightUpperArm, -1), (HumanBodyBones.Head, 5), (HumanBodyBones.Spine, 4), (HumanBodyBones.Hips, 3),
                }.Select(r => (at: animator.GetBoneTransform(r.bone), r.kind)).ToArray(); // порядок важен: ищем ближайшую кость из списка вверх по скелету
                Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
                int[] bones = skin.bones.Select(b =>
                {
                    if (b != head && b.IsChildOf(head)) return -1; // волосы и глаза
                    for (Transform t = b; t != null; t = t.parent)
                        foreach (var r in roots) if (r.at == t) return r.kind;
                    return -1;
                }).ToArray();
                return skin.sharedMesh.boneWeights.Select(w => bones[w.boneIndex0]).ToArray();
            }

            public void Use(AnimationClip clip)
            {
                if (playable.IsValid()) playable.Destroy();
                playable = AnimationClipPlayable.Create(graph, clip);
                playable.SetApplyFootIK(false);
                output.SetSourcePlayable(playable);
            }

            private void Play(float time)
            {
                playable.SetTime(time);
                playable.SetTime(time);
                graph.Evaluate();
                body.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            }

            /// <summary>Насколько бедро подтянуто к животу в самом клипе.</summary>
            public float Fold(float time)
            {
                Play(time);
                return figure.Fold();
            }

            /// <summary>X Bot как в клипе, героиня уже с подвёрнутым тазом и на каблуках.</summary>
            public Pose Look(float time, float tilt, float tuck)
            {
                Play(time);
                if (hers)
                {
                    figure.Tuck(tuck);
                    figure.Heels();
                    figure.Creases();
                }

                var low = Enumerable.Repeat(9f, 6).ToArray();
                for (int s = 0; s < skins.Length; s++)
                {
                    skins[s].BakeMesh(baked, true);
                    baked.GetVertices(points);
                    Matrix4x4 m = skins[s].transform.localToWorldMatrix;
                    for (int i = 0; i < points.Count; i++)
                    {
                        int kind = kinds[s][i];
                        if (kind < 0) continue;
                        float y = m.m10 * points[i].x + m.m11 * points[i].y + m.m12 * points[i].z + m.m13;
                        if (y < low[kind]) low[kind] = y;
                    }
                }
                var pose = new Pose
                {
                    sole = new[] { low[0], low[1] }, part = new[] { low[2], low[3], low[4], low[5] },
                    hip = hip.Select(b => b.position).ToArray(), ankle = ankle.Select(b => b.position).ToArray(), length = new float[2], full = new float[2],
                    sword = swordHand.TransformPoint(swordAt), gun = gunHand.TransformPoint(gunAt),
                    blade = swordHand.rotation * swordTurn * Quaternion.AngleAxis(tilt, Vector3.right) * Vector3.forward,
                    head = head.TransformPoint(crown), palm = palm.position,
                };
                for (int k = 0; k < 2; k++)
                {
                    pose.length[k] = Vector3.Distance(hip[k].position, ankle[k].position);
                    pose.full[k] = Vector3.Distance(hip[k].position, knee[k].position) + Vector3.Distance(knee[k].position, ankle[k].position);
                }
                return pose;
            }

            public void Dispose()
            {
                graph.Destroy();
                UnityEngine.Object.DestroyImmediate(baked);
                UnityEngine.Object.DestroyImmediate(body);
            }
        }
    }
}
