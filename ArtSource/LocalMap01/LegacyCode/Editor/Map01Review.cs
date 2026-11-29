using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using StrategyEnv;
using Object=UnityEngine.Object;
namespace KingOrDeath.Editor {
    public static class Map01Review {
        public static void Finish(){
            Map01Installer.Build();
            Validate();
            PrototypeBuilder.BuildWindows();
        }
        public static void Validate(){
            EditorSceneManager.OpenScene("Assets/_Game/Scenes/Prototype_01.unity");
            var world=Object.FindAnyObjectByType<TerrainWorld>();if(!world)throw new Exception("Missing terrain integration");world.query.Init();
            var data=world.query.terrain.terrainData;int n=data.heightmapResolution;
            var raw=File.ReadAllBytes("Assets/StrategyEnv/Maps/Map01/Map01_height_1025.raw");var heights=data.GetHeights(0,0,n,n);float error=0;
            for(int z=0;z<n;z++)for(int x=0;x<n;x++){int i=(z*n+x)*2;float expected=(raw[i]|raw[i+1]<<8)/65535f;error=Mathf.Max(error,Mathf.Abs(heights[z,x]-expected)*data.size.y);}
            if(error>.003f)throw new Exception("Terrain heights changed: "+error);
            if(data.terrainLayers.Length!=19)throw new Exception("Missing terrain layers");
            foreach(var layer in data.terrainLayers)if(!layer.diffuseTexture||!layer.normalMapTexture||!layer.maskMapTexture)throw new Exception("Incomplete terrain layer "+layer.name);
            var modelPaths=Directory.GetFiles("Assets/StrategyEnv/Models","*.obj",SearchOption.AllDirectories);
            foreach(var path in modelPaths){var model=AssetDatabase.LoadAssetAtPath<GameObject>(path.Replace('\\','/'));if(!model||model.GetComponentsInChildren<MeshFilter>().Any(f=>!f.sharedMesh))throw new Exception("Model import failed: "+path);}
            var house=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/StrategyEnv/Generated/Prefabs/Buildings/House_Peasant.prefab");
            var materials=house.GetComponentsInChildren<Renderer>().SelectMany(r=>r.sharedMaterials).Where(m=>m).Select(m=>m.name).Distinct().ToArray();
            if(materials.Length!=5)throw new Exception("House needs five materials, found "+materials.Length);
            foreach(var go in Object.FindObjectsByType<Transform>())if(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go.gameObject)>0)throw new Exception("Missing script: "+go.name);
            if(Object.FindAnyObjectByType<BuildGrid>()||Object.FindAnyObjectByType<BuildingPlacer>())throw new Exception("Grid placement must not be active");
            int checkedSites=0;foreach(var building in Object.FindObjectsByType<Building>()){
                if(!TerrainWorld.BuildSurface(building.transform.position,building.footprint,building.transform.eulerAngles.y,out _,out var reason))throw new Exception("Invalid foundation: "+building.name+": "+reason);
                checkedSites++;
            }
            var cam=Camera.main;if(cam.orthographic||cam.transform.eulerAngles.y<1)throw new Exception("RTS perspective missing");
            File.AppendAllText("Docs/Map01StaticValidation.txt",$"Imported OBJ models: {modelPaths.Length}; house material groups: {string.Join(", ",materials)}.\nAll 19 terrain layers have albedo, normal and mask.\nHeightmap max quantization error: {error:F6} m; no flattening.\nValid saved building foundations: {checkedSites}; missing scripts: 0; grid placement components: 0.\nPerspective camera confirmed.\nNo Play mode, gameplay or performance simulations executed.\n");
            Debug.Log("MAP01 STATIC VALIDATION PASSED");
        }
    }
}
