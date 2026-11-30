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
    public static class MapEditorValidation {
        static readonly List<string> report=new List<string>();
        static void Check(bool ok,string message){if(!ok)throw new Exception("MAP EDITOR CHECK FAILED: "+message);report.Add("PASS "+message);}
        public static void Prepare(){
            report.Clear();Directory.CreateDirectory("Docs/MapEditor");
            Update2Importer.Build();
            TerrainRecovery.Prepare();
            var rocks=RockForgeImporter.Import("Assets/RockForge/Generated/Starter");
            RunBrushChecks();
            foreach(var rock in rocks){
                var lod=rock.GetComponent<LODGroup>();Check(lod&&lod.lodCount==3,rock.name+" three LOD levels");
                var counts=lod.GetLODs().Select(l=>l.renderers.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3)).ToArray();Check(counts[0]<=2640&&counts[0]>counts[1]&&counts[1]>counts[2],rock.name+" triangle budgets "+string.Join("/",counts));
                foreach(var filter in rock.GetComponentsInChildren<MeshFilter>()){Check(filter.sharedMesh.uv.Length==filter.sharedMesh.vertexCount,rock.name+" UV vertex count");Check(filter.sharedMesh.vertices.All(v=>float.IsFinite(v.x)&&float.IsFinite(v.y)&&float.IsFinite(v.z)),rock.name+" finite vertices");}
                Check(rock.GetComponent<RockObstacle>()&&rock.GetComponent<ResourceNode>()&&rock.GetComponentInChildren<MeshCollider>(),rock.name+" gameplay obstacle, stone deposit and simplified collider");
            }
            RockForgeImporter.BuildOverlay();var overlay=Resources.Load<RockOverlayCatalog>("RockForgeOverlay");Check(overlay.placements.Count(p=>p.scene=="Frontier")>10&&overlay.placements.Count(p=>p.scene=="StoneFord")>10,"Rock placements in both shipped maps");
            Demo(rocks);
            EditorSceneManager.OpenScene("Assets/_Game/Scenes/Frontier.unity");var original=TerrainRecovery.BindMissing(SceneManager.GetActiveScene());var originalData=original.terrainData;string originalGuid=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(originalData));Check(!MapFiles.Editable(original),"Source game map is protected from painting");
            var terrain=MapFiles.CopyScene("Assets/_Game/Scenes/Frontier.unity","EditorWorkshop");Check(MapFiles.Editable(terrain),"Copied map is editable");Check(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(terrain.terrainData))!=originalGuid,"Copied map owns independent TerrainData");Check(terrain.terrainData.terrainLayers.All(l=>AssetDatabase.GetAssetPath(l).StartsWith(MapFiles.Root+"/")),"Copied map owns independent paint layers");
            File.WriteAllText("Docs/MapEditor/WorkspacePath.txt",SceneManager.GetActiveScene().path);File.WriteAllLines("Docs/MapEditor/Validation.txt",report.Concat(new[]{"No Play Mode, gameplay simulations or performance scenarios executed."}));
            AssetDatabase.SaveAssets();Debug.Log("MAP EDITOR AND ROCK FORGE STATIC CHECKS PASSED");
        }
        static void RunBrushChecks(){
            var data=new TerrainData{heightmapResolution=33,alphamapResolution=32,size=new Vector3(32,40,32)};
            var layers=Enumerable.Range(0,8).Select(i=>new TerrainLayer{name="TestLayer"+i,diffuseTexture=Texture2D.whiteTexture}).ToArray();data.terrainLayers=layers;
            var height=new float[33,33];for(int z=0;z<33;z++)for(int x=0;x<33;x++)height[z,x]=.2f;data.SetHeights(0,0,height);
            var alpha=new float[32,32,8];for(int z=0;z<32;z++)for(int x=0;x<32;x++)alpha[z,x,7]=1;data.SetAlphamaps(0,0,alpha);
            var go=Terrain.CreateTerrainGameObject(data);go.hideFlags=HideFlags.HideAndDontSave;var terrain=go.GetComponent<Terrain>();var brush=new MapBrush{radius=7,strength=1,noiseAmount=0,layers=layers.Take(5).ToArray()};
            brush.Paint(terrain,new Vector3(16,8,16),1,false);var painted=data.GetAlphamaps(0,0,32,32);
            Check(Enumerable.Range(0,5).All(i=>painted[16,16,i]>.02f),"Five layers simultaneously contribute at one point, including layer five");
            float worst=0,min=1;for(int z=0;z<32;z++)for(int x=0;x<32;x++){float sum=0;for(int i=0;i<8;i++){sum+=painted[z,x,i];min=Mathf.Min(min,painted[z,x,i]);}worst=Mathf.Max(worst,Mathf.Abs(sum-1));}
            // Terrain control textures are RGBA8: each stored channel is quantized by up to 1/255.
            Check(worst<8/255f&&min>=0,"Stored splat weights normalized within RGBA8 quantization; max error "+worst.ToString("F6"));
            var exact=new float[8];var desired=new float[]{.4f,.25f,.15f,.12f,.08f,0,0,0};var oldWeights=new float[]{0,0,0,0,0,0,0,1};MapBrush.Mix(oldWeights,desired,.6f,exact);Check(Mathf.Abs(exact.Sum()-1)<.000001f,"Brush kernel normalizes before storage");
            Check(painted[0,0,7]==1,"Painting leaves pixels outside brush unchanged");
            brush.weights=new float[5];brush.Paint(terrain,new Vector3(16,8,16),1,false);Check(Mathf.Abs(data.GetAlphamaps(16,16,1,1)[0,0,4]-painted[16,16,4])<.0001f,"Zero mixture is a no-op");
            var a=new float[32,32,8];for(int z=0;z<32;z++)for(int x=0;x<32;x++)a[z,x,x<16?0:4]=1;data.SetAlphamaps(0,0,a);brush.Paint(terrain,new Vector3(16,8,16),.3f,true);var soft=data.GetAlphamaps(16,16,1,1);Check(soft[0,0,0]>.05f&&soft[0,0,4]>.05f,"Smoothing blends an existing hard boundary across terrain passes");
            float before=data.GetHeight(16,16);Undo.IncrementCurrentGroup();Undo.RegisterCompleteObjectUndo(data,"Sculpt verification");brush.Sculpt(terrain,new Vector3(16,8,16),.5f,false);data.SyncHeightmap();Check(data.GetHeight(16,16)>before+.2f,"Raise brush changes height");Check(Mathf.Abs(data.GetHeight(0,0)-8)<.003f,"Sculpt leaves outside heights unchanged");Undo.PerformUndo();data.SyncHeightmap();Check(Mathf.Abs(data.GetHeight(16,16)-before)<.003f,"Undo restores terrain stroke");Undo.ClearAll();
            var copy=Object.Instantiate(data);var copied=Terrain.CreateTerrainGameObject(copy);copied.hideFlags=HideFlags.HideAndDontSave;brush.Sculpt(copied.GetComponent<Terrain>(),new Vector3(.1f,8,.1f),.4f,false);copy.SyncHeightmap();Check(Mathf.Abs(data.GetHeight(0,0)-8)<.003f&&copy.GetHeight(0,0)>8,"Edge stroke clamps safely and independent TerrainData leaves source intact");
            foreach(BrushShape shape in Enum.GetValues(typeof(BrushShape))){brush.shape=shape;Check(brush.Mask(new Vector3(16,0,16),new Vector3(16,0,16))>0&&brush.Mask(new Vector3(40,0,16),new Vector3(16,0,16))==0,"Bounded "+shape+" brush");}
            brush.shape=BrushShape.Square;brush.rotation=45;brush.hardness=.95f;float corner=data.GetHeight(24,16);brush.Sculpt(terrain,new Vector3(16,8,16),.5f,false);data.SyncHeightmap();Check(data.GetHeight(24,16)>corner+.1f,"Rotated square reaches corners beyond unrotated radius");
            Object.DestroyImmediate(copied);Object.DestroyImmediate(copy);Object.DestroyImmediate(go);Object.DestroyImmediate(data);foreach(var layer in layers)Object.DestroyImmediate(layer);
        }
        static void Demo(GameObject[] rocks){
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);string folder=MapFiles.NewFolder("RockForgeStudio");
            var data=new TerrainData{heightmapResolution=129,alphamapResolution=256,size=new Vector3(32,8,32)};var h=new float[129,129];for(int z=0;z<129;z++)for(int x=0;x<129;x++)h[z,x]=.08f+.025f*Mathf.PerlinNoise(x*.04f,z*.04f);data.SetHeights(0,0,h);
            var sources=new[]{Update2Importer.Layer("grass_green_painted"),Update2Importer.Layer("grass_golden"),Update2Importer.Layer("cobblestone"),AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/StrategyEnv/Generated/TerrainLayers/gravel.terrainlayer"),AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/StrategyEnv/Generated/TerrainLayers/cliff_rock.terrainlayer")};
            var layers=sources.Select(Object.Instantiate).ToArray();for(int i=0;i<5;i++){AssetDatabase.CreateAsset(layers[i],folder+"/Blend_"+i+".terrainlayer");}data.terrainLayers=layers;AssetDatabase.CreateAsset(data,folder+"/Terrain.asset");
            var terrain=Terrain.CreateTerrainGameObject(data).GetComponent<Terrain>();terrain.transform.position=new Vector3(-16,0,-12);terrain.name="Five-layer PBR blending";
            var mat=new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));mat.DisableKeyword("_TERRAIN_BLEND_HEIGHT");if(mat.HasProperty("_EnableHeightBlend"))mat.SetFloat("_EnableHeightBlend",0);AssetDatabase.CreateAsset(mat,folder+"/Terrain.mat");terrain.materialTemplate=mat;
            var brush=new MapBrush{radius=14,strength=1,noiseAmount=.65f,noiseScale=.24f,layers=layers,weights=new[]{.23f,.16f,.18f,.25f,.18f}};brush.Paint(terrain,new Vector3(0,0,2),1,false);
            for(int i=0;i<rocks.Length;i++){var go=(GameObject)PrefabUtility.InstantiatePrefab(rocks[i]);go.transform.position=new Vector3(-6+(i%3)*6,0,(i/3)*7);go.transform.position+=Vector3.up*(terrain.SampleHeight(go.transform.position)-.08f);go.transform.rotation=Quaternion.Euler(0,i*43,0);go.AddComponent<MapPlacedObject>().sourceAsset=AssetDatabase.GetAssetPath(rocks[i]);}
            var light=new GameObject("Sun").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.5f;light.shadows=LightShadows.Soft;light.transform.rotation=Quaternion.Euler(42,-35,0);RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.65f,.69f,.75f);RenderSettings.fog=false;
            var camera=new GameObject("Main Camera",typeof(Camera),typeof(AudioListener)).GetComponent<Camera>();camera.tag="MainCamera";camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.13f,.18f,.22f);camera.fieldOfView=42;camera.transform.position=new Vector3(15,16,-24);camera.transform.LookAt(new Vector3(0,1,3));camera.farClipPlane=200;
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(),folder+"/RockForgeStudio.unity");AssetDatabase.SaveAssets();Capture(camera,"Docs/MapEditor/RockForgeStudio.png");
            camera.transform.position=new Vector3(1,7,-10);camera.transform.LookAt(new Vector3(0,.8f,0));Capture(camera,"Docs/MapEditor/FiveLayerBlend.png");
            File.WriteAllText("Docs/MapEditor/ShowcasePath.txt",folder+"/RockForgeStudio.unity");
        }
        static void Capture(Camera camera,string path){var rt=new RenderTexture(1600,1000,24);camera.targetTexture=rt;camera.Render();camera.Render();RenderTexture.active=rt;var image=new Texture2D(1600,1000,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1600,1000),0,0);image.Apply();File.WriteAllBytes(path,image.EncodeToPNG());camera.targetTexture=null;RenderTexture.active=null;Object.DestroyImmediate(image);Object.DestroyImmediate(rt);}
        [MenuItem("KING OR DEATH/Map Studio/Open editable workshop")]
        public static void OpenWorkspace(){
            if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
            string path=File.ReadAllText("Docs/MapEditor/WorkspacePath.txt").Trim();EditorSceneManager.OpenScene(path);MapEditorWindow.Open();var scene=SceneView.lastActiveSceneView??EditorWindow.GetWindow<SceneView>();scene.LookAt(new Vector3(-38,4,38),Quaternion.Euler(48,35,0),65);scene.Repaint();
        }
        [MenuItem("KING OR DEATH/Map Studio/Open Rock Forge showcase")]
        public static void OpenShowcase(){if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;EditorSceneManager.OpenScene(File.ReadAllText("Docs/MapEditor/ShowcasePath.txt").Trim());MapEditorWindow.Open();var view=SceneView.lastActiveSceneView??EditorWindow.GetWindow<SceneView>();view.LookAt(new Vector3(0,1,3),Quaternion.Euler(38,25,0),20);}
        public static void VerifyAndOpen(){report.Clear();RunBrushChecks();File.WriteAllLines("Docs/MapEditor/BrushValidation.txt",report);OpenWorkspace();}
        public static void FinishWorkspace(){
            string path=File.ReadAllText("Docs/MapEditor/WorkspacePath.txt").Trim();EditorSceneManager.OpenScene(path);
            var terrain=Object.FindAnyObjectByType<Terrain>();var source=AssetDatabase.LoadAssetAtPath<TerrainData>("Assets/MapAuthoring/RecoveredTerrain/Frontier.asset");
            var original=source.GetAlphamaps(0,0,source.alphamapWidth,source.alphamapHeight);
            terrain.terrainData.SetAlphamaps(0,0,original);EditorUtility.SetDirty(terrain.terrainData);AssetDatabase.SaveAssets();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);AssetDatabase.Refresh();EditorSceneManager.OpenScene(path);
            terrain=Object.FindAnyObjectByType<Terrain>();var copied=terrain.terrainData.GetAlphamaps(0,0,source.alphamapWidth,source.alphamapHeight);float error=0;int varied=0;
            for(int z=0;z<source.alphamapHeight;z++)for(int x=0;x<source.alphamapWidth;x++)for(int i=0;i<source.alphamapLayers;i++){error=Mathf.Max(error,Mathf.Abs(original[z,x,i]-copied[z,x,i]));if(i>0&&copied[z,x,i]>.1f)varied++;}
            if(error>1/255f||varied<100)throw new Exception("Copied terrain control textures failed persistence check: "+error+", "+varied);
            File.WriteAllText("Docs/MapEditor/LayerPersistence.txt","PASS copied alpha weights survive save/reload. Max error: "+error+"; non-base contributions: "+varied);
            var camera=Camera.main;camera.transform.position=new Vector3(-85,95,-95);camera.transform.LookAt(new Vector3(0,0,0));Capture(camera,"Docs/MapEditor/Workshop.png");
            KingOrDeath.Editor.PrototypeBuilder.BuildWindows();
        }
        public static void PolishAndBuild(){
            EditorSceneManager.OpenScene(File.ReadAllText("Docs/MapEditor/ShowcasePath.txt").Trim());
            var sun=Object.FindAnyObjectByType<Light>();sun.intensity=.85f;sun.color=new Color(1,.96f,.9f);
            RenderSettings.ambientLight=new Color(.22f,.25f,.29f);
            var camera=Camera.main;camera.transform.position=new Vector3(14,14,-23);camera.transform.LookAt(new Vector3(0,1,3));
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());Capture(camera,"Docs/MapEditor/RockForgeStudio.png");
            camera.transform.position=new Vector3(1,7,-10);camera.transform.LookAt(new Vector3(0,.8f,0));Capture(camera,"Docs/MapEditor/FiveLayerBlend.png");
            KingOrDeath.Editor.PrototypeBuilder.BuildWindows();
        }
    }
}
