using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace BorrowGravity.Chapter2.EditorTools
{
    /// <summary>
    /// Chapter 1's PlayFromMenu makes Play always start at the main menu. When a Chapter 2 scene is open,
    /// Play starts that scene instead (Chapter 1 scenes still start at the main menu).
    /// Menu: BorrowGravity / Chapter 2 / Play Chapter 2 opens the Stage 2 scene and presses Play.
    /// Also runs that when Temp/ch2_play_request exists (so it can be started from outside the editor).
    /// </summary>
    [InitializeOnLoad]
    static class Ch2PlayMode
    {
        const string Chapter2Folder = "Assets/Scenes/Chapter2/";
        const string PlayRequest = "Temp/ch2_play_request";
        static double nextCheck;

        static Ch2PlayMode()
        {
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorApplication.update += Poll;
        }

        static void OnPlayMode(PlayModeStateChange s)
        {
            if (s == PlayModeStateChange.ExitingEditMode)
            {
                if (SceneManager.GetActiveScene().path.StartsWith(Chapter2Folder))
                    EditorSceneManager.playModeStartScene = null; // play the open Chapter 2 scene
            }
            else if (s == PlayModeStateChange.EnteredEditMode)
            {
                // back to Chapter 1's rule: Play starts at the main menu
                EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(global::BorrowGravity.EditorTools.GameBuilder.MenuPath);
            }
        }

        [MenuItem("BorrowGravity/Chapter 2/Play Chapter 2", priority = 101)]
        public static void PlayChapter2()
        {
            if (EditorApplication.isPlaying) return;
            if (!File.Exists(Chapter2Builder.ScenePath)) Chapter2Builder.Build();
            if (SceneManager.GetActiveScene().path != Chapter2Builder.ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(Chapter2Builder.ScenePath);
            }
            EditorSceneManager.playModeStartScene = null;
            EditorApplication.EnterPlaymode();
        }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < nextCheck) return;
            nextCheck = EditorApplication.timeSinceStartup + 2.0;
            if (!File.Exists(PlayRequest)) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            File.Delete(PlayRequest);
            PlayChapter2();
        }
    }
}
