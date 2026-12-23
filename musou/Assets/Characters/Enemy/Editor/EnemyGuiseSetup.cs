using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Musou.EditorTools
{
    /// <summary>
    /// Делает из моделей в папке Guises облики обычного врага. Рядом с Имя.fbx должна лежать текстура с тем же именем.
    /// Для каждой модели: импорт с Humanoid-скелетом, материал, префаб (вариант Enemy.prefab с этой моделью) и строка в EnemyGuises.asset.
    /// Готовые префабы и доли не трогает, материал на любом шейдере HDRP переодевает в шейдер врагов. Толпу после этого перепекает EnemyCrowdBaker, сам.
    /// Один раз запускается сам (пока рядом лежит guises.pending.txt), дальше только из меню Musou/Enemy.
    /// </summary>
    public static class EnemyGuiseSetup
    {
        internal const string PendingPath = "Assets/Characters/Enemy/Editor/guises.pending.txt";
        private const string LogPath = "Logs/EnemyGuises.log";

        private static readonly StringBuilder Report = new StringBuilder();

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
            Build();
        }

        [MenuItem("Musou/Enemy/Собрать облики из папки Guises")]
        private static void Build()
        {
            Report.Clear();
            try
            {
                Book();
                EnemyGuises list = EnemyCrowdBaker.OpenList();
                bool bare = list.guises.Length == 1; // пока только серая заготовка: с настоящими моделями в толпе ей делать нечего
                foreach (string path in Directory.GetFiles(EnemyCrowdBaker.GuisesDir, "*.fbx").Select(p => p.Replace('\\', '/')).OrderBy(p => p))
                {
                    string name = Path.GetFileNameWithoutExtension(path);
                    Avatar avatar = Import(path, Cloth(name));
                    GameObject prefab = Variant(name, path);
                    if (list.guises.All(g => g.prefab != prefab)) list.guises = list.guises.Append(new EnemyGuises.Guise { prefab = prefab, share = 1f }).ToArray();
                    Log(name + ": avatar " + avatar.name + ", prefab " + AssetDatabase.GetAssetPath(prefab));
                }
                if (bare && list.guises.Length > 1) list.guises[0].share = 0f;
                EditorUtility.SetDirty(list);
                AssetDatabase.SaveAssets();
                Log("OK, " + string.Join(", ", list.guises.Select(g => (g.prefab != null ? g.prefab.name : "-") + " " + g.share)));
            }
            catch (Exception e)
            {
                Log("FAILED " + e);
                Debug.LogException(e);
            }
            finally
            {
                Directory.CreateDirectory("Logs");
                File.WriteAllText(LogPath, Report.ToString());
            }
        }

        private static void Log(string line) => Report.AppendLine(line);

        /// <summary>Файл с ручками вида. Создаётся один раз, дальше его крутят руками.</summary>
        private static void Book()
        {
            const string path = "Assets/Characters/Enemy/Resources/EnemyFlesh.asset";
            if (AssetDatabase.LoadAssetAtPath<EnemyFlesh>(path) == null) AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<EnemyFlesh>(), path);
        }

        /// <summary>Материал на шейдере врагов: в нём только текстура, все ручки вида общие, в Resources/EnemyFlesh.asset.</summary>
        private static Material Cloth(string name)
        {
            string path = EnemyCrowdBaker.GuisesDir + "/" + name + ".mat";
            var ready = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (ready != null && !ready.shader.name.StartsWith("HDRP/")) return ready;
            string picture = new[] { ".jpg", ".png", ".tga" }.Select(e => EnemyCrowdBaker.GuisesDir + "/" + name + e).FirstOrDefault(File.Exists);
            if (picture == null) throw new FileNotFoundException("Рядом с моделью нет текстуры", EnemyCrowdBaker.GuisesDir + "/" + name + ".jpg");
            var importer = (TextureImporter)AssetImporter.GetAtPath(picture);
            if (ready == null && (importer.textureCompression != TextureImporterCompression.CompressedHQ || importer.maxTextureSize != 1024)) // текстуры автора крутит сам автор
            {
                importer.maxTextureSize = 1024;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
            Shader shader = Shader.Find("Musou/Enemy Flesh");
            if (shader == null) throw new InvalidOperationException("Нет шейдера Musou/Enemy Flesh");
            var cloth = new Material(shader) { name = name, enableInstancing = true };
            cloth.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(picture));
            cloth.SetShaderPassEnabled("MotionVectors", false); // как у материалов HDRP: скиненым этот проход Unity включает сама, остальным он не нужен
            if (ready != null)
            {
                // Тот же файл, иначе с префабов слетят ссылки. Всё, что осталось от Lit, стирается.
                EditorUtility.CopySerialized(cloth, ready);
                UnityEngine.Object.DestroyImmediate(cloth);
                EditorUtility.SetDirty(ready);
                return ready;
            }
            AssetDatabase.CreateAsset(cloth, path);
            return cloth;
        }

        private static Avatar Import(string path, Material cloth)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            // Имя материала внутри FBX знать не нужно: у таких моделей он один.
            AssetImporter.SourceAssetIdentifier[] inside = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(m => new AssetImporter.SourceAssetIdentifier(m)).ToArray();
            bool dressed = importer.GetExternalObjectMap().Values.Contains(cloth);
            if (importer.animationType != ModelImporterAnimationType.Human || !importer.bakeAxisConversion || !dressed)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.bakeAxisConversion = true;
                importer.importAnimation = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.importBlendShapes = false;
                importer.importNormals = ModelImporterNormals.Import;
                importer.importTangents = ModelImporterTangents.None; // карт нормалей нет
                foreach (AssetImporter.SourceAssetIdentifier one in inside) importer.AddRemap(one, cloth);
                importer.SaveAndReimport();
            }
            Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isValid || !avatar.isHuman) throw new InvalidOperationException("Unity не собрал Humanoid-аватар для " + path);
            return avatar;
        }

        /// <summary>Тот же Enemy.prefab, только модель другая. Поэтому всё, что меняют в Enemy.prefab, доходит и до обликов.</summary>
        private static GameObject Variant(string name, string model)
        {
            string path = EnemyCrowdBaker.GuisesDir + "/Enemy_" + name + ".prefab";
            var ready = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (ready != null) return ready;
            Scene bench = EditorSceneManager.NewPreviewScene(); // не в открытой сцене, иначе она станет изменённой
            try
            {
                var root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(EnemyCrowdBaker.PrefabPath), bench);
                root.name = "Enemy_" + name;
                Animator old = root.GetComponentInChildren<Animator>();
                RuntimeAnimatorController controller = old.runtimeAnimatorController;
                string place = old.name;
                UnityEngine.Object.DestroyImmediate(old.gameObject);
                var body = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(model), root.transform);
                body.name = place;
                Animator animator = body.TryGetComponent(out Animator own) ? own : body.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(bench);
            }
        }
    }
}
