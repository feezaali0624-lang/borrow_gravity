using System.IO;
using UnityEditor;

namespace BorrowGravity.Chapter2.EditorTools
{
    /// <summary>
    /// Lets the scene be (re)built from outside the editor: if Temp/ch2_build_request exists when scripts reload
    /// (or within a few seconds after), the Chapter 2 builder runs once and the request file is removed.
    /// Same result as the menu BorrowGravity / Chapter 2 / Build Station Scene.
    /// </summary>
    [InitializeOnLoad]
    static class Ch2AutoBuild
    {
        const string Request = "Temp/ch2_build_request";
        static double nextCheck;

        static Ch2AutoBuild()
        {
            EditorApplication.update += Poll;
        }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < nextCheck) return;
            nextCheck = EditorApplication.timeSinceStartup + 2.0;
            if (!File.Exists(Request)) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            File.Delete(Request);
            UnityEngine.Debug.Log("[Chapter2] Build request found, building the Chapter 2 Stage 2 scene...");
            Chapter2Builder.Build();
        }
    }
}
