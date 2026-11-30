using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
namespace KingOrDeath.Mapping.Editor {
    // The upstream binary TerrainData files have lost bytes through *.asset text normalization.
    // Reconstruct separately using only the original pure terrain routines, never the destructive Build methods.
    public static class TerrainRecovery {
        const string Root="Assets/MapAuthoring/RecoveredTerrain";
        const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Static;
        public static void Prepare(){
            Directory.CreateDirectory(Root);AssetDatabase.Refresh();
            foreach(string name in new[]{"Frontier","StoneFord"}){
                string source="Assets/_Game/Levels/"+name+"/"+name+"_Terrain.asset";
                var bytes=File.ReadAllBytes(source);long declared=0;for(int i=24;i<32;i++)declared=(declared<<8)|bytes[i];
                if(declared==bytes.LongLength)continue;
                string path=Root+"/"+name+".asset";if(AssetDatabase.LoadAssetAtPath<TerrainData>(path))continue;
                bool frontier=name=="Frontier";float size=frontier?192:256;var origin=new Vector3(-size/2,-8,-size/2);
                var type=frontier?typeof(KingOrDeath.Editor.FrontierBuilder):typeof(KingOrDeath.Editor.LevelBuilder);
                var height=(Func<Vector3,float>)Delegate.CreateDelegate(typeof(Func<Vector3,float>),type.GetMethod("Height",Flags));
                var data=new TerrainData{heightmapResolution=513,alphamapResolution=512,baseMapResolution=1024,size=new Vector3(size,40,size)};
                var values=new float[513,513];for(int z=0;z<513;z++)for(int x=0;x<513;x++)values[z,x]=Mathf.Clamp01((height(origin+new Vector3(x*size/512,8,z*size/512))+8)/40);
                data.SetHeights(0,0,values);AssetDatabase.CreateAsset(data,path);
                data.terrainLayers=new[]{"grass",frontier?"flowers":"meadow","dirt","road","rock","sand","forest","field"}.Select(n=>AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/_Game/Art/Terrain/"+n+".terrainlayer")).ToArray();
                var oldRandom=UnityEngine.Random.state;try{UnityEngine.Random.InitState(frontier?1739:2207);type.GetMethod("Paint",Flags).Invoke(null,new object[]{data,origin});type.GetMethod("PlantTrees",Flags).Invoke(null,new object[]{data,origin});}finally{UnityEngine.Random.state=oldRandom;}
                EditorUtility.SetDirty(data);AssetDatabase.SaveAssets();
                Directory.CreateDirectory("Docs/MapEditor");File.AppendAllText("Docs/MapEditor/TerrainRecovery.txt",name+": source "+bytes.LongLength+" bytes, header "+declared+". Reconstructed from original Height/Paint/PlantTrees into "+path+"; source unchanged. This is a procedural reconstruction, not a byte-exact recovery of potential hand edits.\n");
            }
        }
        public static Terrain BindMissing(Scene scene){
            var terrains=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Terrain>(true)).ToArray();
            foreach(var terrain in terrains)if(!terrain.terrainData){
                var data=AssetDatabase.LoadAssetAtPath<TerrainData>(Root+"/"+scene.name+".asset");
                if(!data)throw new Exception("Terrain recovery is unavailable for "+scene.name);
                terrain.terrainData=data;var collider=terrain.GetComponent<TerrainCollider>();if(collider)collider.terrainData=data;
            }
            return terrains.FirstOrDefault();
        }
    }
    // Unity processes temporary scene copies for a build; the saved source scenes are never changed.
    public sealed class RecoveredTerrainBuildStep:IProcessSceneWithReport {
        public int callbackOrder=>0;
        public void OnProcessScene(Scene scene,BuildReport report){if(report!=null&&(scene.name=="Frontier"||scene.name=="StoneFord"))TerrainRecovery.BindMissing(scene);}
    }
}
