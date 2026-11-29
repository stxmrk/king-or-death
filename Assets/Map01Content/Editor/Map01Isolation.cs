using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;
using UnityEditor.SceneManagement;
using Object=UnityEngine.Object;
namespace Map01Presentation.Editor {
    public static class Map01Isolation {
        const string Scene="Assets/Map01Content/Scenes/Map01.unity";
        [MenuItem("KING OR DEATH/Map01/Open separate environment")]
        public static void Open(){if(EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())EditorSceneManager.OpenScene(Scene);}
        public static void Prepare(){
            EditorSceneManager.OpenScene(Scene);
            foreach(var doc in Object.FindObjectsByType<UIDocument>())Object.DestroyImmediate(doc.gameObject);
            foreach(var component in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                if(component&&component.GetType().Namespace!=null&&component.GetType().Namespace.StartsWith("KingOrDeath"))Object.DestroyImmediate(component);
            int removed=0;foreach(var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,FindObjectsSortMode.None))removed+=GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
            foreach(var animator in Object.FindObjectsByType<Animator>())animator.enabled=false;
            var camera=Camera.main;var terrain=Object.FindAnyObjectByType<Terrain>();
            if(!camera||!terrain)throw new Exception("Map01 camera or terrain missing");
            var view=camera.GetComponent<Map01Camera>();if(!view)view=camera.gameObject.AddComponent<Map01Camera>();view.terrain=terrain;view.ApplyPose();
            var data=terrain.terrainData;
            if(data.terrainLayers.Length!=19||data.heightmapResolution!=1025)throw new Exception("Terrain import mismatch");
            foreach(var layer in data.terrainLayers)if(!layer||!layer.diffuseTexture||!layer.normalMapTexture||!layer.maskMapTexture)throw new Exception("Missing terrain texture");
            int renderers=0;foreach(var renderer in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include,FindObjectsSortMode.None)){
                if(renderer is ParticleSystemRenderer||renderer is LineRenderer)continue;
                foreach(var mat in renderer.sharedMaterials)if(!mat||!mat.shader||mat.shader.name=="Hidden/InternalErrorShader")throw new Exception("Missing material: "+renderer.name);
                renderers++;
            }
            foreach(var filter in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include,FindObjectsSortMode.None))if(!filter.sharedMesh)throw new Exception("Missing mesh: "+filter.name);
            foreach(var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,FindObjectsSortMode.None))if(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)>0)throw new Exception("Missing script: "+t.name);
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(),Scene);AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Docs/Integration");
            var rt=new RenderTexture(1600,900,24);camera.targetTexture=rt;camera.Render();camera.Render();RenderTexture.active=rt;var image=new Texture2D(1600,900,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1600,900),0,0);image.Apply();File.WriteAllBytes("Docs/Integration/Map01-Isolated.png",image.EncodeToPNG());camera.targetTexture=null;RenderTexture.active=null;Object.DestroyImmediate(image);Object.DestroyImmediate(rt);
            File.WriteAllText("Docs/Integration/StaticImport.txt",$"Map01 standalone environment, GitHub base ae4e7fc.\n19 terrain layers, 1025 height resolution, {renderers} renderers checked.\nMaterials, meshes and script references: valid.\nObsolete missing components removed during conversion: {removed}.\nNo game scripts, game HUD or obsolete gameplay loop in this scene.\nNo Play mode or simulations executed.\n");
            Debug.Log("MAP01 ADDITIVE IMPORT VERIFIED");
        }
    }
}
