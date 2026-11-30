using UnityEditor;
using UnityEngine;
namespace KingOrDeath.Mapping.Editor {
    [InitializeOnLoad] public static class VegetationWindPreview {
        static double next;public static bool Enabled=true;public static bool Capturing;
        static VegetationWindPreview(){EditorApplication.update+=Tick;EditorApplication.playModeStateChanged+=s=>Shader.SetGlobalFloat("_KODWindPreview",0);AssemblyReloadEvents.beforeAssemblyReload+=()=>Shader.SetGlobalFloat("_KODWindPreview",0);}
        static void Tick(){
            if(EditorApplication.isPlayingOrWillChangePlaymode||Capturing)return;
            if(EditorApplication.timeSinceStartup<next)return;next=EditorApplication.timeSinceStartup+1/25.0;
            Shader.SetGlobalFloat("_KODWindPreview",1);Shader.SetGlobalFloat("_KODWindTime",Enabled?(float)EditorApplication.timeSinceStartup:0);
            if(Enabled&&!Application.isBatchMode)SceneView.RepaintAll();
        }
    }
}
