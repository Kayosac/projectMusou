using System.IO;
using UnityEditor;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>Кладёт файл с числами базы, если его ещё нет. Готовый не трогает: в нём правки автора.</summary>
    internal static class BaseSetup
    {
        private const string Place = "Assets/Base/Resources/BaseBook.asset";

        [MenuItem("Musou/База/Показать числа")]
        private static void Show()
        {
            Make();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<BaseBook>(Place);
        }

        /// <summary>Переписывает файл числами из кода. Правки автора пропадут: звать, только пока он его не трогал.</summary>
        internal static string Remake()
        {
            var fresh = ScriptableObject.CreateInstance<BaseBook>();
            fresh.name = "BaseBook";
            BaseBook book = AssetDatabase.LoadAssetAtPath<BaseBook>(Place);
            EditorUtility.CopySerialized(fresh, book);
            Object.DestroyImmediate(fresh);
            EditorUtility.SetDirty(book);
            AssetDatabase.SaveAssets();
            BaseArt.Build();
            return "переписан";
        }

        internal static string Make()
        {
            if (File.Exists(Place)) return "уже есть";
            Directory.CreateDirectory(Path.GetDirectoryName(Place));
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<BaseBook>(), Place);
            AssetDatabase.SaveAssets();
            return "создан";
        }
    }
}
