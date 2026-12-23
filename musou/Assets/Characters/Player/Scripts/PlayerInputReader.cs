using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Единственное место, где читается ввод: WASD, Space, Left Shift (перекат), мышь (ЛКМ катана, ПКМ пистолет).
    /// Сейчас через старый Input Manager. Когда поставите пакет Input System, поменять нужно только этот файл.
    /// Если выключить компонент, значения можно задавать из кода (тесты, катсцены).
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

        private void Update()
        {
            Move = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            Look = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
            JumpPressed = Input.GetButtonDown("Jump");
            DashPressed = Input.GetKeyDown(KeyCode.LeftShift);
            // Первый клик только захватывает курсор (это делает камера), ударом он не считается.
            bool playing = Cursor.lockState == CursorLockMode.Locked;
            AttackPressed = Input.GetMouseButtonDown(0) && playing;
            AttackHeld = Input.GetMouseButton(0) && playing;
            ShotPressed = Input.GetMouseButtonDown(1) && playing;
            ShotHeld = Input.GetMouseButton(1) && playing;
        }
    }
}
