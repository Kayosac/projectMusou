using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>
    /// Вешает на готовые префабы то, чего в них ещё нет: PlayerCombat, полёт катаны, след клинка, линии порезов и пуль, наклон в поворотах, перекат, кегли, стопы по земле, взгляд, прицел, материальность со здоровьем, заряды ПКМ, уровни с усилениями, роботов, падение со смертью и прозрачность на игрока, EnemyBody на врага. Уже стоящие компоненты и их цифры не трогает.
    /// Один раз запускается сам (пока рядом лежит setup.pending.txt), дальше только из меню Musou/Combat.
    /// </summary>
    public static class CombatSetup
    {
        private const string PlayerPath = "Assets/Characters/Player/Player.prefab";
        private const string EnemyPath = "Assets/Characters/Enemy/Enemy.prefab";
        private const string TimingsPath = "Assets/Characters/Player/Animations/Combat.json";
        private const string TrailPath = "Assets/Characters/Player/Weapons/Weapon_Trail.mat";
        private const string LinesPath = "Assets/Characters/Player/Weapons/Weapon_Lines.mat";
        private const string FadePath = "Assets/VFX/Fade/Shaders/FadeLit.shader";
        private const string PendingPath = "Assets/Combat/Editor/setup.pending.txt";
        private const string LogPath = "Logs/CombatSetup.log";

        [InitializeOnLoadMethod]
        private static void RunOnce()
        {
            if (File.Exists(PendingPath)) EditorApplication.update += WaitAndRun;
        }

        private static void WaitAndRun()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorApplication.update -= WaitAndRun;
            if (!File.Exists(PendingPath)) return;
            AssetDatabase.DeleteAsset(PendingPath);
            Install();
        }

        [MenuItem("Musou/Combat/Повесить бой на префабы")]
        private static void Install()
        {
            var report = new StringBuilder();
            try
            {
                var timings = AssetDatabase.LoadAssetAtPath<TextAsset>(TimingsPath);
                if (timings == null) throw new FileNotFoundException("Нет таймингов", TimingsPath);
                report.AppendLine("player: " + Add<PlayerCombat>(PlayerPath, combat => combat.FindProperty("timings").objectReferenceValue = timings));
                Material trail = Unlit(TrailPath, new Color(1f, 0.42f, 0.46f)), white = Unlit(LinesPath, Color.white);
                report.AppendLine("flight: " + Add<KatanaFlight>(PlayerPath, null));
                report.AppendLine("lines: " + Add<StrikeLines>(PlayerPath, view => view.FindProperty("material").objectReferenceValue = white));
                report.AppendLine("trail: " + Add<SwordTrail>(PlayerPath, view => view.FindProperty("material").objectReferenceValue = trail));
                report.AppendLine("lean: " + Add<PlayerLean>(PlayerPath, null));
                report.AppendLine("feet: " + Add<PlayerFeet>(PlayerPath, null));
                report.AppendLine("gaze: " + Add<PlayerGaze>(PlayerPath, null));
                report.AppendLine("dash: " + Add<PlayerDash>(PlayerPath, null));
                report.AppendLine("ram: " + Add<PlayerRam>(PlayerPath, null));
                report.AppendLine("aim: " + Add<PlayerAim>(PlayerPath, null));
                report.AppendLine("vitals: " + Add<PlayerVitals>(PlayerPath, null));
                report.AppendLine("charges: " + Add<PlayerCharges>(PlayerPath, null));
                report.AppendLine("effects: " + Add<PlayerEffects>(PlayerPath, null));
                report.AppendLine("upgrades: " + Add<PlayerUpgrades>(PlayerPath, null));
                report.AppendLine("perks: " + Add<PlayerPerks>(PlayerPath, null));
                report.AppendLine("robots: " + Add<PlayerRobots>(PlayerPath, null));
                report.AppendLine("reel: " + Add<PlayerReel>(PlayerPath, null));
                var fade = AssetDatabase.LoadAssetAtPath<Shader>(FadePath);
                report.AppendLine("fade: " + Add<PlayerFade>(PlayerPath, view => view.FindProperty("shader").objectReferenceValue = fade) + (fade == null ? ", нет шейдера" : ""));
                report.AppendLine("enemy: " + Add<EnemyBody>(EnemyPath, null));
                report.AppendLine("cuts: " + AddStrikes());
                AssetDatabase.SaveAssets();
                report.AppendLine("OK");
                Debug.Log("[Combat] Готово");
            }
            catch (Exception e)
            {
                report.AppendLine("FAILED " + e);
                Debug.LogException(e);
            }
            finally
            {
                Directory.CreateDirectory("Logs");
                File.WriteAllText(LogPath, report.ToString());
            }
        }

        /// <summary>Дописывает в готовый EnemyCuts.asset удары, которые есть в коде, а в нём ещё нет. Остальное не трогает.</summary>
        private static string AddStrikes()
        {
            var cuts = Resources.Load<EnemyCuts>("EnemyCuts");
            if (cuts == null) return "нет файла";
            var fresh = ScriptableObject.CreateInstance<EnemyCuts>();
            EnemyCuts.Strike[] missing = Array.FindAll(fresh.strikes, s => !Array.Exists(cuts.strikes, had => had.name == s.name));
            UnityEngine.Object.DestroyImmediate(fresh);
            if (missing.Length == 0) return "всё на месте";
            int count = cuts.strikes.Length;
            Array.Resize(ref cuts.strikes, count + missing.Length);
            missing.CopyTo(cuts.strikes, count);
            EditorUtility.SetDirty(cuts);
            return "добавлено " + string.Join(", ", Array.ConvertAll(missing, s => s.name));
        }

        private static Material Unlit(string path, Color color)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Musou/HD Unlit")) { name = Path.GetFileNameWithoutExtension(path) };
            material.SetColor("_UnlitColor", color);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static string Add<T>(string path, Action<SerializedObject> setup) where T : Component
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (contents.GetComponent<T>() != null) return "kept";
                var component = new SerializedObject(contents.AddComponent<T>());
                if (setup != null) setup(component);
                component.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(contents, path);
                return "added";
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }
    }
}
