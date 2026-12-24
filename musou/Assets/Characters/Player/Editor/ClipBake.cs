using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Musou.EditorTools
{
    /// <summary>Временная: пишет покадрово, как героиня стоит в каждом клипе. Удалится сама.</summary>
    public static class ClipBake
    {
        private const string Dir = "Logs/Bake", Real = "Assets/Characters/Player/Animations/", Test = "Assets/Characters/Player/Editor/BakeTest/";
        private static readonly string[] Aloft = { "Jump_Air", "Jump_Flip", "Air_1", "Air_2", "Air_3", "Air_Rain", "Air_Nail", "Air_Nail_Fall", "Air_Aim_In", "Air_Aim", "Air_Aim_Shot" };

        /// <summary>Когда она отрывается от земли: дальше подошвы на пол никто не ставит.</summary>
        private static float Leap(string name) => name switch { "Jump_Start" => 0.2f, "Air_Launch" => 0.188f, "Air_Launch_Run" => 0.16f, "Gun_1_Jump" => 0.09f, "Draft_Jump" => 0.11f, _ => Aloft.Contains(name) ? -9f : 99f };

        private static void Before() => Dump("before", true, Real);
        private static void After() => Dump("after", false, Real);

        /// <summary>Проба: несколько новых клипов с её аватаром, проекта не касается.</summary>
        private static void Try()
        {
            Avatar avatar = AssetDatabase.LoadAllAssetsAtPath("Assets/Characters/RedJacket/RedJacket.fbx").OfType<Avatar>().First();
            foreach (string path in Directory.GetFiles(Test, "*.fbx"))
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                importer.bakeAxisConversion = false;
                importer.preserveHierarchy = true;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importAnimation = true;
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                importer.sourceAvatar = avatar;
                importer.animationCompression = ModelImporterAnimationCompression.Optimal;
                importer.animationRotationError = 0.1f;
                importer.animationPositionError = 0.1f;
                importer.SaveAndReimport();
                ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
                ModelImporterClipAnimation clip = clips[0];
                clip.loopTime = path.Contains("Run") || path.Contains("Idle") || path.Contains("Aim.");
                clip.lockRootRotation = clip.lockRootHeightY = clip.lockRootPositionXZ = clip.keepOriginalOrientation = clip.keepOriginalPositionY = clip.keepOriginalPositionXZ = true;
                importer.clipAnimations = clips;
                importer.SaveAndReimport();
            }
            Dump("try", false, Test);
        }

        private static void DropTest() => AssetDatabase.DeleteAsset(Test.TrimEnd('/'));

        private static void Dump(string file, bool fit, string Clips)
        {
            Directory.CreateDirectory(Dir);
            var body = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/RedJacket/RedJacket.fbx"));
            body.hideFlags = HideFlags.HideAndDontSave;
            body.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var animator = body.GetComponent<Animator>();
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Transform[] bones = hips.GetComponentsInChildren<Transform>().Where(t => !t.name.StartsWith("Hair")).ToArray();
            var figure = new HeroFigure(animator);
            PlayableGraph graph = PlayableGraph.Create("Bake");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "a", animator);
            string[] names = Directory.GetFiles(Clips, "Player_*.fbx").Select(p => Path.GetFileNameWithoutExtension(p).Substring(7)).OrderBy(n => n, System.StringComparer.Ordinal).ToArray();
            using (var o = new BinaryWriter(File.Create(Dir + "/" + file + ".bin")))
            {
                o.Write(bones.Length);
                foreach (Transform b in bones) o.Write(b.name + "|" + b.parent.name);
                foreach (Transform b in bones) { Put(o, b.localPosition); Put(o, b.localRotation); }
                o.Write(names.Length);
                foreach (string name in names)
                {
                    AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(Clips + "Player_" + name + ".fbx").OfType<AnimationClip>().First(c => !c.name.StartsWith("__preview"));
                    var curves = AnimationUtility.GetCurveBindings(clip).Where(b => b.type == typeof(Animator) && b.path == "" && b.propertyName.StartsWith("Fit")).ToDictionary(b => b.propertyName, b => AnimationUtility.GetEditorCurve(clip, b));
                    float F(string curve, float t) => curves.TryGetValue(curve, out AnimationCurve c) ? c.Evaluate(t) : 0f;
                    AnimationClipPlayable playable = AnimationClipPlayable.Create(graph, clip);
                    playable.SetApplyFootIK(false);
                    output.SetSourcePlayable(playable);
                    int n = Mathf.RoundToInt(clip.length * 60f) + 1;
                    o.Write(name);
                    o.Write(n);
                    o.Write(clip.length);
                    o.Write(clip.isLooping);
                    for (int i = 0; i < n; i++)
                    {
                        float t = Mathf.Min(i / 60f, clip.length - 0.0001f);
                        playable.SetTime(t);
                        playable.SetTime(t);
                        graph.Evaluate();
                        body.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                        if (fit)
                        {
                            float past = Mathf.Max(t - Leap(name), 0f) * 50f, stands = Leap(name) < 0f ? 0f : (1f + past) * Mathf.Exp(-past);
                            figure.Tuck(F("FitTilt", t));
                            figure.Heels();
                            if (stands > 0.005f) figure.Stand(Vector3.up * stands, Vector3.right, F("FitBody", t), F("FitLeft", t), F("FitRight", t));
                            var way = new Vector3(F("FitHandX", t), F("FitHandY", t), F("FitHandZ", t));
                            if (way.sqrMagnitude > 0.000001f) figure.Reach(way, Vector3.right);
                        }
                        foreach (Transform b in bones) { Put(o, b.localPosition); Put(o, b.localRotation); Put(o, b.position); Put(o, b.rotation); }
                    }
                    playable.Destroy();
                }
            }
            graph.Destroy();
            Object.DestroyImmediate(body);
            Debug.Log("[Bake] записано " + names.Length + " клипов: " + file);
        }

        private static void Put(BinaryWriter o, Vector3 v) { o.Write(v.x); o.Write(v.y); o.Write(v.z); }
        private static void Put(BinaryWriter o, Quaternion q) { o.Write(q.x); o.Write(q.y); o.Write(q.z); o.Write(q.w); }
    }
}
