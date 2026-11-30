using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;
namespace KingOrDeath.Mapping.Editor {
    public static class MapFiles {
        public const string Root="Assets/UserMaps";
        public static bool Editable(Terrain t)=>t&&SceneManager.GetActiveScene().path.StartsWith(Root+"/",StringComparison.Ordinal)&&AssetDatabase.GetAssetPath(t.terrainData).StartsWith(Root+"/",StringComparison.Ordinal);
        public static string NewFolder(string name){
            Directory.CreateDirectory(Root);name=string.Concat(name.Select(c=>char.IsLetterOrDigit(c)||c=='_'||c=='-'?c:'_'));if(string.IsNullOrWhiteSpace(name))name="NewMap";
            string path=AssetDatabase.GenerateUniqueAssetPath(Root+"/"+name);Directory.CreateDirectory(path);AssetDatabase.Refresh();return path;
        }
        public static void CloneTerrain(Terrain terrain,string folder,int index){
            var original=terrain.terrainData;var alpha=original.GetAlphamaps(0,0,original.alphamapWidth,original.alphamapHeight);var data=Object.Instantiate(original);data.name="Terrain_"+index;AssetDatabase.CreateAsset(data,folder+"/"+data.name+".asset");
            var layers=data.terrainLayers;for(int i=0;i<layers.Length;i++)if(layers[i]){string label=layers[i].name;layers[i]=Object.Instantiate(layers[i]);layers[i].name=label;AssetDatabase.CreateAsset(layers[i],folder+"/Layer_"+index+"_"+i+"_"+label+".terrainlayer");}data.terrainLayers=layers;
            terrain.terrainData=data;var collider=terrain.GetComponent<TerrainCollider>();if(collider)collider.terrainData=data;
            // Recreate control textures as subassets of the new TerrainData after assigning copied layers.
            data.SetAlphamaps(0,0,alpha);
            if(terrain.materialTemplate){var material=Object.Instantiate(terrain.materialTemplate);material.name="Terrain_Material_"+index;material.DisableKeyword("_TERRAIN_BLEND_HEIGHT");if(material.HasProperty("_EnableHeightBlend"))material.SetFloat("_EnableHeightBlend",0);AssetDatabase.CreateAsset(material,folder+"/"+material.name+".mat");terrain.materialTemplate=material;}
            EditorUtility.SetDirty(data);
        }
        public static Terrain CopyScene(string template,string name){
            if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return null;
            if(!string.IsNullOrEmpty(template))EditorSceneManager.OpenScene(template);
            TerrainRecovery.BindMissing(SceneManager.GetActiveScene());
            string folder=NewFolder(name);var scene=SceneManager.GetActiveScene();string sourceName=scene.name;
            int index=0;foreach(var terrain in Object.FindObjectsByType<Terrain>())CloneTerrain(terrain,folder,index++);
            // Per-scene volume profiles can be safely adjusted without touching the template assets.
            foreach(var volume in Object.FindObjectsByType<UnityEngine.Rendering.Volume>())if(volume.sharedProfile){
                var copy=Object.Instantiate(volume.sharedProfile);copy.components.Clear();AssetDatabase.CreateAsset(copy,AssetDatabase.GenerateUniqueAssetPath(folder+"/Volume.asset"));
                foreach(var component in volume.sharedProfile.components){var clone=Object.Instantiate(component);copy.components.Add(clone);AssetDatabase.AddObjectToAsset(clone,copy);}volume.sharedProfile=copy;
            }
            var overlay=Resources.Load<RockOverlayCatalog>("RockForgeOverlay");if(overlay)foreach(var entry in overlay.placements)if(entry.scene==sourceName&&entry.prefab){var rock=(GameObject)PrefabUtility.InstantiatePrefab(entry.prefab);rock.transform.SetPositionAndRotation(entry.position,Quaternion.Euler(0,entry.yaw,0));rock.transform.localScale=Vector3.one*entry.scale;rock.AddComponent<MapPlacedObject>().sourceAsset=AssetDatabase.GetAssetPath(entry.prefab);}
            var vegetation=Resources.Load<VegetationCatalog>("VegetationOverlay");if(vegetation)foreach(var entry in vegetation.placements)if(entry.scene==sourceName&&entry.prefab){var bush=(GameObject)PrefabUtility.InstantiatePrefab(entry.prefab);bush.transform.SetPositionAndRotation(entry.position,Quaternion.Euler(0,entry.yaw,0));bush.transform.localScale=Vector3.one*entry.scale;bush.AddComponent<MapPlacedObject>().sourceAsset=AssetDatabase.GetAssetPath(entry.prefab);}
            EditorSceneManager.SaveScene(scene,folder+"/"+Path.GetFileName(folder)+".unity");AssetDatabase.SaveAssets();return Object.FindAnyObjectByType<Terrain>();
        }
        public static Terrain Empty(string name,int metres){
            if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return null;
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects,NewSceneMode.Single);string folder=NewFolder(name);
            var data=new TerrainData{heightmapResolution=513,alphamapResolution=512,size=new Vector3(metres,128,metres)};
            var heights=new float[513,513];for(int z=0;z<513;z++)for(int x=0;x<513;x++)heights[z,x]=.08f;data.SetHeights(0,0,heights);
            AssetDatabase.CreateAsset(data,folder+"/Terrain.asset");var terrain=Terrain.CreateTerrainGameObject(data).GetComponent<Terrain>();terrain.name="Editable landscape";
            var source=new[]{"grass_meadow","path_trodden","cliff_rock","grass_dry","gravel"}.Select(n=>AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/StrategyEnv/Generated/TerrainLayers/"+n+".terrainlayer")).Where(t=>t).ToArray();
            for(int i=0;i<source.Length;i++){source[i]=Object.Instantiate(source[i]);AssetDatabase.CreateAsset(source[i],folder+"/Layer_"+i+".terrainlayer");}data.terrainLayers=source;
            var shader=Shader.Find("Universal Render Pipeline/Terrain/Lit");var material=new Material(shader);material.DisableKeyword("_TERRAIN_BLEND_HEIGHT");AssetDatabase.CreateAsset(material,folder+"/Terrain.mat");terrain.materialTemplate=material;
            var level=new GameObject("Map settings").AddComponent<Level>();level.terrain=terrain;level.bounds=new Rect(0,0,metres,metres);level.cameraHome=new Vector3(metres*.5f,10,metres*.5f);
            Camera.main.transform.SetPositionAndRotation(level.cameraHome+new Vector3(-45,60,-65),Quaternion.Euler(40,35,0));
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(),folder+"/"+Path.GetFileName(folder)+".unity");AssetDatabase.SaveAssets();return terrain;
        }
        public static void Save(){var scene=SceneManager.GetActiveScene();if(!scene.path.StartsWith(Root+"/",StringComparison.Ordinal))return;foreach(var t in Object.FindObjectsByType<Terrain>())t.terrainData.SyncHeightmap();EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();}
    }
}
