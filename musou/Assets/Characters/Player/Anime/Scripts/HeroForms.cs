using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Musou
{
    /// <summary>
    /// Skin forms baked from the models in the editor: smoothed normals for the outline, calm normals for face and hair, crown direction, position by height.
    /// The models stay untouched. Resources/HeroForms.asset is written by HeroAnimeBaker, automatically whenever a model changes. Do not edit by hand.
    /// </summary>
    public sealed class HeroForms : ScriptableObject
    {
        public enum Kind { Body, Face, Hair, Thing }

        [Serializable]
        public sealed class Entry
        {
            public Mesh mesh;
            public Texture2D map;
            public int count;  // vertex count
            public Kind kind;
            public string stamp; // hash of the model it was baked from
        }

        public const string ShaderName = "Musou/Hero Anime";

        public List<Entry> entries = new List<Entry>();

        private static readonly int MapId = Shader.PropertyToID("_FormMap"), InfoId = Shader.PropertyToID("_FormInfo");
        private static readonly List<Material> slots = new List<Material>();
        private static HeroForms book;
        private static MaterialPropertyBlock block;

        public static HeroForms Book => book != null ? book : book = Resources.Load<HeroForms>("HeroForms");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Begin()
        {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
        }

        private static void Loaded(Scene scene, LoadSceneMode mode)
        {
            foreach (GameObject root in scene.GetRootGameObjects()) Dress(root);
        }

        /// <summary>Gives the baked form to every renderer under this object that uses the anime shader. Call it for a skin spawned at runtime; the ones placed in a scene are found automatically.</summary>
        public static void Dress(GameObject root)
        {
            foreach (SkinnedMeshRenderer skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) Dress(skin, skin.sharedMesh);
            foreach (MeshFilter thing in root.GetComponentsInChildren<MeshFilter>(true))
                if (thing.TryGetComponent(out MeshRenderer part)) Dress(part, thing.sharedMesh);
        }

        public static bool Wears(Renderer part)
        {
            part.GetSharedMaterials(slots);
            foreach (Material material in slots)
                if (material != null && material.shader != null && material.shader.name == ShaderName) return true;
            return false;
        }

        private static void Dress(Renderer part, Mesh mesh)
        {
            if (mesh == null || !Wears(part) || Book == null) return;
            Entry found = Book.entries.Find(e => e.mesh == mesh);
            if (found == null || found.map == null || found.count != mesh.vertexCount) return;
            block ??= new MaterialPropertyBlock();
            part.GetPropertyBlock(block);
            block.SetTexture(MapId, found.map);
            block.SetVector(InfoId, new Vector4(found.count, found.kind == Kind.Thing ? 1f : 0f));
            part.SetPropertyBlock(block);
        }
    }
}
