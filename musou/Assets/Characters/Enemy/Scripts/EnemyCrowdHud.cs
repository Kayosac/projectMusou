using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Строка для проверки толпы: сколько врагов и сколько кадров в секунду.
    /// PageUp и PageDown добавляют и убирают по 250, F2 прячет строку. В игру не пойдёт.
    /// </summary>
    [RequireComponent(typeof(EnemyCrowd))]
    public sealed class EnemyCrowdHud : MonoBehaviour
    {
        [SerializeField] private bool show = true;
        [SerializeField] private Font font;

        private EnemyCrowd crowd;
        private GUIStyle style;
        private float smooth = 1f / 60f;

        private void Awake() => crowd = GetComponent<EnemyCrowd>();

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F2)) show = !show;
            if (Input.GetKeyDown(KeyCode.PageUp)) crowd.Target += 250;
            if (Input.GetKeyDown(KeyCode.PageDown)) crowd.Target -= 250;
            smooth = Mathf.Lerp(smooth, Time.unscaledDeltaTime, 0.05f);
        }

        private void OnGUI()
        {
            if (!show) return;
            style ??= new GUIStyle(GUI.skin.label) { fontSize = 20, font = font };
            string text = $"Врагов: {crowd.Count} из {crowd.Target}   {1f / smooth:0} к/с   PageUp / PageDown: ±250   F2: скрыть";
            style.normal.textColor = Color.black;
            GUI.Label(new Rect(17f, 13f, 900f, 30f), text, style);
            style.normal.textColor = Color.white;
            GUI.Label(new Rect(16f, 12f, 900f, 30f), text, style);
        }
    }
}
