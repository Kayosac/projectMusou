using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Единственное место, где читается ввод: WASD, Space, Left Shift (перекат), мышь (ЛКМ катана, ПКМ пистолет).
    /// Сейчас через старый Input Manager. Когда поставите пакет Input System, поменять нужно только этот файл.
    /// Если выключить компонент, значения можно задавать из кода (тесты, катсцены).
    /// Пока открыто окно (Paused), героиня и камера нажатий не слышат: мышь и цифры достаются окну.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class PlayerInputReader : MonoBehaviour
    {
        public Vector2 Move { get; set; }
        /// <summary>Движение мыши за кадр, для камеры.</summary>
        public Vector2 Look { get; set; }
        public bool JumpPressed { get; set; }
        /// <summary>Left Shift, перекат.</summary>
        public bool DashPressed { get; set; }
        /// <summary>ЛКМ, удар катаной.</summary>
        public bool AttackPressed { get; set; }
        /// <summary>ЛКМ зажата.</summary>
        public bool AttackHeld { get; set; }
        /// <summary>ПКМ, пистолет.</summary>
        public bool ShotPressed { get; set; }
        /// <summary>ПКМ зажата: прицел.</summary>
        public bool ShotHeld { get; set; }

        /// <summary>Tab: открыть выбор усиления или закрыть его.</summary>
        public bool UpgradePressed { get; set; }
        /// <summary>Esc: открыть паузу или закрыть её.</summary>
        public bool PausePressed { get; set; }
        /// <summary>Шаг по списку в окне, W и S или стрелки: −1 вверх, 1 вниз.</summary>
        public int StepPressed { get; set; }
        /// <summary>Нажатая цифра, от 1 до 4. 0 — никакая.</summary>
        public int NumberPressed { get; set; }
        /// <summary>Где курсор и нажата ли ЛКМ. Для окна, пока курсор свободен.</summary>
        public Vector2 Pointer { get; set; }
        public bool Clicked { get; set; }
        /// <summary>ЛКМ держат: окно тащит то, что под курсором.</summary>
        public bool ClickHeld { get; set; }
        /// <summary>Пробел или Enter: согласиться в окне.</summary>
        public bool ConfirmPressed { get; set; }
        /// <summary>Открыто окно, время стоит. Зажатые кнопки держим как были: прицел не должен выстрелить от того, что открыли окно.</summary>
        public bool Paused { get; set; }

        private int blind;        // столько кадров не слушаем мышь: курсор только что поймали, и он прыгает к середине
        private bool stale;       // ЛКМ зажата ещё с окна: этим нажатием выбирали карточку, а не били

        private void Update()
        {
            UpgradePressed = Input.GetKeyDown(KeyCode.Tab);
            PausePressed = Input.GetKeyDown(KeyCode.Escape);
            StepPressed = (Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow) ? 1 : 0) - (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow) ? 1 : 0);
            NumberPressed = Number();
            Pointer = Input.mousePosition;
            Clicked = Input.GetMouseButtonDown(0);
            ClickHeld = Input.GetMouseButton(0);
            ConfirmPressed = Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
            if (Paused)
            {
                Move = Look = Vector2.zero;
                JumpPressed = DashPressed = AttackPressed = ShotPressed = false;
                blind = 2;
                stale = true;
                return;
            }
            stale &= Input.GetMouseButton(0);
            Move = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            Look = blind > 0 ? Vector2.zero : new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
            if (blind > 0) blind--;
            JumpPressed = Input.GetButtonDown("Jump");
            DashPressed = Input.GetKeyDown(KeyCode.LeftShift);
            // Первый клик только захватывает курсор (это делает камера), ударом он не считается.
            bool playing = Cursor.lockState == CursorLockMode.Locked;
            AttackPressed = Input.GetMouseButtonDown(0) && playing;
            AttackHeld = Input.GetMouseButton(0) && playing && !stale;
            ShotPressed = Input.GetMouseButtonDown(1) && playing;
            ShotHeld = Input.GetMouseButton(1) && playing;
        }

        private static int Number()
        {
            for (int i = 0; i < 4; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i)) return i + 1;
            return 0;
        }
    }
}
