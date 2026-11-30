using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;
namespace KingOrDeath.Mapping.Editor {
    public sealed class RockForgePostprocessor:AssetPostprocessor {
        void OnPreprocessTexture(){
            if(!assetPath.StartsWith("Assets/RockForge/"))return;var t=(TextureImporter)assetImporter;t.maxTextureSize=1024;t.mipmapEnabled=true;t.anisoLevel=4;t.textureCompression=TextureImporterCompression.CompressedHQ;
            if(assetPath.EndsWith("_N.png")){t.textureType=TextureImporterType.NormalMap;t.flipGreenChannel=false;t.sRGBTexture=false;}
            else {t.sRGBTexture=assetPath.EndsWith("_BC.png");if(assetPath.EndsWith("_MS.png"))t.alphaSource=TextureImporterAlphaSource.FromInput;}
        }
        void OnPreprocessModel(){if(!assetPath.StartsWith("Assets/RockForge/"))return;var m=(ModelImporter)assetImporter;m.globalScale=1;m.useFileScale=true;m.importAnimation=false;m.importCameras=false;m.importLights=false;m.materialImportMode=ModelImporterMaterialImportMode.None;m.importNormals=ModelImporterNormals.Import;m.importTangents=ModelImporterTangents.CalculateMikk;m.isReadable=true;}
    }
    public static class RockForgeImporter {
        [Serializable] public class Manifest {public Entry[] rocks;}
        [Serializable] public class Entry {public string name,shape;public int[] triangles;public float[] size;}
        public static GameObject[] Import(string folder){
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);var manifest=JsonUtility.FromJson<Manifest>(File.ReadAllText(folder+"/manifest.json"));
            Directory.CreateDirectory(folder+"/Materials");Directory.CreateDirectory(folder+"/Prefabs");AssetDatabase.Refresh();var result=new List<GameObject>();
            foreach(var entry in manifest.rocks){
                string prefix=folder+"/Textures/T_"+entry.name;var material=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=entry.name};
                material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(prefix+"_BC.png"));material.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(prefix+"_N.png"));material.SetTexture("_MetallicGlossMap",AssetDatabase.LoadAssetAtPath<Texture2D>(prefix+"_MS.png"));material.SetFloat("_Smoothness",1);material.SetFloat("_Metallic",0);material.EnableKeyword("_NORMALMAP");material.EnableKeyword("_METALLICSPECGLOSSMAP");
                string materialPath=folder+"/Materials/"+entry.name+".mat";var existing=AssetDatabase.LoadAssetAtPath<Material>(materialPath);if(existing){EditorUtility.CopySerialized(material,existing);Object.DestroyImmediate(material);material=existing;}else AssetDatabase.CreateAsset(material,materialPath);
                var model=AssetDatabase.LoadAssetAtPath<GameObject>(folder+"/Models/"+entry.name+".fbx");if(!model)throw new Exception("Rock model missing: "+entry.name);
                var root=(GameObject)PrefabUtility.InstantiatePrefab(model);root.name=entry.name;root.isStatic=true;var levels=new LOD[3];var all=root.GetComponentsInChildren<Renderer>();
                foreach(var r in all)r.sharedMaterial=material;
                for(int i=0;i<3;i++){
                    var renderers=all.Where(r=>r.name.EndsWith("_LOD"+i,StringComparison.Ordinal)).ToArray();if(renderers.Length==0)throw new Exception("Missing rock LOD "+i+" "+entry.name);
                    int triangles=renderers.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3);if(triangles>entry.triangles[i]+2)throw new Exception("Triangle budget import mismatch");levels[i]=new LOD(new[]{.18f,.03f,.006f}[i],renderers);
                }
                var lod=root.GetComponent<LODGroup>();if(!lod)lod=root.AddComponent<LODGroup>();lod.SetLODs(levels);lod.RecalculateBounds();lod.fadeMode=LODFadeMode.None;
                var bounds=levels[0].renderers[0].bounds;foreach(var r in levels[0].renderers)bounds.Encapsulate(r.bounds);
                foreach(var r in levels[2].renderers){var collider=r.gameObject.AddComponent<MeshCollider>();collider.sharedMesh=r.GetComponent<MeshFilter>().sharedMesh;collider.convex=false;}
                var obstacle=root.AddComponent<RockObstacle>();obstacle.footprint=new Vector2(bounds.size.x,bounds.size.z)*.85f;
                var resource=root.AddComponent<ResourceNode>();resource.resource=ResourceKind.Stone;resource.remaining=240;resource.reach=Mathf.Max(bounds.extents.x,bounds.extents.z);
                result.Add(PrefabUtility.SaveAsPrefabAsset(root,folder+"/Prefabs/"+entry.name+".prefab"));Object.DestroyImmediate(root);
            }AssetDatabase.SaveAssets();return result.ToArray();
        }
        public static void BuildOverlay(){
            var prefabs=AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/RockForge/Generated"}).Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<GameObject>).Where(p=>p&&p.GetComponent<RockObstacle>()).OrderBy(p=>p.name).ToArray();if(prefabs.Length==0)throw new Exception("Generate rocks first");
            string restore=SceneManager.GetActiveScene().path;var entries=new List<RockOverlayCatalog.Placement>();
            foreach(string scene in new[]{"Frontier","StoneFord"}){
                EditorSceneManager.OpenScene("Assets/_Game/Scenes/"+scene+".unity");
                TerrainRecovery.BindMissing(SceneManager.GetActiveScene());
                var terrain=SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Terrain>(true)).FirstOrDefault(t=>t.terrainData);
                if(!terrain)throw new Exception("Missing terrain in "+scene+" roots: "+string.Join(",",SceneManager.GetActiveScene().GetRootGameObjects().Select(g=>g.name)));
                var data=terrain.terrainData;
                var level=Object.FindAnyObjectByType<Level>();
                if(!level)throw new Exception("Missing Level in "+scene);
                var random=new System.Random(scene=="Frontier"?329:330);
                var alpha=data.GetAlphamaps(0,0,data.alphamapWidth,data.alphamapHeight);
                int rockLayer=Array.FindIndex(data.terrainLayers,t=>t&&t.name.Equals("rock",StringComparison.OrdinalIgnoreCase));
                var occupied=Object.FindObjectsByType<Collider>().Where(c=>!(c is TerrainCollider)).Select(c=>c.bounds).ToArray();var accepted=new List<Vector3>();
                for(int attempt=0;attempt<8000&&accepted.Count<48;attempt++){
                    float u=.06f+(float)random.NextDouble()*.88f,v=.06f+(float)random.NextDouble()*.88f;var p=terrain.transform.position+new Vector3(u*data.size.x,0,v*data.size.z);p.y=terrain.SampleHeight(p)+terrain.transform.position.y;
                    if(p.y<level.waterLevel+.7f||data.GetSteepness(u,v)>34)continue;
                    if(rockLayer>=0&&alpha[Mathf.Min((int)(v*data.alphamapHeight),data.alphamapHeight-1),Mathf.Min((int)(u*data.alphamapWidth),data.alphamapWidth-1),rockLayer]<.32f)continue;
                    if(occupied.Any(b=>b.SqrDistance(p)<36)||accepted.Any(a=>Vector3.Distance(a,p)<8))continue;
                    bool tree=false;foreach(var t in data.treeInstances)if(Vector3.Distance(terrain.transform.position+Vector3.Scale(t.position,data.size),p)<4){tree=true;break;}if(tree)continue;
                    var prefab=prefabs[random.Next(prefabs.Length)];float scale=.8f+(float)random.NextDouble()*.45f;
                    accepted.Add(p);entries.Add(new RockOverlayCatalog.Placement{scene=scene,prefab=prefab,position=p-Vector3.up*.12f,yaw=(float)random.NextDouble()*360,scale=scale});
                }
            }
            Directory.CreateDirectory("Assets/MapAuthoring/Resources");AssetDatabase.Refresh();string path="Assets/MapAuthoring/Resources/RockForgeOverlay.asset";var catalog=AssetDatabase.LoadAssetAtPath<RockOverlayCatalog>(path);if(!catalog){catalog=ScriptableObject.CreateInstance<RockOverlayCatalog>();AssetDatabase.CreateAsset(catalog,path);}catalog.placements=entries.ToArray();EditorUtility.SetDirty(catalog);AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Docs/RockForge");File.WriteAllText("Docs/RockForge/GameOverlay.txt","Additive placements; original scenes unchanged.\n"+string.Join("\n",entries.GroupBy(e=>e.scene).Select(g=>g.Key+": "+g.Count())));
            if(!string.IsNullOrEmpty(restore))EditorSceneManager.OpenScene(restore);
        }
    }
}
