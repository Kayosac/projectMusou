using UnityEditor;

namespace Musou.EditorTools
{
    /// <summary>
    /// Прежние проверки без рук живут так, будто базы нет: модули автора им не мешают, а после смерти сразу новая карта.
    /// Срабатывает до того, как проснётся сцена. Новой проверке, которой база не нужна, вписать сюда её ключ из SessionState.
    /// </summary>
    [InitializeOnLoad]
    internal static class BaseGuard
    {
        private static readonly string[] Keys =
        {
            "Musou.RunCheck", "Musou.RunCheck.Again", "Musou.UpgradeCheck", "Musou.RobotCheck", "Musou.PauseCheck", "Musou.AirCheck", "Musou.ShoreCheck", "Musou.YardCheck", "Musou.CardCheck",
        };

        static BaseGuard()
        {
            if (SessionState.GetBool("Musou.BaseCheck", false)) return; // проверяется сама база, а чужой ключ мог остаться от прерванной проверки
            foreach (string key in Keys) BaseStore.Off |= SessionState.GetBool(key, false);
        }
    }
}
