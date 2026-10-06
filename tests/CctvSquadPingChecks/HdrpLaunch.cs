using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
public static class CctvSquadPingHdrpLaunch {
 public static void Run(){
  PlayerSettings.colorSpace=ColorSpace.Linear;
  EnsureTag("DoNotSet");
  var pipeline=AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>("Assets/CctvPingPipeline.asset");if(pipeline==null){pipeline=ScriptableObject.CreateInstance<HDRenderPipelineAsset>();AssetDatabase.CreateAsset(pipeline,"Assets/CctvPingPipeline.asset");}
  GraphicsSettings.defaultRenderPipeline=pipeline;QualitySettings.renderPipeline=pipeline;
  var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);new GameObject("Run6 HDRP checks").AddComponent<CctvSquadPingHdrpChecks>();EditorSceneManager.SaveScene(scene,"Assets/CctvPingHdrpFixture.unity");AssetDatabase.SaveAssets();EditorApplication.isPlaying=true;
 }
    static void EnsureTag(string name)
    {
        var manager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty tags = manager.FindProperty("tags");
        for (int i = 0; i < tags.arraySize; i++)
            if (tags.GetArrayElementAtIndex(i).stringValue == name) return;
        int index = tags.arraySize;
        tags.InsertArrayElementAtIndex(index);
        tags.GetArrayElementAtIndex(index).stringValue = name;
        manager.ApplyModifiedPropertiesWithoutUndo();
    }
}
