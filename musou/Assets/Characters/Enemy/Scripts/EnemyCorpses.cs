using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou
{
    /// <summary>
    /// Трупы. Враг упал и замер: его поза снимается готовым мешем, а живое тело сразу возвращается толпе. Лежачему не нужны ни Animator, ни скиннинг.
    /// Исчезать они должны незаметно, так решил автор. Поэтому тело сразу гаснет, лежит пару секунд и медленно тает в своей же луже,
    /// а если его время вышло, пока на него никто не смотрит, просто пропадает.
    /// Половины разрубленных попадают сюда же, а мелкие куски EnemyPieces ведёт сам, но теми же числами.
    /// Труп можно взять (Corpse.Claim): такой не тает и не пропадает, пока не отпустят или не взорвут. Так из них делает бомбы Mines.
    /// Ставить в сцену ничего не нужно. Ручки: EnemyFlesh.asset, раздел «Трупы». Как проступает кровь: EnemyRotCore.hlsl.
    /// </summary>
    [DefaultExecutionOrder(1001)]
    public sealed class EnemyCorpses : MonoBehaviour
    {
        /// <summary>Когда растаяло на столько, над землёй уже ничего нет.</summary>
        internal const float Gone = 0.8f;
        private const int PerFrame = 4; // больше за кадр не снимаем
        private const float Fades = 1f; // за столько секунд гаснут контур и наросты
        private const float Wide = 1.3f; // лежачий целиком внутри такого радиуса, м

        /// <summary>Один меш трупа: тело, его тень или, у старых моделей, одна из частей.</summary>
        internal sealed class Part
        {
            public Transform Place;
            public MeshFilter Filter;
            public MeshRenderer Look;
            public Mesh Mesh;
            /// <summary>Свои материалы по порядку сабмешей. Создаются по мере нужды и живут вместе с местом.</summary>
            public readonly List<Material> Own = new List<Material>();
        }

        internal sealed class Corpse
        {
            public Transform Root;
            public readonly List<Part> Parts = new List<Part>();
            /// <summary>Что от него оторвёт взрыв: голова, руки и ноги, которые ещё при нём.</summary>
            public readonly List<EnemyPieces.Stub> Stubs = new List<EnemyPieces.Stub>();
            public float Age, Wait, Melted;
            /// <summary>Кто его взял. Пусто — ничей. Труп убрали, и снова пусто: значит, взявший его потерял.</summary>
            public object Claim;
            /// <summary>Раскалён, как живая бомба: те же _Shock и _Puff, что ставит живым GunFx.</summary>
            public Vector4 Shock, Puff;

            /// <summary>Чем светится взятый в этом кадре. heat — жар изнутри, white — побелел, ripe — насколько догорел и раздулся, pulse — мигание, bloat — насколько сильно пухнет.</summary>
            public void Heat(float heat, float white, float ripe, float pulse, float bloat)
            {
                Shock = new Vector4(0f, heat, white, Mathf.Floor(Age * 16f));
                Puff = new Vector4(ripe, pulse, bloat, 0f);
            }

            /// <summary>Отпустить: остыл и дальше тает как все.</summary>
            public void Calm()
            {
                Claim = null;
                Shock = Puff = Vector4.zero;
                Show(this);
            }
            /// <summary>Середина тела на земле.</summary>
            public Vector3 Middle;
            /// <summary>Насколько обгорел, когда упал: это число ставит GunFx в _Puff.w, дальше оно растёт само, и угли гаснут.</summary>
            public float Burnt;
            /// <summary>Следы ударов на нём ещё есть.</summary>
            public bool Marked;
        }

        // Видны в Profiler под этими именами.
        private static readonly ProfilerMarker LayTime = new ProfilerMarker("Musou.Corpses.Lay"), StepTime = new ProfilerMarker("Musou.Corpses.Step");
        private static readonly int RotId = Shader.PropertyToID("_Rot"), RotBloodId = Shader.PropertyToID("_RotBlood"), MapId = Shader.PropertyToID("_BaseColorMap"), ColorId = Shader.PropertyToID("_BaseColor"), PuffId = Shader.PropertyToID("_Puff"), ShockId = Shader.PropertyToID("_Shock");
        /// <summary>Насколько растаял отрубленный кусок: у них это число идёт массивом, как и личное.</summary>
        internal static readonly int PieceRotId = Shader.PropertyToID("_PieceRot");

        private static EnemyCorpses instance;
        private static Shader shader;

        private readonly List<Corpse> lying = new List<Corpse>(); // от старых к новым
        private readonly Stack<Corpse> spare = new Stack<Corpse>();
        private readonly List<SkinnedMeshRenderer> seen = new List<SkinnedMeshRenderer>();
        private readonly List<Material> worn = new List<Material>(), dress = new List<Material>();
        private readonly Plane[] frustum = new Plane[6];
        private MaterialPropertyBlock paint;
        private int laid, laidFrame = -1;

        public static int Count => instance != null ? instance.lying.Count : 0;
        /// <summary>Сколько из них сейчас взято.</summary>
        public static int Claimed => instance != null ? instance.lying.FindAll(c => c.Claim != null).Count : 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget()
        {
            instance = null;
            shader = null;
        }

        private static bool Get()
        {
            if (instance != null) return true;
            if (!Application.isPlaying || !HasShader) return false;
            instance = new GameObject("Трупы врагов").AddComponent<EnemyCorpses>();
            return true;
        }

        private static bool HasShader
        {
            get
            {
                if (shader == null) shader = Resources.Load<Shader>("EnemyRot");
                return shader != null;
            }
        }

        // ───────── Общее с отрубленными кусками ─────────

        /// <summary>Сколько пролежит, пока не начнёт таять, с.</summary>
        internal static float Patience => Random.Range(EnemyFlesh.Book.lie.x, Mathf.Max(EnemyFlesh.Book.lie.x, EnemyFlesh.Book.lie.y));

        /// <summary>На сколько тает за секунду.</summary>
        internal static float Pace => Gone / Mathf.Max(EnemyFlesh.Book.melt, 0.1f);

        /// <summary>Тает: во сколько раз прижат к земле и насколько ушёл в неё, м. Сначала тонкое, кисти и стопы, потом туловище.</summary>
        internal static void Settle(float melted, out float tall, out float sunk)
        {
            tall = 1f - 0.9f * Ease(0.05f, 0.95f, melted);
            sunk = 0.12f * Ease(0.28f, 1.05f, melted);
        }

        private static float Ease(float from, float to, float value)
        {
            float t = Mathf.InverseLerp(from, to, value);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Тот же вид, что у живого, но этот материал умеет таять. false — наростов такой материал не знает.</summary>
        /// <param name="stump">Срез: крашен кровью, личного числа у него нет.</param>
        internal static bool Paint(Material rot, Material like, float seed, bool stump)
        {
            if (!stump && !like.HasProperty(EnemyFlesh.SeedId)) return false;
            if (stump) rot.SetTexture(MapId, null);
            else
            {
                rot.SetTexture(MapId, like.GetTexture(MapId));
                rot.SetTextureScale(MapId, like.GetTextureScale(MapId));
                rot.SetTextureOffset(MapId, like.GetTextureOffset(MapId));
                rot.SetColor(ColorId, like.GetColor(ColorId));
            }
            rot.SetFloat(EnemyFlesh.SeedId, seed);
            rot.SetVector(RotId, new Vector4(0f, stump ? 1f : 0f));
            BloodBook blood = BloodFx.Book;
            Color c = (blood != null ? blood.color : EnemyFlesh.Book.blood).linear;
            rot.SetVector(RotBloodId, new Vector4(c.r, c.g, c.b, blood != null ? blood.wet : 0f));
            return true;
        }

        internal static Material New() => HasShader ? new Material(shader) { hideFlags = HideFlags.DontSave } : null;

        // ───────── Уложить ─────────

        /// <summary>
        /// Снимает с тела позу и дальше ведёт труп сам. После этого тело можно прятать: в этом же кадре на его месте уже лежит снимок.
        /// </summary>
        /// <param name="body">Корень тела: с него сюда переедут следы крови.</param>
        /// <param name="skins">Все скины тела. Снимаются те, что сейчас видны, и тень, если она отдельная.</param>
        /// <param name="floor">Высота земли под ним: к ней его прижмёт.</param>
        /// <param name="now">Не ждать следующего кадра: тело нужно прямо сейчас.</param>
        /// <returns>false — в этом кадре уже хватит, просить в следующем.</returns>
        public static bool Lay(Transform body, SkinnedMeshRenderer[] skins, float floor, bool now = false)
        {
            if (!Get()) return true;
            EnemyCorpses all = instance;
            if (all.laidFrame != Time.frameCount)
            {
                all.laidFrame = Time.frameCount;
                all.laid = 0;
            }
            if (all.laid >= PerFrame && !now) return false;
            using ProfilerMarker.AutoScope time = LayTime.Auto();
            all.seen.Clear();
            bool shown = false;
            foreach (SkinnedMeshRenderer skin in skins)
            {
                if (skin == null || !skin.enabled || skin.sharedMesh == null) continue;
                all.seen.Add(skin);
                shown |= skin.shadowCastingMode != ShadowCastingMode.ShadowsOnly;
            }
            if (!shown) return true;
            all.laid++;
            all.Take(body, floor);
            return true;
        }

        private void Take(Transform body, float floor)
        {
            Corpse corpse = spare.Count > 0 ? spare.Pop() : new Corpse { Root = Holder("Труп", transform) };
            corpse.Root.position = new Vector3(body.position.x, floor, body.position.z);
            corpse.Root.localScale = Vector3.one;
            corpse.Root.gameObject.SetActive(true);
            corpse.Wait = Patience;
            corpse.Age = corpse.Melted = corpse.Burnt = 0f;
            corpse.Claim = null;
            corpse.Shock = corpse.Puff = Vector4.zero;
            Bounds box = default;
            float seed = SeedOf();
            EnemyPieces.Remember(body, seed, corpse.Stubs);
            for (int i = 0; i < seen.Count; i++)
            {
                SkinnedMeshRenderer skin = seen[i];
                if (i == corpse.Parts.Count) corpse.Parts.Add(Fresh(corpse.Root));
                Part part = corpse.Parts[i];
                skin.BakeMesh(part.Mesh, false);
                part.Mesh.RecalculateBounds();
                part.Filter.sharedMesh = part.Mesh;
                part.Place.SetPositionAndRotation(skin.transform.position, skin.transform.rotation); // размер уже в самом снимке
                bool shade = skin.shadowCastingMode == ShadowCastingMode.ShadowsOnly;
                part.Look.shadowCastingMode = skin.shadowCastingMode;
                part.Look.renderingLayerMask = skin.renderingLayerMask;
                part.Look.gameObject.layer = skin.gameObject.layer;
                Dress(part, skin, seed, shade);
                part.Look.enabled = true;
                if (shade) continue;
                if (skin.HasPropertyBlock())
                {
                    skin.GetPropertyBlock(paint ??= new MaterialPropertyBlock());
                    corpse.Burnt = Mathf.Max(corpse.Burnt, paint.GetVector(PuffId).w);
                }
                if (box.size == Vector3.zero) box = part.Look.bounds;
                else box.Encapsulate(part.Look.bounds);
            }
            for (int i = seen.Count; i < corpse.Parts.Count; i++) corpse.Parts[i].Look.enabled = false;
            corpse.Middle = new Vector3(box.center.x, floor, box.center.z);
            corpse.Marked = BloodFx.Live != null;
            if (corpse.Marked) BloodFx.Live.Marks.Leave(body, corpse.Root);
            lying.Add(corpse);
            Show(corpse);
            Thin();
        }

        /// <summary>Лишним пора: сначала тем, кого не видно, потом самым старым.</summary>
        private void Thin()
        {
            int extra = -Mathf.Max(EnemyFlesh.Book.corpses, 1);
            foreach (Corpse corpse in lying) if (corpse.Wait > 0f) extra++;
            if (extra <= 0) return;
            Look();
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < lying.Count && extra > 0; i++)
                {
                    if (lying[i].Wait <= 0f || lying[i].Claim != null || (pass == 0 && Sees(lying[i]))) continue;
                    lying[i].Wait = 0f;
                    extra--;
                }
        }

        private float SeedOf()
        {
            foreach (SkinnedMeshRenderer skin in seen)
            {
                if (skin.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue; // у тени материал общий
                skin.GetSharedMaterials(worn);
                foreach (Material material in worn)
                    if (material != null && material.HasProperty(EnemyFlesh.SeedId)) return material.GetFloat(EnemyFlesh.SeedId);
            }
            return 0f;
        }

        private void Dress(Part part, SkinnedMeshRenderer skin, float seed, bool shade)
        {
            skin.GetSharedMaterials(worn);
            dress.Clear();
            for (int i = 0; i < worn.Count; i++)
            {
                Material like = worn[i];
                if (shade || like == null)
                {
                    dress.Add(like); // тени всё равно, каким материалом
                    continue;
                }
                while (part.Own.Count <= i) part.Own.Add(New());
                dress.Add(Paint(part.Own[i], like, seed, like == EnemyPieces.Stump) ? part.Own[i] : like);
            }
            part.Look.SetSharedMaterials(dress);
        }

        private static Transform Holder(string name, Transform parent)
        {
            Transform made = new GameObject(name) { hideFlags = HideFlags.DontSave }.transform;
            made.SetParent(parent, false);
            return made;
        }

        private static Part Fresh(Transform root)
        {
            Transform place = Holder("Снимок", root);
            var part = new Part { Place = place, Filter = place.gameObject.AddComponent<MeshFilter>(), Look = place.gameObject.AddComponent<MeshRenderer>(), Mesh = new Mesh { name = "Труп", hideFlags = HideFlags.DontSave } };
            part.Mesh.MarkDynamic();
            part.Look.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            part.Look.lightProbeUsage = LightProbeUsage.Off;
            part.Look.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return part;
        }

        // ───────── Каждый кадр ─────────

        private void Update()
        {
            float dt = WorldTime.DeltaTime;
            if (dt <= 0f || lying.Count == 0) return;
            using ProfilerMarker.AutoScope time = StepTime.Auto();
            Look();
            float pace = Pace;
            for (int i = lying.Count - 1; i >= 0; i--)
            {
                Corpse corpse = lying[i];
                bool fading = corpse.Age < Fades;
                corpse.Age += dt;
                if (corpse.Claim != null)
                {
                    // Взят: не тает и не пропадает. Успел осесть — приподнимается обратно.
                    if (corpse.Melted > 0f)
                    {
                        corpse.Melted = Mathf.Max(corpse.Melted - dt * 1.5f, 0f);
                        Sink(corpse);
                    }
                    Show(corpse);
                    continue;
                }
                if ((corpse.Wait -= dt) > 0f)
                {
                    if (fading) Show(corpse);
                    continue;
                }
                // Под телом сухо (упал, где стоял): лужа медленно натекает, пока оно тает.
                if (corpse.Melted <= 0f && Sees(corpse) && BloodFx.WetAt(corpse.Middle) < 0.5f) BloodFx.Play(EnemyFlesh.Book.pool, corpse.Middle, Vector3.zero);
                corpse.Melted += dt * pace;
                if (corpse.Melted >= Gone || !Sees(corpse))
                {
                    Free(corpse);
                    lying.RemoveAt(i);
                    continue;
                }
                Sink(corpse);
                Show(corpse);
            }
        }

        private static void Sink(Corpse corpse)
        {
            Settle(corpse.Melted, out float tall, out float sunk);
            corpse.Root.localScale = new Vector3(1f, tall, 1f);
            corpse.Root.position = new Vector3(corpse.Root.position.x, corpse.Middle.y - sunk, corpse.Root.position.z);
        }

        // ───────── Взять и взорвать ─────────

        private const float Late = 0.3f; // растаял на столько — уже не тело, а лужа

        /// <summary>Все ничьи трупы не дальше reach от места на земле: тела и половины, которые ещё не растаяли.</summary>
        internal static void Around(Vector3 feet, float reach, List<Corpse> into)
        {
            if (instance == null) return;
            foreach (Corpse corpse in instance.lying)
            {
                Vector3 to = corpse.Middle - feet;
                if (corpse.Claim == null && corpse.Melted < Late && Mathf.Abs(to.y) < 3f && to.x * to.x + to.z * to.z <= reach * reach) into.Add(corpse);
            }
        }

        /// <summary>Разносит труп: голова, руки и ноги летят от взрыва, самого больше нет. Кровь и огонь за тем, кто взорвал.</summary>
        internal static void Burst(Corpse corpse, Vector3 from, float speed)
        {
            if (instance == null || !instance.lying.Remove(corpse)) return;
            EnemyPieces.Burst(corpse.Stubs, from, speed);
            instance.Free(corpse);
        }

        private void Look()
        {
            Camera eye = Camera.main;
            if (eye != null) GeometryUtility.CalculateFrustumPlanes(eye, frustum);
        }

        private bool Sees(Corpse corpse)
        {
            for (int i = 0; i < 6; i++) if (frustum[i].GetDistanceToPoint(corpse.Middle) < -Wide) return false;
            return true;
        }

        private static void Show(Corpse corpse)
        {
            float cold = Ease(0f, Fades, corpse.Age);
            var puff = new Vector4(corpse.Puff.x, corpse.Puff.y, corpse.Puff.z, corpse.Burnt > 0f ? Mathf.Min(corpse.Burnt + corpse.Age / 0.7f, 3f) : 0f); // тот же темп, что в GunFx
            foreach (Part part in corpse.Parts)
            {
                if (part.Look == null || !part.Look.enabled) continue; // сцену закрывают посреди мигания минирования: тела уже нет
                foreach (Material material in part.Own)
                {
                    material.SetVector(RotId, new Vector4(corpse.Melted, material.GetVector(RotId).y, cold));
                    material.SetVector(PuffId, puff);
                    material.SetVector(ShockId, corpse.Shock);
                }
            }
            if (!corpse.Marked || corpse.Melted <= 0.2f) return;
            // Следы ударов уходят вместе с одеждой, а не разом в конце.
            corpse.Marked = corpse.Melted < 0.5f;
            if (BloodFx.Live != null) BloodFx.Live.Marks.Fade(corpse.Root, 1f - Ease(0.2f, 0.5f, corpse.Melted));
        }

        private void Free(Corpse corpse)
        {
            corpse.Claim = null;
            corpse.Root.gameObject.SetActive(false);
            if (BloodFx.Live != null) BloodFx.Live.Marks.Fade(corpse.Root, 0f);
            spare.Push(corpse);
        }

        /// <summary>Убрать всех сразу: другой кусок уровня, новая вылазка. Зовёт EnemyPieces.Clear.</summary>
        internal static void Clear()
        {
            if (instance == null) return;
            foreach (Corpse corpse in instance.lying) instance.Free(corpse);
            instance.lying.Clear();
        }

        private void OnDestroy()
        {
            foreach (Corpse corpse in lying) spare.Push(corpse);
            foreach (Corpse corpse in spare)
                foreach (Part part in corpse.Parts)
                {
                    Destroy(part.Mesh);
                    foreach (Material material in part.Own) Destroy(material);
                }
            if (instance == this) instance = null;
        }
    }
}
