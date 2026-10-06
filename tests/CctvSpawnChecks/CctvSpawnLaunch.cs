using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// -executeMethod entry: an empty scene with the play-mode driver, then play mode. The driver reads its inputs
// from the command line and ends the editor with EditorApplication.Exit.
public static class CctvSpawnLaunch
{
    public static void Run()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("CctvSpawnFixture").AddComponent<CctvSpawnFixture>();
        EditorSceneManager.SaveScene(scene, "Assets/CctvSpawnFixture.unity");
        AssetDatabase.SaveAssets();
        EditorApplication.isPlaying = true;
    }
}
