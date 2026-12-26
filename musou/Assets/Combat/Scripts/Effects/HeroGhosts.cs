using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou
{
    /// <summary>
    /// Призраки Цубаки для эха. Пока карточка взята, запоминает её последние мгновения, все кости сразу. Из них вырезают нужное нажатие (Cut),
    /// и призрак проигрывает его в другом месте и в другую сторону, одним плоским цветом. Поэтому он повторяет ровно то, что она сделала,
    /// каким бы ни был приём. Живёт в её времени: мир на «Сквозь» вязнет, а призраки нет.
    /// </summary>
    public sealed class HeroGhosts
    {
        private const float Every = 1f / 24f; // снимков в секунду
        private const float Kept = 1.4f;      // столько секунд помнит сам, дольше живут только вырезанные куски

        /// <summary>Её поза в одно мгновение.</summary>
        internal sealed class Frame
        {
            public float At;
            public int Held; // во скольких вырезанных кусках стоит: быстрые нажатия делят кадры между собой
            public Vector3 Place;
            public Quaternion Turn;
            public Vector3[] Spots;
            public Quaternion[] Turns;
            public bool Sword, Gun;
        }

        /// <summary>Вырезанное движение: кадры по порядку.</summary>
        public sealed class Clip
        {
            internal readonly List<Frame> Frames = new List<Frame>();
        }

        private sealed class Copy
        {
            public GameObject Root;
            public Transform[] Bones;
            public Transform Sword, Gun;
            public Vector3 SwordSize, GunSize;
            public Clip Clip; // пусто — свободен
            public Vector3 Pivot, To;
            public Quaternion Turn;
            public float Late;
        }

        private readonly Transform hero, sword, gun, swordHome, gunHome;
        private readonly GameObject model;
        private readonly Color color;
        private readonly List<Frame> recent = new List<Frame>();
        private readonly Stack<Frame> spare = new Stack<Frame>();
        private readonly List<Copy> copies = new List<Copy>();
        private Transform[] bones;
        private Material look;
        private Vector3 place;
        private Quaternion turn;
        private float due, ready;
        private bool placed;

        /// <summary>Сколько призраков понадобится разом. Готовит их по одному: копия модели стоит кадра.</summary>
        public int Wanted { get; set; }

        public HeroGhosts(PlayerWeapons weapons, Color color)
        {
            var animator = weapons.GetComponentInChildren<Animator>();
            model = animator.gameObject;
            hero = model.transform;
            sword = weapons.Sword;
            gun = weapons.Gun;
            swordHome = sword != null ? sword.parent : null;
            gunHome = gun != null ? gun.parent : null;
            this.color = color;
            bones = hero.GetComponentsInChildren<Transform>(true);
        }

        private Copy Make()
        {
            // Под выключенным родителем скрипты копии не просыпаются.
            var root = new GameObject("Призрак") { hideFlags = HideFlags.DontSave };
            root.SetActive(false);
            GameObject body = Object.Instantiate(model, root.transform, false);
            body.name = model.name;
            var copy = new Copy { Root = root, Bones = body.GetComponentsInChildren<Transform>(true) };
            if (look == null)
            {
                look = new Material(Shader.Find("Musou/HD Unlit")) { name = "Призрак", hideFlags = HideFlags.DontSave };
                look.SetColor("_UnlitColor", color);
            }
            foreach (MonoBehaviour extra in body.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(extra);
            foreach (Animator extra in body.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(extra);
            foreach (Renderer part in body.GetComponentsInChildren<Renderer>(true))
            {
                if (!(part is SkinnedMeshRenderer) && !(part is MeshRenderer))
                {
                    Object.DestroyImmediate(part); // следы оружия призраку не нужны
                    continue;
                }
                var coat = new Material[part.sharedMaterials.Length];
                for (int i = 0; i < coat.Length; i++) coat[i] = look;
                part.sharedMaterials = coat;
                part.shadowCastingMode = ShadowCastingMode.Off;
                part.receiveShadows = false;
                part.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
                if (part is SkinnedMeshRenderer skin)
                {
                    skin.updateWhenOffscreen = true;
                    skin.skinnedMotionVectors = false;
                }
            }
            for (int i = 0; i < bones.Length && i < copy.Bones.Length; i++)
            {
                if (bones[i] == sword) copy.Sword = copy.Bones[i];
                if (bones[i] == gun) copy.Gun = copy.Bones[i];
            }
            copy.SwordSize = copy.Sword != null ? copy.Sword.localScale : Vector3.one;
            copy.GunSize = copy.Gun != null ? copy.Gun.localScale : Vector3.one;
            return copy;
        }

        /// <summary>Конец кадра: где она встала. Кости снимем в начале следующего, когда поза уже готова целиком.</summary>
        public void Stand()
        {
            place = hero.position;
            turn = hero.rotation;
            placed = true;
        }

        /// <summary>Начало кадра: запомнить прошлую позу и подвинуть призраков. clock — её время.</summary>
        public void Tick(float clock)
        {
            if (copies.Count < Wanted && clock >= ready)
            {
                ready = clock + 0.1f;
                copies.Add(Make());
            }
            if (placed && clock >= due)
            {
                due = clock + Every;
                while (recent.Count > 0 && recent[0].At < clock - Kept)
                {
                    if (recent[0].Held == 0) spare.Push(recent[0]);
                    recent.RemoveAt(0);
                }
                Frame frame = spare.Count > 0 ? spare.Pop() : new Frame { Spots = new Vector3[bones.Length], Turns = new Quaternion[bones.Length] };
                recent.Add(frame);
                frame.At = clock;
                frame.Place = place;
                frame.Turn = turn;
                frame.Sword = sword != null && sword.parent == swordHome; // брошенная катана летает сама по себе
                frame.Gun = gun != null && gun.parent == gunHome;
                for (int i = 1; i < bones.Length; i++)
                    if (bones[i] != null) bones[i].GetLocalPositionAndRotation(out frame.Spots[i], out frame.Turns[i]);
            }
            foreach (Copy copy in copies)
                if (copy.Clip != null) Move(copy, clock);
        }

        /// <summary>Вырезает то, что она делала в часы от from до until.</summary>
        public Clip Cut(float from, float until)
        {
            var clip = new Clip();
            foreach (Frame frame in recent)
            {
                if (frame.At < from - Every || frame.At > until) continue;
                frame.Held++;
                clip.Frames.Add(frame);
            }
            return clip;
        }

        /// <summary>Кусок больше не нужен: кадры вернутся в запас.</summary>
        public void Drop(Clip clip)
        {
            foreach (Frame frame in clip.Frames)
                if (--frame.Held == 0 && !recent.Contains(frame)) spare.Push(frame);
            clip.Frames.Clear();
        }

        /// <summary>
        /// Призрак проигрывает кусок: мгновение at он покажет в часы when, точка pivot встанет в to, всё движение повернётся на turn. Кусок потом вернёт сам.
        /// </summary>
        public void Play(Clip clip, float clock, float at, float when, Vector3 pivot, Vector3 to, Quaternion turn)
        {
            Copy copy = copies.Find(c => c.Clip == null);
            if (copy == null) copies.Add(copy = Make());
            copy.Clip = clip;
            copy.Late = when - at;
            copy.Pivot = pivot;
            copy.To = to;
            copy.Turn = turn;
            Move(copy, clock);
        }

        private void Move(Copy copy, float clock)
        {
            float at = clock - copy.Late;
            List<Frame> frames = copy.Clip.Frames;
            Frame best = null;
            foreach (Frame frame in frames)
                if (frame.At <= at + 0.001f) best = frame;
            bool over = frames.Count == 0 || at > frames[frames.Count - 1].At + Every;
            bool shows = best != null && !over;
            if (copy.Root.activeSelf != shows) copy.Root.SetActive(shows);
            if (over)
            {
                Drop(copy.Clip);
                copy.Clip = null;
            }
            if (!shows) return;
            copy.Bones[0].SetPositionAndRotation(copy.To + copy.Turn * (best.Place - copy.Pivot), copy.Turn * best.Turn);
            for (int i = 1; i < copy.Bones.Length && i < best.Spots.Length; i++) copy.Bones[i].SetLocalPositionAndRotation(best.Spots[i], best.Turns[i]);
            if (copy.Sword != null) copy.Sword.localScale = best.Sword ? copy.SwordSize : Vector3.zero;
            if (copy.Gun != null) copy.Gun.localScale = best.Gun ? copy.GunSize : Vector3.zero;
        }

        /// <summary>Сколько призраков сейчас видно: для проверок без рук.</summary>
        public int Shown
        {
            get
            {
                int shown = 0;
                foreach (Copy copy in copies)
                    if (copy.Clip != null && copy.Root.activeSelf) shown++;
                return shown;
            }
        }

        /// <summary>Все призраки пропадают, прошлое забыто.</summary>
        public void Clear()
        {
            foreach (Copy copy in copies)
            {
                copy.Clip = null;
                if (copy.Root != null) copy.Root.SetActive(false);
            }
            foreach (Frame frame in recent)
                if (frame.Held == 0) spare.Push(frame);
            recent.Clear();
            placed = false;
        }

        public void Dispose()
        {
            foreach (Copy copy in copies)
                if (copy.Root != null) Object.Destroy(copy.Root);
            copies.Clear();
            if (look != null) Object.Destroy(look);
        }
    }
}
