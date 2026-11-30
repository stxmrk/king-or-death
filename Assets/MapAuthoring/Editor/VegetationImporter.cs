using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
namespace KingOrDeath.Mapping.Editor {
    public sealed class BushTextureImporter:AssetPostprocessor {
        void OnPreprocessTexture(){if(!assetPath.StartsWith("Assets/VegetationV2/Textures/"))return;var t=(TextureImporter)assetImporter;t.textureType=TextureImporterType.Default;t.sRGBTexture=true;t.alphaSource=TextureImporterAlphaSource.FromInput;t.alphaIsTransparency=true;t.mipmapEnabled=true;t.mipMapsPreserveCoverage=true;t.alphaTestReferenceValue=.4f;t.wrapMode=TextureWrapMode.Clamp;t.filterMode=FilterMode.Trilinear;t.anisoLevel=4;t.maxTextureSize=512;t.textureCompression=TextureImporterCompression.CompressedHQ;}
    }
    public static class VegetationImporter {
        const string Root="Assets/VegetationV2";
        const string Source="ArtSource/StrategyEnv/Update3/Original/Assets/StrategyMapEnv/Vegetation/Meshes";
        [Serializable] class MeshData { public string name,texture;public float[] vertices,normals,uv,colors;public int[] triangles; }
        static readonly List<string> report=new List<string>();
        static Mesh MakeMesh(MeshData source){
            int count=source.vertices.Length/3;if(source.normals.Length!=count*3||source.uv.Length!=count*2||source.colors.Length!=count*4||source.triangles.Any(i=>i<0||i>=count))throw new Exception("Invalid vegetation mesh: "+source.name);
            var v=new Vector3[count];var n=new Vector3[count];var uv=new Vector2[count];var color=new Color[count];
            for(int i=0;i<count;i++){v[i]=new Vector3(source.vertices[i*3],source.vertices[i*3+1],source.vertices[i*3+2]);n[i]=new Vector3(source.normals[i*3],source.normals[i*3+1],source.normals[i*3+2]);uv[i]=new Vector2(source.uv[i*2],source.uv[i*2+1]);color[i]=new Color(source.colors[i*4],source.colors[i*4+1],source.colors[i*4+2],source.colors[i*4+3]);if(!float.IsFinite(v[i].sqrMagnitude))throw new Exception("Non-finite vegetation vertex");}
            var mesh=new Mesh{name=source.name,vertices=v,normals=n,uv=uv,colors=color,triangles=source.triangles};mesh.RecalculateBounds();var bounds=mesh.bounds;bounds.Expand(new Vector3(1.8f,.8f,1.8f));mesh.bounds=bounds;
            string path=Root+"/Meshes/"+source.name+".asset";var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(old){EditorUtility.CopySerialized(mesh,old);Object.DestroyImmediate(mesh);mesh=old;}else AssetDatabase.CreateAsset(mesh,path);
            report.Add(source.name+": "+count+" vertices, "+source.triangles.Length/3+" triangles, vertex AO/phase/flutter/sway retained.");return mesh;
        }
        public static GameObject[] Import(){
            foreach(var dir in new[]{"Meshes","Materials","Prefabs"})Directory.CreateDirectory(Root+"/"+dir);AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var shader=Shader.Find("KingOrDeath/VegetationWind");if(!shader||ShaderUtil.ShaderHasError(shader))throw new Exception("Vegetation shader failed compilation");
            var meshes=Directory.GetFiles(Source,"*.json").Select(p=>JsonUtility.FromJson<MeshData>(File.ReadAllText(p))).ToDictionary(m=>m.name);var prefabs=new List<GameObject>();
            foreach(var entry in meshes.Values.Where(m=>m.name.EndsWith("_LOD0")).OrderBy(m=>m.name)){
                string name=entry.name.Substring(0,entry.name.Length-5);var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/"+entry.texture+".png");if(!texture)throw new Exception("Missing bush texture: "+entry.texture);
                string mp=Root+"/Materials/"+name+".mat";var material=AssetDatabase.LoadAssetAtPath<Material>(mp);if(!material){material=new Material(shader);AssetDatabase.CreateAsset(material,mp);}material.shader=shader;material.SetTexture("_BaseMap",texture);material.SetColor("_BaseColor",new Color(.72f,.78f,.68f,1));material.SetFloat("_Cutoff",.4f);material.SetFloat("_WindStrength",.85f);material.SetFloat("_WindSpeed",1);material.SetFloat("_FlutterStrength",.7f);material.SetFloat("_Ambient",.08f);EditorUtility.SetDirty(material);
                var root=new GameObject(name);var levels=new LOD[2];for(int i=0;i<2;i++){var data=meshes[name+"_LOD"+i];var child=new GameObject("LOD"+i);child.transform.SetParent(root.transform,false);child.AddComponent<MeshFilter>().sharedMesh=MakeMesh(data);var renderer=child.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.TwoSided;renderer.receiveShadows=true;levels[i]=new LOD(i==0?.055f:.004f,new[]{renderer});}
                var group=root.AddComponent<LODGroup>();group.SetLODs(levels);group.RecalculateBounds();prefabs.Add(PrefabUtility.SaveAsPrefabAsset(root,Root+"/Prefabs/"+name+".prefab"));Object.DestroyImmediate(root);
            }AssetDatabase.SaveAssets();if(prefabs.Count!=10)throw new Exception("Expected all ten bush variants");return prefabs.ToArray();
        }
        static RockOverlayCatalog.Placement[] Scatter(string scene,GameObject[] prefabs,int target){
            var terrain=Object.FindAnyObjectByType<Terrain>();var data=terrain.terrainData;var origin=terrain.transform.position;var level=Object.FindAnyObjectByType<Level>();float water=level?level.waterLevel:0;var random=new System.Random(scene=="Frontier"?301130:301131);
            Physics.SyncTransforms();var obstacles=Object.FindObjectsByType<Collider>().Where(c=>!(c is TerrainCollider)).Select(c=>c.bounds).ToArray();
            var rocks=Resources.Load<RockOverlayCatalog>("RockForgeOverlay");var rockPoints=rocks?rocks.placements.Where(p=>p.scene==scene).Select(p=>p.position).ToArray():Array.Empty<Vector3>();
            var weights=data.GetAlphamaps(0,0,data.alphamapWidth,data.alphamapHeight);var accepted=new List<RockOverlayCatalog.Placement>();
            var trees=data.treeInstances.Select(t=>origin+Vector3.Scale(t.position,data.size)).ToArray();
            for(int attempt=0;attempt<target*90&&accepted.Count<target;attempt++){
                float x=4+(float)random.NextDouble()*(data.size.x-8),z=4+(float)random.NextDouble()*(data.size.z-8);float u=x/data.size.x,v=z/data.size.z;var p=origin+new Vector3(x,0,z);p.y=terrain.SampleHeight(p)+origin.y;
                if(p.y<water+.8f||data.GetSteepness(u,v)>26)continue;
                int ax=Mathf.Min((int)(u*data.alphamapWidth),data.alphamapWidth-1),az=Mathf.Min((int)(v*data.alphamapHeight),data.alphamapHeight-1);
                if(weights[az,ax,3]>.12f||weights[az,ax,7]>.2f||weights[az,ax,4]>.7f)continue;
                float cluster=Mathf.PerlinNoise(p.x*.035f+12,p.z*.035f+31);if(cluster<.43f&&random.NextDouble()>.09)continue;
                if(obstacles.Any(b=>b.SqrDistance(p)<4)||rockPoints.Any(q=>(q-p).sqrMagnitude<12)||trees.Any(q=>new Vector2(q.x-p.x,q.z-p.z).sqrMagnitude<2.2f)||accepted.Any(q=>(q.position-p).sqrMagnitude<6.25f))continue;
                int index=random.Next(prefabs.Length);if(prefabs[index].name.Contains("autumn")&&random.NextDouble()<.7)index=Array.FindIndex(prefabs,a=>a.name=="v2_round_lush");
                accepted.Add(new RockOverlayCatalog.Placement{scene=scene,prefab=prefabs[index],position=p-Vector3.up*.025f,yaw=(float)random.NextDouble()*360,scale=.8f+(float)random.NextDouble()*.55f});
            }report.Add(scene+": "+accepted.Count+" bushes; water, roads, fields, slope, buildings, rocks and spacing filtered.");if(accepted.Count<target*.7f)throw new Exception("Too few valid bush placements in "+scene);return accepted.ToArray();
        }
        public static void Install(){
            report.Clear();var prefabs=Import();var entries=new List<RockOverlayCatalog.Placement>();
            foreach(var scene in new[]{"Frontier","StoneFord"}){EditorSceneManager.OpenScene("Assets/_Game/Scenes/"+scene+".unity");TerrainRecovery.BindMissing(SceneManager.GetActiveScene());entries.AddRange(Scatter(scene,prefabs,scene=="Frontier"?360:520));}
            string cp="Assets/MapAuthoring/Resources/VegetationOverlay.asset";var catalog=AssetDatabase.LoadAssetAtPath<VegetationCatalog>(cp);if(!catalog){catalog=ScriptableObject.CreateInstance<VegetationCatalog>();AssetDatabase.CreateAsset(catalog,cp);}catalog.placements=entries.ToArray();EditorUtility.SetDirty(catalog);AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(File.ReadAllText("Docs/MapEditor/WorkspacePath.txt").Trim());
            if(!GameObject.Find("Vegetation v2")){var parent=new GameObject("Vegetation v2");foreach(var entry in Scatter("Frontier",prefabs,360)){var go=(GameObject)PrefabUtility.InstantiatePrefab(entry.prefab,parent.transform);go.transform.SetPositionAndRotation(entry.position,Quaternion.Euler(0,entry.yaw,0));go.transform.localScale=Vector3.one*entry.scale;go.AddComponent<MapPlacedObject>().sourceAsset=AssetDatabase.GetAssetPath(entry.prefab);}}
            MapFiles.Save();
            Directory.CreateDirectory("Docs/Vegetation");File.WriteAllLines("Docs/Vegetation/Validation.txt",report.Concat(new[]{"No Play Mode or gameplay simulations executed."}));
            CaptureGallery(prefabs);EditorSceneManager.OpenScene(File.ReadAllText("Docs/MapEditor/WorkspacePath.txt").Trim());
            var camera=Camera.main;camera.transform.position=new Vector3(-85,95,-95);camera.transform.LookAt(Vector3.zero);Capture(camera,"Docs/Vegetation/Workshop.png");
            KingOrDeath.Editor.PrototypeBuilder.BuildWindows();Debug.Log("VEGETATION V2 IMPORT AND BUILD PASSED");
        }
        static void CaptureGallery(GameObject[] prefabs){
            VegetationWindPreview.Capturing=true;try{
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);var sun=new GameObject("Sun").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=.9f;sun.transform.rotation=Quaternion.Euler(42,-35,0);sun.shadows=LightShadows.Soft;RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.3f,.32f,.35f);RenderSettings.fog=false;
                var floor=GameObject.CreatePrimitive(PrimitiveType.Plane);floor.transform.localScale=new Vector3(2,1,1);var mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));mat.SetColor("_BaseColor",new Color(.23f,.28f,.18f));floor.GetComponent<Renderer>().sharedMaterial=mat;
                for(int i=0;i<prefabs.Length;i++){var go=(GameObject)PrefabUtility.InstantiatePrefab(prefabs[i]);go.transform.position=new Vector3(-6+(i%5)*3,0,(i/5)*3);go.GetComponent<LODGroup>().ForceLOD(0);}
                var camera=new GameObject("Camera").AddComponent<Camera>();camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.13f,.18f,.22f);camera.transform.position=new Vector3(1,9,-13);camera.transform.LookAt(new Vector3(0,.6f,1.5f));camera.fieldOfView=48;Shader.SetGlobalFloat("_KODWindPreview",1);Shader.SetGlobalFloat("_KODWindTime",0);Capture(camera,"Docs/Vegetation/Bushes.png");Shader.SetGlobalFloat("_KODWindTime",1.5f);Capture(camera,"Docs/Vegetation/BushesWind.png");Object.DestroyImmediate(mat);
            }finally{Shader.SetGlobalFloat("_KODWindPreview",0);VegetationWindPreview.Capturing=false;}
        }
        public static void Polish(){
            foreach(var guid in AssetDatabase.FindAssets("t:Material",new[]{Root+"/Materials"})){var material=AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));material.SetColor("_BaseColor",new Color(.72f,.78f,.68f,1));EditorUtility.SetDirty(material);}AssetDatabase.SaveAssets();
            var prefabs=AssetDatabase.FindAssets("t:Prefab",new[]{Root+"/Prefabs"}).Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<GameObject>).OrderBy(p=>p.name).ToArray();CaptureGallery(prefabs);
            var shader=Shader.Find("KingOrDeath/VegetationWind");if(ShaderUtil.ShaderHasError(shader))throw new Exception("Vegetation shader failed render validation");
            EditorSceneManager.OpenScene(File.ReadAllText("Docs/MapEditor/WorkspacePath.txt").Trim());var camera=Camera.main;camera.transform.position=new Vector3(-85,95,-95);camera.transform.LookAt(Vector3.zero);Capture(camera,"Docs/Vegetation/Workshop.png");KingOrDeath.Editor.PrototypeBuilder.BuildWindows();Debug.Log("VEGETATION PRESENTATION VERIFIED");
        }
        public static void AlignWorkshop(){
            EditorSceneManager.OpenScene(File.ReadAllText("Docs/MapEditor/WorkspacePath.txt").Trim());var terrain=Object.FindAnyObjectByType<Terrain>();var data=terrain.terrainData;var origin=terrain.transform.position;var size=data.size;
            var root=GameObject.Find("Vegetation v2");var bushes=root.GetComponentsInChildren<MapPlacedObject>().Where(m=>m.sourceAsset.StartsWith(Root+"/Prefabs/")).ToArray();var level=Object.FindAnyObjectByType<Level>();var alpha=data.GetAlphamaps(0,0,data.alphamapWidth,data.alphamapHeight);
            var obstacles=Object.FindObjectsByType<Collider>().Where(c=>!(c is TerrainCollider)).Select(c=>c.bounds).ToArray();int moved=0;
            foreach(var bush in bushes){var initial=bush.transform.position;bool placed=false;
                for(int attempt=0;attempt<160;attempt++){
                    float angle=attempt*2.399963f,radius=attempt==0?0:1+attempt*.12f;var p=initial+new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius);float u=(p.x-origin.x)/size.x,v=(p.z-origin.z)/size.z;
                    if(u<.02f||v<.02f||u>.98f||v>.98f)continue;p.y=terrain.SampleHeight(p)+origin.y-.025f;
                    if(p.y<(level?level.waterLevel:0)+.75f||data.GetSteepness(u,v)>26)continue;
                    int x=Mathf.Min((int)(u*data.alphamapWidth),data.alphamapWidth-1),z=Mathf.Min((int)(v*data.alphamapHeight),data.alphamapHeight-1);if(alpha[z,x,3]>.12f||alpha[z,x,7]>.2f)continue;
                    if(obstacles.Any(b=>b.SqrDistance(p)<4)||bushes.Any(b=>b!=bush&&new Vector2(b.transform.position.x-p.x,b.transform.position.z-p.z).sqrMagnitude<6.25f))continue;
                    if((p-initial).sqrMagnitude>.001f)moved++;bush.transform.position=p;placed=true;break;
                }if(!placed)throw new Exception("Cannot align bush safely: "+bush.name);
            }
            MapFiles.Save();File.WriteAllText("Docs/Vegetation/WorkshopAlignment.txt","PASS "+bushes.Length+" bushes on current edited terrain; adjusted "+moved+" positions. Current terrain and existing scene objects preserved.");
            var camera=Camera.main;camera.transform.position=new Vector3(-85,95,-95);camera.transform.LookAt(Vector3.zero);Capture(camera,"Docs/Vegetation/Workshop.png");Debug.Log("WORKSHOP VEGETATION ALIGNED");
        }
        static void Capture(Camera camera,string path){var rt=new RenderTexture(1600,1000,24);camera.targetTexture=rt;camera.Render();camera.Render();RenderTexture.active=rt;var image=new Texture2D(1600,1000,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1600,1000),0,0);image.Apply();File.WriteAllBytes(path,image.EncodeToPNG());camera.targetTexture=null;RenderTexture.active=null;Object.DestroyImmediate(image);Object.DestroyImmediate(rt);}
    }
}
