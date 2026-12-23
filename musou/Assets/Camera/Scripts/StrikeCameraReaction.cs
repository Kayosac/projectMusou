using System;
using Unity.Cinemachine;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Режиссура ударов. У каждого удара три части:
    /// замах — куда камера идёт до последнего касания, поза — как она смотрит, пока героиня держит силуэт,
    /// толчки — рывок в сам момент касания. Право и лево везде от героини.
    /// Кроме ударов толчок бывает у выстрела в такт ногам (Gun_Shot), у тишины перед щелчком (Draft_Hush) и у летящей катаны (Katana_Spin, Katana_Stuck, Katana_Home).
    /// Автора укачивает от поворотов: силу показываем сдвигом, отъездом и обзором, наклон держим в пределах пары градусов.
    /// </summary>
    [SaveDuringPlay]
    [DisallowMultipleComponent]
    public sealed class StrikeCameraReaction : MonoBehaviour, ICameraReaction
    {
        [Serializable]
        public sealed class Kick
        {
            [Tooltip("Насколько камеру отбрасывает в пике")] public CameraFrame peak;
            [Tooltip("Дрожь, градусы")] public float shake;
        }

        [Serializable]
        public sealed class Shot
        {
            [Tooltip("Имя удара, как в Combat.json")] public string name;
            public CameraFrame windup, hold;
            [Tooltip("По одному на каждое касание. Последний всегда для последнего, если касаний больше")] public Kick[] kicks;
            [Tooltip("Свой темп до последнего касания, колебаний в секунду: меньше — плывёт медленнее. 0 — общий")] public float rate;
        }

        [Header("Пока идёт бой")]
        [SerializeField, Tooltip("Кадр боя: чуть дальше и выше, чтобы видеть толпу")] private CameraFrame stance = new CameraFrame { distance = 0.6f, tilt = 4f, fov = 2f };
        [SerializeField, Tooltip("Сколько секунд после удара держим кадр боя")] private float stanceTime = 1.2f;

        [Header("Удары")]
        [SerializeField] private Shot[] shots =
        {
            // Росчерк: замах вправо, рубит справа налево. Камеру тянет и кренит за клинком.
            new Shot
            {
                name = "Katana_1",
                windup = new CameraFrame { shift = new Vector3(0.12f, 0f, 0f), roll = -0.8f },
                hold = new CameraFrame { distance = -0.25f, roll = 1.2f },
                kicks = new[] { new Kick { peak = new CameraFrame { shift = new Vector3(-0.2f, 0f, 0.1f), roll = 2.6f, fov = -2.5f } } },
            },
            // Перехват: ныряет и режет снизу вверх. Камера приседает вместе с ней и вскидывается.
            new Shot
            {
                name = "Katana_2",
                windup = new CameraFrame { tilt = -6f, shift = new Vector3(0f, -0.15f, 0f) },
                hold = new CameraFrame { distance = -0.3f, tilt = -5f, roll = -0.8f },
                kicks = new[] { new Kick { peak = new CameraFrame { shift = new Vector3(0.05f, 0.2f, 0f), nod = -3f, roll = -2f, fov = 1.5f } } },
            },
            // Пируэт: отъезд и облёт навстречу вращению, второй оборот раскрывает кадр.
            new Shot
            {
                name = "Katana_3",
                windup = new CameraFrame { distance = 0.7f, tilt = 3f, swing = 5f, fov = 2f },
                hold = new CameraFrame { distance = 0.5f, tilt = 2f, swing = 5f, fov = 1f },
                kicks = new[]
                {
                    new Kick { peak = new CameraFrame { roll = 1.2f, fov = 1f } },
                    new Kick { peak = new CameraFrame { distance = 0.35f, roll = -1.8f, fov = 5f }, shake = 0.35f },
                },
            },
            // Гильотина: камера сползает вниз и смотрит на занесённый клинок, удар вбивает её следом в землю.
            new Shot
            {
                name = "Katana_4",
                windup = new CameraFrame { distance = -0.7f, tilt = -15f, fov = -3f },
                hold = new CameraFrame { distance = 0.1f, tilt = -8f, fov = 3f },
                kicks = new[] { new Kick { peak = new CameraFrame { shift = new Vector3(0f, -0.28f, 0f), nod = 3.5f, fov = 8f }, shake = 1.1f } },
            },
            // Сто порезов: пока сыплется град, камера медленно сжимается к ней, последний удар распахивает кадр.
            new Shot
            {
                name = "Katana_Flurry", rate = 0.6f,
                windup = new CameraFrame { distance = -0.8f, shift = new Vector3(0f, -0.12f, 0f), fov = -5f },
                hold = new CameraFrame { distance = 0.3f, fov = 2f },
                kicks = new[]
                {
                    new Kick { shake = 0.15f },
                    new Kick { peak = new CameraFrame { distance = 0.7f, shift = new Vector3(0f, -0.12f, 0f), fov = 8f }, shake = 0.8f },
                },
            },
            // Бросок: качнулась за замахом и отпустила вслед за диском. Дальше кадр шире, чтобы видеть его целиком.
            new Shot
            {
                name = "Katana_Throw",
                windup = new CameraFrame { distance = -0.25f, shift = new Vector3(0.12f, 0f, 0f), roll = -0.8f },
                hold = new CameraFrame { distance = 0.7f, shift = new Vector3(0f, 0.12f, 0f), fov = 3f },
                kicks = new[] { new Kick { peak = new CameraFrame { shift = new Vector3(-0.12f, 0f, 0.25f), roll = 1.4f, fov = 4f }, shake = 0.15f } },
            },
            new Shot { name = "Katana_Spin", kicks = new[] { new Kick { shake = 0.14f } } },
            new Shot { name = "Katana_Stuck", kicks = new[] { new Kick { peak = new CameraFrame { distance = -0.3f, fov = -3f }, shake = 0.35f } } },
            new Shot { name = "Katana_Home", kicks = new[] { new Kick { peak = new CameraFrame { shift = new Vector3(-0.08f, 0f, -0.12f), roll = 0.5f }, shake = 0.1f } } },
            // Подсечка: приседает вместе с ней.
            new Shot
            {
                name = "Kick_1",
                windup = new CameraFrame { distance = 0.15f, shift = new Vector3(0f, -0.28f, 0f) },
                hold = new CameraFrame { shift = new Vector3(0f, -0.22f, 0f) },
                kicks = new[] { new Kick { peak = new CameraFrame { roll = -1f, fov = 2f }, shake = 0.15f } },
            },
            // Боковой: вдавливает кадр вперёд вслед за ногой.
            new Shot
            {
                name = "Kick_2",
                windup = new CameraFrame { distance = 0.1f },
                hold = new CameraFrame { distance = -0.25f, shift = new Vector3(0.08f, 0f, 0f) },
                kicks = new[] { new Kick { peak = new CameraFrame { shift = new Vector3(0f, 0.05f, 0.24f), fov = -2.5f }, shake = 0.3f } },
            },
            // С разворота: отъезд под мах, удар смахивает кадр влево.
            new Shot
            {
                name = "Kick_3",
                windup = new CameraFrame { distance = 0.4f, swing = 2.5f },
                hold = new CameraFrame { distance = 0.2f },
                kicks = new[] { new Kick { peak = new CameraFrame { shift = new Vector3(-0.18f, 0f, 0.1f), roll = 1.6f, fov = 4.5f }, shake = 0.45f } },
            },
            new Shot { name = "Gun_Shot", kicks = new[] { new Kick { peak = new CameraFrame { shift = new Vector3(0f, 0f, -0.06f), fov = 0.8f }, shake = 0.18f } } },
            // Возврат: кадр собирается к руке, волна его раскрывает.
            new Shot
            {
                name = "Katana_Catch",
                windup = new CameraFrame { distance = -0.45f, fov = -3f },
                hold = new CameraFrame { distance = 0.3f, fov = 1f },
                kicks = new[] { new Kick { peak = new CameraFrame { distance = 0.5f, roll = -1.4f, fov = 7f }, shake = 0.55f } },
            },
            // Гвоздик: прицельное сужение, выстрел отдаёт назад.
            new Shot
            {
                name = "Gun_Nail",
                windup = new CameraFrame { distance = -0.55f, shift = new Vector3(0.08f, 0f, 0f), fov = -5f },
                hold = new CameraFrame { distance = -0.4f, fov = -3f },
                kicks = new[] { new Kick { peak = new CameraFrame { shift = new Vector3(0f, 0.04f, -0.18f), nod = -0.8f, fov = 5f }, shake = 0.55f } },
            },
            // Не глядя: короткая отдача, чтобы очередь не укачивала.
            new Shot
            {
                name = "Gun_0",
                hold = new CameraFrame { distance = -0.15f, shift = new Vector3(0.06f, 0f, 0f) },
                kicks = new[] { new Kick { peak = new CameraFrame { shift = new Vector3(0.01f, 0.015f, -0.06f), fov = 1.2f }, shake = 0.1f } },
            },
            // Подброс: подсели вместе, выстрел выкидывает кадр вверх, и видно, кто взлетел.
            new Shot
            {
                name = "Gun_1",
                windup = new CameraFrame { distance = -0.2f, shift = new Vector3(0f, -0.22f, 0f), fov = -2f },
                hold = new CameraFrame { distance = 0.7f, shift = new Vector3(0f, 0.4f, 0f), fov = 3f },
                kicks = new[] { new Kick { peak = new CameraFrame { shift = new Vector3(0f, 0.22f, 0f), fov = 4f }, shake = 0.45f } },
            },
            // Карусель: отъезд и подъём, чтобы весь круг был в кадре. Каждая пуля чуть вздрагивает, последняя раскрывает.
            new Shot
            {
                name = "Gun_2",
                windup = new CameraFrame { distance = 1.1f, shift = new Vector3(0f, 0.35f, 0f), fov = 3f },
                hold = new CameraFrame { distance = 0.8f, shift = new Vector3(0f, 0.2f, 0f), fov = 1f },
                kicks = new[]
                {
                    new Kick { peak = new CameraFrame { fov = 0.8f }, shake = 0.22f },
                    new Kick { peak = new CameraFrame { distance = 0.3f, fov = 4f }, shake = 0.4f },
                },
            },
            // В упор: укол вдавливает кадр, дальше он медленно сжимается к их лицам, выстрел вышибает назад.
            new Shot
            {
                name = "Gun_3", rate = 0.8f,
                windup = new CameraFrame { distance = -1.2f, shift = new Vector3(0.16f, 0f, 0f), fov = -7f },
                hold = new CameraFrame { distance = 0.2f, fov = 1f },
                kicks = new[]
                {
                    new Kick { peak = new CameraFrame { shift = new Vector3(0f, 0f, 0.2f), fov = -2f }, shake = 0.2f },
                    new Kick { peak = new CameraFrame { distance = 0.6f, shift = new Vector3(0f, 0.03f, -0.15f), fov = 10f }, shake = 0.95f },
                },
            },
            // Занавес: пауза, кадр подбирается к огню на стволе. Взрыв распахивает его и отбрасывает камеру вместе с ней.
            new Shot
            {
                name = "Gun_4", rate = 0.9f,
                windup = new CameraFrame { distance = -0.9f, shift = new Vector3(0.1f, -0.16f, 0f), fov = -6f },
                hold = new CameraFrame { distance = 1f, shift = new Vector3(0f, 0.15f, 0f), fov = 3f },
                kicks = new[] { new Kick { peak = new CameraFrame { distance = 0.7f, shift = new Vector3(0f, 0.06f, -0.2f), fov = 11f }, shake = 1.25f } },
            },
            // Выстрел из прицела: камера уже у плеча, отдача выбивает её назад, и кадр распахивается вслед за пулей.
            new Shot
            {
                name = "Aim_Shot",
                kicks = new[] { new Kick { peak = new CameraFrame { distance = 0.3f, shift = new Vector3(0f, 0.05f, -0.15f), nod = -1.2f, fov = 9f }, shake = 0.8f } },
            },
            // Лопнул нарыв: поверх отдачи пистолета кадр отбрасывает и раскрывает, дальше его трясёт.
            new Shot
            {
                name = "Boil_Burst",
                kicks = new[] { new Kick { peak = new CameraFrame { distance = 0.45f, shift = new Vector3(0f, 0.1f, 0f), nod = -0.8f, roll = 1.6f, fov = 6f }, shake = 1.5f } },
            },
            // Сквозняк: она улетает вперёд, а камера отстаёт и поднимается над головами. Весь ряд, который сейчас упадёт,
            // остаётся между ними, и сам кадр почти не несётся. Догоняет камера уже после щелчка, не спеша. В тишине кадр чуть сжимается, щелчок захлопывает его.
            // Взгляд не поворачивается совсем: на такой скорости любой поворот укачивает сильнее всего.
            new Shot
            {
                name = "Draft", rate = 2.2f,
                windup = new CameraFrame { distance = 3f, shift = new Vector3(0f, 0.8f, 0f), fov = 5f },
                hold = new CameraFrame { distance = 2.8f, shift = new Vector3(0f, 0.75f, 0f), fov = 2f },
                kicks = new[] { new Kick { peak = new CameraFrame { distance = -0.3f, fov = -5f }, shake = 0.7f } },
            },
            new Shot { name = "Draft_Hush", kicks = new[] { new Kick { peak = new CameraFrame { distance = -0.12f, fov = -2.5f } } } },
            // Отпустил: едет спиной вперёд, лицом к падающим. Держимся чуть выше, чтобы были видны и они, и она.
            new Shot { name = "Draft_Turn", hold = new CameraFrame { distance = 1.5f, shift = new Vector3(0f, 0.35f, 0f), fov = -1f }, kicks = Array.Empty<Kick>() },
            // Второй удар серии из скольжения: как Перехват, но без наклона.
            new Shot
            {
                name = "Draft_Katana",
                windup = new CameraFrame { distance = 1.2f, shift = new Vector3(0f, 0.3f, 0f) },
                hold = new CameraFrame { distance = 0.3f },
                kicks = new[] { new Kick { peak = new CameraFrame { shift = new Vector3(0.05f, 0.18f, 0f), nod = -1f, roll = -1.4f, fov = 1.5f } } },
            },
            // Выстрел назад: пуля уходит мимо камеры, отдача уносит героиню от неё.
            new Shot
            {
                name = "Draft_Shot",
                windup = new CameraFrame { distance = 1.5f, shift = new Vector3(0f, 0.4f, 0f) },
                hold = new CameraFrame { distance = 1f, shift = new Vector3(0f, 0.25f, 0f), fov = 1f },
                kicks = new[] { new Kick { peak = new CameraFrame { shift = new Vector3(0f, 0.05f, -0.18f), fov = 6f }, shake = 0.6f } },
            },
            // Ответ: враг за спиной, то есть между ней и камерой. Отъезжаем, чтобы он не закрыл укол.
            new Shot
            {
                name = "Katana_Reply",
                windup = new CameraFrame { distance = 0.6f, shift = new Vector3(0f, 0.15f, 0f) },
                hold = new CameraFrame { distance = 0.6f, shift = new Vector3(0f, 0.15f, 0f) },
                kicks = new[] { new Kick { peak = new CameraFrame { shift = new Vector3(0f, 0f, -0.15f), fov = 4f }, shake = 0.4f } },
            },
            // Взмыв: приседает вместе с ней и вылетает следом. Наверху отъезд, чтобы были видны и она, и те, кто взлетел.
            new Shot
            {
                name = "Air_Launch",
                windup = new CameraFrame { distance = -0.1f, shift = new Vector3(0f, -0.16f, 0f), fov = -1f },
                hold = new CameraFrame { distance = 0.55f, shift = new Vector3(0f, 0.1f, 0f), fov = 3f },
                kicks = new[] { new Kick { peak = new CameraFrame { shift = new Vector3(0f, 0.18f, 0f), fov = 3.5f }, shake = 0.35f } },
            },
            // Взмыв с бега: скорость уже есть, поэтому без приседа.
            new Shot
            {
                name = "Air_Launch_Run",
                windup = new CameraFrame { distance = 0.2f },
                hold = new CameraFrame { distance = 0.65f, shift = new Vector3(0f, 0.1f, 0f), fov = 3f },
                kicks = new[] { new Kick { peak = new CameraFrame { shift = new Vector3(0f, 0.15f, 0.08f), fov = 3.5f }, shake = 0.35f } },
            },
            // Прыжок за «Подбросом»: догоняет подброшенных, кадр раскрывается на них.
            new Shot
            {
                name = "Gun_1_Jump",
                hold = new CameraFrame { distance = 0.45f, shift = new Vector3(0f, 0.1f, 0f), fov = 2f },
                kicks = Array.Empty<Kick>(),
            },
            // Воздух 1: подхватил и вверх.
            new Shot
            {
                name = "Air_1",
                windup = new CameraFrame { distance = 0.25f },
                hold = new CameraFrame { distance = 0.5f, shift = new Vector3(0f, 0.1f, 0f), fov = 2f },
                kicks = new[] { new Kick { peak = new CameraFrame { shift = new Vector3(0f, 0.16f, 0f), fov = 3f }, shake = 0.3f } },
            },
            // Воздух 2: летит сквозь них, камера чуть отстаёт. Порезы мелко вздрагивают, последний раскрывает.
            new Shot
            {
                name = "Air_2", rate = 1.2f,
                windup = new CameraFrame { distance = 0.6f, shift = new Vector3(0f, 0.1f, 0f), fov = 3f },
                hold = new CameraFrame { distance = 0.5f, shift = new Vector3(0f, 0.1f, 0f), fov = 1f },
                kicks = new[]
                {
                    new Kick { peak = new CameraFrame { shift = new Vector3(0f, 0f, 0.03f), fov = 0.5f }, shake = 0.14f },
                    new Kick { peak = new CameraFrame { shift = new Vector3(0f, 0f, 0.14f), fov = 3.5f }, shake = 0.35f },
                },
            },
            // Воздух 3: зацепила и дёрнула вниз, пятка вбивает кадр вслед за ними.
            new Shot
            {
                name = "Air_3",
                windup = new CameraFrame { distance = 0.6f, shift = new Vector3(0f, 0.1f, 0f), fov = 1f },
                hold = new CameraFrame { distance = 0.9f, fov = 2f },
                kicks = new[]
                {
                    new Kick { peak = new CameraFrame { shift = new Vector3(0f, -0.1f, 0f), fov = -1.5f }, shake = 0.15f },
                    new Kick { peak = new CameraFrame { shift = new Vector3(0f, -0.24f, 0f), fov = 6f }, shake = 0.6f },
                },
            },
            // Они упали, по земле пошла волна.
            new Shot
            {
                name = "Air_Slam",
                kicks = new[] { new Kick { peak = new CameraFrame { distance = 0.2f, shift = new Vector3(0f, -0.08f, 0f), fov = 3f }, shake = 0.55f } },
            },
            // Дождь: стреляет под себя. Камера дальше и ниже, она уходит в верх кадра, и под ней видно, в кого летят пули.
            new Shot
            {
                name = "Air_Rain", rate = 1.8f,
                windup = new CameraFrame { distance = 1.7f, shift = new Vector3(0f, -0.75f, 0f), fov = 4f },
                hold = new CameraFrame { distance = 1.6f, shift = new Vector3(0f, -0.6f, 0f), fov = 3f },
                kicks = new[]
                {
                    new Kick { peak = new CameraFrame { shift = new Vector3(0f, 0.015f, 0f), fov = 0.4f }, shake = 0.12f },
                    new Kick { peak = new CameraFrame { shift = new Vector3(0f, 0.05f, 0f), fov = 1.5f }, shake = 0.2f },
                },
            },
            // Гвоздь: наверху кадр сжимается, в падении распахивается, удар вбивает его в землю.
            new Shot
            {
                name = "Air_Nail",
                windup = new CameraFrame { distance = -0.1f, shift = new Vector3(0f, -0.25f, 0f), fov = -4f },
                hold = new CameraFrame { distance = -0.1f, shift = new Vector3(0f, -0.25f, 0f), fov = -4f },
                kicks = Array.Empty<Kick>(),
            },
            new Shot
            {
                name = "Air_Nail_Fall",
                hold = new CameraFrame { distance = 0.8f, fov = 6f },
                kicks = Array.Empty<Kick>(),
            },
            new Shot
            {
                name = "Air_Nail_Land",
                windup = new CameraFrame { distance = 0.8f, fov = 6f },
                hold = new CameraFrame { distance = 1f, shift = new Vector3(0f, 0.12f, 0f), fov = 2f },
                kicks = new[] { new Kick { peak = new CameraFrame { distance = 0.5f, shift = new Vector3(0f, -0.24f, 0f), fov = 8f }, shake = 1.1f } },
            },
        };

        [Header("Скорость, колебаний в секунду")]
        [SerializeField, Range(0.5f, 6f), Tooltip("Как быстро камера занимает место в ударе")] private float moveRate = 2.2f;
        [SerializeField, Range(0.2f, 4f), Tooltip("Как быстро возвращается после боя")] private float returnRate = 0.7f;
        [SerializeField, Range(1f, 8f), Tooltip("Толчок: больше — короче и жёстче")] private float kickRate = 3.6f;
        [SerializeField, Range(0.2f, 0.95f), Tooltip("Насколько толчок гасится: меньше — дольше качается")] private float kickDamping = 0.6f;

        [Header("Сила")]
        [SerializeField, Range(0f, 2f), Tooltip("Общая громкость всего, кроме кадра боя")] private float strength = 1f;
        [SerializeField, Range(0f, 1f), Tooltip("Доля толчка, если удар никого не задел")] private float missed = 0.35f;
        [SerializeField, Tooltip("Во сколько раз сильнее толчок по дюжине врагов")] private float crowded = 1.35f;
        [SerializeField, Tooltip("Дрожь: колебаний в секунду")] private float shakeRate = 17f;
        [SerializeField, Tooltip("Дрожь: за сколько секунд стихает")] private float shakeTime = 0.3f;

        private PlayerCombat combat;
        private CameraFrame place, placeSpeed, kick, kickSpeed;
        private float sinceStrike = 99f, shake, shakeClock, turn;

        public void React(PlayerCamera look, float dt, ref CameraFrame frame)
        {
            if (!Listen(look.Combat)) return;
            if (dt < 0f)
            {
                place = placeSpeed = kick = kickSpeed = new CameraFrame();
                shake = 0f;
                return;
            }

            turn = Mathf.DeltaAngle(look.Yaw, combat.transform.eulerAngles.y);
            // «Сквозняк» это ещё бег: кадр боя, дальний и высокий, включаем, только если она осталась драться.
            // В прицеле кадр ведёт AimCameraReaction, отсюда сразу всё убираем.
            bool aims = combat.IsAiming;
            sinceStrike = aims ? 99f : combat.IsAttacking && !combat.IsDrafting ? 0f : sinceStrike + dt;
            bool fighting = sinceStrike < stanceTime;
            CameraFrame target = fighting ? stance : new CameraFrame();
            Shot shot = Find(combat.StrikeName);
            if (shot != null && combat.Phase == PlayerCombat.StrikePhase.Windup) target += shot.windup.Turned(turn) * strength;
            else if (shot != null && combat.Phase == PlayerCombat.StrikePhase.Hold) target += shot.hold.Turned(turn) * strength;

            // Побежала дальше после «Сквозняка»: камера догоняет не спеша.
            bool settles = !aims && (combat.IsDrafting ? shot == null : !fighting);
            float rate = settles ? returnRate : shot != null && shot.rate > 0f && combat.Phase == PlayerCombat.StrikePhase.Windup ? shot.rate : moveRate;
            CameraSpring.Step(ref place, ref placeSpeed, target, rate, 0.9f, dt);
            CameraSpring.Step(ref kick, ref kickSpeed, new CameraFrame(), kickRate, kickDamping, dt);
            frame += place + kick;

            shake *= Mathf.Exp(-4f * dt / Mathf.Max(shakeTime, 0.01f));
            shakeClock += dt * shakeRate;
            frame.nod += Noise(0f) * shake;
            frame.roll += Noise(7f) * shake;
            frame.swing += Noise(13f) * shake * 0.3f;
        }

        private float Noise(float seed) => Mathf.PerlinNoise(shakeClock, seed) * 2f - 1f;

        private void OnContact(string strike, int index, int victims)
        {
            Shot shot = Find(strike);
            if (shot == null || shot.kicks.Length == 0) return;
            Kick hit = shot.kicks[combat.SlotOf(strike, index, shot.kicks.Length)];
            float power = strength * (victims > 0 ? Mathf.Lerp(1f, crowded, victims / 12f) : missed);
            kickSpeed += hit.peak.Turned(turn) * (power / CameraSpring.KickPeak(kickRate, kickDamping));
            shake = Mathf.Max(shake, hit.shake * power);
        }

        private Shot Find(string strike)
        {
            if (strike != null)
                foreach (Shot shot in shots)
                    if (shot.name == strike) return shot;
            return null;
        }

        private bool Listen(PlayerCombat source)
        {
            if (source == combat) return combat != null;
            if (combat != null) combat.Contacted -= OnContact;
            combat = source;
            if (combat != null) combat.Contacted += OnContact;
            return combat != null;
        }

        private void OnDestroy() => Listen(null);
    }
}
