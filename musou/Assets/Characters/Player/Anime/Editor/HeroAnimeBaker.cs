using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>
    /// Bakes the form of every model that uses the Musou/Hero Anime shader into Resources/HeroForms.asset. Does not touch the models or their import.
    /// Runs automatically when such a model changes. By hand: Musou → Player → Bake Skin Forms.
    /// </summary>
    internal sealed class HeroAnimeBaker : AssetPostprocessor
    {
        private const string BookPath = "Assets/Characters/Player/Anime/Resources/HeroForms.asset";
        private const int Wide = 512; // same number in HeroAnime.hlsl
        private const string Version = "1";

        private static bool waits;

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] from)
        {
            if (waits || !imported.Any(p => IsModel(p) || p.EndsWith(".mat") && p.StartsWith("Assets/Characters/"))) return;
            waits = true;
            EditorApplication.delayCall += () =>
            {
                waits = false;
                if (!EditorApplication.isPlayingOrWillChangePlaymode) Bake(false);
            };
        }

        [InitializeOnLoadMethod]
        private static void Watch()
        {
            EditorApplication.hierarchyChanged += Later;
            EditorApplication.delayCall += Later;
        }

        private static bool asked;

        private static void Later()
        {
            if (asked || Application.isPlaying) return;
            asked = true;
            EditorApplication.delayCall += () =>
            {
                asked = false;
                if (!Application.isPlaying) DressAll();
            };
        }

        /// <summary>In the editor, characters standing in open scenes get their form too. Nothing is written to the scene.</summary>
        private static void DressAll()
        {
            foreach (SkinnedMeshRenderer skin in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>())
                if (HeroForms.Wears(skin)) HeroForms.Dress(skin.gameObject);
            foreach (MeshRenderer part in UnityEngine.Object.FindObjectsByType<MeshRenderer>())
                if (HeroForms.Wears(part)) HeroForms.Dress(part.gameObject);
        }

        private static bool IsModel(string path) => path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) && path.StartsWith("Assets/") && !path.Contains("/Animations/");

        [MenuItem("Musou/Player/Bake Skin Forms")]
        private static void Force() => Bake(true);

        internal static void Bake(bool force)
        {
            var book = AssetDatabase.LoadAssetAtPath<HeroForms>(BookPath);
            var kept = new List<HeroForms.Entry>();
            int fresh = 0;
            foreach (string path in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Characters" }).Select(AssetDatabase.GUIDToAssetPath).Where(IsModel).Distinct())
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model == null) continue;
                string stamp = null;
                foreach (Renderer part in model.GetComponentsInChildren<Renderer>(true))
                {
                    if (!HeroForms.Wears(part)) continue;
                    var skin = part as SkinnedMeshRenderer;
                    Mesh mesh = skin != null ? skin.sharedMesh : part.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
                    if (mesh == null || kept.Any(e => e.mesh == mesh)) continue;
                    stamp ??= Version + Hash128.Compute(File.ReadAllBytes(path)) + Hash128.Compute(File.ReadAllBytes(path + ".meta")); // the model only: material and shader do not affect the form
                    HeroForms.Entry old = book != null ? book.entries.Find(e => e.mesh == mesh) : null;
                    if (!force && old != null && old.map != null && old.stamp == stamp && old.count == mesh.vertexCount)
                    {
                        kept.Add(old);
                        continue;
                    }
                    if (book == null)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(BookPath));
                        book = ScriptableObject.CreateInstance<HeroForms>();
                        AssetDatabase.CreateAsset(book, BookPath);
                    }
                    HeroForms.Kind kind = KindOf(part, mesh);
                    Texture2D map = Read(model.transform, part, mesh, kind);
                    if (old != null && old.map != null) UnityEngine.Object.DestroyImmediate(old.map, true);
                    AssetDatabase.AddObjectToAsset(map, book);
                    kept.Add(new HeroForms.Entry { mesh = mesh, map = map, count = mesh.vertexCount, kind = kind, stamp = stamp });
                    fresh++;
                }
            }
            if (book == null || fresh == 0 && kept.Count == book.entries.Count) return;
            foreach (HeroForms.Entry gone in book.entries.Where(e => !kept.Contains(e) && e.map != null && kept.All(k => k.map != e.map)).ToArray()) UnityEngine.Object.DestroyImmediate(gone.map, true);
            book.entries = kept;
            EditorUtility.SetDirty(book);
            AssetDatabase.SaveAssetIfDirty(book);
            DressAll();
            Debug.Log("[HeroAnime] Skin forms baked: " + string.Join(", ", kept.Select(e => $"{e.mesh.name} {e.kind} {e.count}")));
        }

        private static HeroForms.Kind KindOf(Renderer part, Mesh mesh)
        {
            if (!(part is SkinnedMeshRenderer)) return HeroForms.Kind.Thing;
            string name = (part.name + " " + mesh.name).ToLowerInvariant();
            if (name.Contains("hair") || name.Contains("волос")) return HeroForms.Kind.Hair;
            if (name.Contains("face") || name.Contains("лицо") || mesh.blendShapeCount > 5) return HeroForms.Kind.Face;
            return HeroForms.Kind.Body;
        }

        /// <summary>Three texels per vertex: smoothed normal and outline weight; calm normal and position by height; crown direction and surface type.</summary>
        private static Texture2D Read(Transform root, Renderer part, Mesh mesh, HeroForms.Kind kind)
        {
            using Mesh.MeshDataArray all = MeshUtility.AcquireReadOnlyMeshData(mesh);
            Mesh.MeshData data = all[0];
            int count = data.vertexCount;
            using var at = new NativeArray<Vector3>(count, Allocator.Temp);
            using var normal = new NativeArray<Vector3>(count, Allocator.Temp);
            using var tangent = new NativeArray<Vector4>(count, Allocator.Temp);
            data.GetVertices(at);
            data.GetNormals(normal);
            bool skinned = kind != HeroForms.Kind.Thing;
            if (skinned)
            {
                if (!data.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent)) Debug.LogWarning($"[HeroAnime] '{mesh.name}' has no tangents, the outline and the face will look rougher. Turn on Tangents in the model import settings");
                else data.GetTangents(tangent);
            }

            // From mesh axes to model axes: y up, z forward. Skinned meshes go through the head bone, the mesh itself may lie on its side.
            Matrix4x4 place = root.worldToLocalMatrix * part.transform.localToWorldMatrix;
            Vector3 head = Vector3.zero;
            float tallest = 1.75f;
            if (part is SkinnedMeshRenderer skin)
            {
                var animator = root.GetComponentInChildren<Animator>();
                Transform bone = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
                int of = bone != null ? Array.IndexOf(skin.bones, bone) : -1;
                if (of < 0) of = Array.FindIndex(skin.bones, b => b != null && b.name.EndsWith("Head", StringComparison.OrdinalIgnoreCase));
                Transform hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
                int by = of >= 0 ? of : hips != null ? Array.IndexOf(skin.bones, hips) : -1;
                if (by >= 0) place = root.worldToLocalMatrix * skin.bones[by].localToWorldMatrix * mesh.bindposes[by];
                if (bone == null && of >= 0) bone = skin.bones[of];
                if (bone != null)
                {
                    head = root.InverseTransformPoint(bone.position);
                    tallest = head.y / 0.862f; // the head bone sits at this fraction of the height
                }
            }
            // Smoothed normal: shared by all vertices at the same spot, otherwise the outline breaks on hard edges.
            var sums = new Dictionary<Vector3Int, Vector3>();
            var keys = new Vector3Int[count];
            for (int i = 0; i < count; i++) keys[i] = Vector3Int.RoundToInt(place.MultiplyPoint3x4(at[i]) * 50000f); // closer than 0.02 mm counts as the same spot
            for (int s = 0; s < data.subMeshCount; s++)
            {
                if (data.GetSubMesh(s).topology != MeshTopology.Triangles) continue;
                using var index = new NativeArray<int>(data.GetSubMesh(s).indexCount, Allocator.Temp);
                data.GetIndices(index, s);
                for (int t = 0; t < index.Length; t += 3)
                    for (int c = 0; c < 3; c++)
                    {
                        int a = index[t + c], b = index[t + (c + 1) % 3], d = index[t + (c + 2) % 3];
                        sums.TryGetValue(keys[a], out Vector3 sum);
                        sums[keys[a]] = sum + normal[a].normalized * (Vector3.Angle(at[b] - at[a], at[d] - at[a]) * Mathf.Deg2Rad);
                    }
            }

            Matrix4x4 back = place.inverse;
            Vector3 crown = back.MultiplyVector(Vector3.up).normalized, middle = head + Vector3.up * (0.0525f * tallest);

            int cells = count * 3;
            var map = new Texture2D(Wide, (cells + Wide - 1) / Wide, TextureFormat.RGBAHalf, false, true) { name = mesh.name + " Form", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[Wide * map.height];
            for (int i = 0; i < count; i++)
            {
                Vector3 n = normal[i].normalized, soft = sums.TryGetValue(keys[i], out Vector3 sum) && sum.magnitude > 0.3f ? sum.normalized : n, calm = soft;
                Vector3 model = place.MultiplyPoint3x4(at[i]);
                float tall = skinned ? Mathf.Clamp01(model.y / tallest) : 0.6f;
                if (kind == HeroForms.Kind.Face || kind == HeroForms.Kind.Hair)
                {
                    // The head is treated as a near-sphere: one clean shadow edge, no dirt around the nose and lips. The neck keeps its own normals.
                    Vector3 ball = model - middle;
                    ball = new Vector3(ball.x, ball.y / (kind == HeroForms.Kind.Face ? 1.25f : 1f), ball.z / 1.1f).normalized;
                    float up = kind == HeroForms.Kind.Face ? Mathf.InverseLerp(head.y - 0.022f * tallest, head.y + 0.007f * tallest, model.y) : 1f;
                    calm = Vector3.Slerp(soft, back.MultiplyVector(ball).normalized, up);
                }
                int cell = i * 3;
                pixels[cell] = Pack(soft, 1f);
                pixels[cell + 1] = Pack(calm, tall);
                pixels[cell + 2] = Pack(crown, (float)kind);

                Color Pack(Vector3 v, float w)
                {
                    if (!skinned) return new Color(v.x, v.y, v.z, w);
                    Vector3 t = ((Vector3)tangent[i]).normalized, side = Vector3.Cross(n, t) * (tangent[i].w < 0f ? -1f : 1f);
                    return new Color(Vector3.Dot(v, t), Vector3.Dot(v, side), Vector3.Dot(v, n), w);
                }
            }
            map.SetPixels(pixels);
            map.Apply(false, true);
            return map;
        }

        /// <summary>Switches the materials of the selected skin to the anime shader. Textures, color, roughness and normal map are kept.</summary>
        [MenuItem("Musou/Player/Apply Anime Shader to Selected Skin")]
        private static void Wear()
        {
            var changed = new HashSet<Material>();
            foreach (GameObject one in Selection.gameObjects)
                foreach (Renderer part in one.GetComponentsInChildren<Renderer>(true))
                    foreach (Material material in part.sharedMaterials)
                        if (material != null && Put(material)) changed.Add(material);
            foreach (Material material in Selection.GetFiltered<Material>(SelectionMode.Assets))
                if (Put(material)) changed.Add(material);
            AssetDatabase.SaveAssets();
            Bake(false);
            Debug.Log("[HeroAnime] Switched to the anime shader: " + (changed.Count == 0 ? "nothing new" : string.Join(", ", changed.Select(m => m.name))));
        }

        internal static bool Put(Material material)
        {
            if (material.shader == null || material.shader.name != "Musou/HD Lit" && material.shader.name != "Musou/Fade Lit") return false;
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Characters/Player/Anime/HeroAnime.shader");
            if (shader == null) return false;
            int queue = material.renderQueue;
            material.shader = shader;
            material.renderQueue = queue;
            Keys(material);
            material.SetShaderPassEnabled("MotionVectors", true);
            EditorUtility.SetDirty(material);
            return true;
        }

        internal static void Keys(Material material)
        {
            Key("_NORMALMAP", material.GetTexture("_NormalMap") != null);
            Key("_MASKMAP", material.GetTexture("_MaskMap") != null);
            Key("_ALPHATEST_ON", material.GetFloat("_AlphaCutoffEnable") > 0.5f);

            void Key(string word, bool on)
            {
                if (on) material.EnableKeyword(word);
                else material.DisableKeyword(word);
            }
        }
    }
}
