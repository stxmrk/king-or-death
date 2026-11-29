using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using StrategyEnv;
using Object=UnityEngine.Object;
namespace KingOrDeath.Editor {
    public static class Map01Installer {
        const string Scene="Assets/_Game/Scenes/Prototype_01.unity", Gen="Assets/StrategyEnv/Generated";
        static readonly List<Vector3> sites=new List<Vector3>();
        static readonly List<float> radii=new List<float>();
        static readonly List<Vector3> clearGrass=new List<Vector3>();
        static Terrain terrain;static TerrainWorld world;static System.Random random;
        static Vector3 Ground(float x,float z)=>TerrainWorld.Ground(new Vector3(x,0,z));
        static float Range(float a,float b)=>(float)(a+random.NextDouble()*(b-a));
        static Vector3 Site(Vector3 preferred,Vector2 size,float yaw,float search=45){
            float radius=size.magnitude*.5f+1.2f;
            for(int i=0;i<3500;i++){
                float angle=Range(0,Mathf.PI*2),r=i==0?0:Range(0,search);
                var p=preferred+new Vector3(Mathf.Cos(angle)*r,0,Mathf.Sin(angle)*r);
                bool occupied=false;for(int j=0;j<sites.Count;j++)if(Vector2.Distance(new Vector2(p.x,p.z),new Vector2(sites[j].x,sites[j].z))<radius+radii[j]){occupied=true;break;}
                if(occupied||!TerrainWorld.BuildSurface(p,size,yaw,out var y,out _))continue;
                p.y=y;sites.Add(p);radii.Add(radius);clearGrass.Add(p);return p;
            }throw new Exception("No sufficiently flat site near "+preferred+" for "+size);
        }
        static void RemoveNamed(string name){var go=GameObject.Find(name);if(go)Object.DestroyImmediate(go);}
        static void Replace(GameObject root,GameObject prefab){
            foreach(Transform child in root.transform.Cast<Transform>().ToArray())Object.DestroyImmediate(child.gameObject);
            var visual=(GameObject)PrefabUtility.InstantiatePrefab(prefab,root.transform);visual.name="AssetVisual";
            foreach(var collider in visual.GetComponentsInChildren<Collider>())Object.DestroyImmediate(collider);
            var hit=root.GetComponent<BoxCollider>();if(!hit)hit=root.AddComponent<BoxCollider>();hit.center=new Vector3(0,2.6f,0);hit.size=new Vector3(7.4f,5.4f,9);
        }
        [MenuItem("KING OR DEATH/Import Map01 and dress landscape")]
        public static void Build(){
            random=new System.Random(11328);sites.Clear();radii.Clear();clearGrass.Clear();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            if(!File.Exists("Assets/_Game/Scenes/Prototype_Legacy_01.unity"))AssetDatabase.CopyAsset(Scene,"Assets/_Game/Scenes/Prototype_Legacy_01.unity");
            // Rebuilding starts from the preserved upstream world, avoiding cumulative relocation.
            EditorSceneManager.OpenScene("Assets/_Game/Scenes/Prototype_Legacy_01.unity");
            var game=Object.FindAnyObjectByType<GameSession>();if(!game)throw new Exception("GameSession missing");
            foreach(var node in Object.FindObjectsByType<ResourceNode>())Object.DestroyImmediate(node.gameObject);
            foreach(string name in new[]{"Landscape","Stonebridge","Greyfang Den","The Forgotten Crown"})RemoveNamed(name);
            StrategyEnv.EditorTools.StrategyEnvBuilder.BuildMap01();
            var map=GameObject.Find("StrategyMap_Map01");terrain=map.GetComponentInChildren<Terrain>();
            if(!terrain)throw new Exception("Terrain generation failed");
            world=map.AddComponent<TerrainWorld>();world.query=map.GetComponent<TerrainQuery>();world.query.Init();
            var info=JsonUtility.FromJson<MapInfo>(File.ReadAllText("Assets/StrategyEnv/Maps/Map01/Map01_info.json"));
            var house=AssetDatabase.LoadAssetAtPath<GameObject>(Gen+"/Prefabs/Buildings/House_Peasant.prefab");
            var integration=game.GetComponent<ArtIntegration>();if(!integration)integration=game.gameObject.AddComponent<ArtIntegration>();
            integration.catalog=AssetDatabase.LoadAssetAtPath<ArtCatalog>("Assets/_Game/Art/ArtCatalog.asset");integration.catalog.house=house;EditorUtility.SetDirty(integration.catalog);
            TuneOutpostLOD(integration.catalog.outpost);
            var home=new Vector3(info.spawns[0].x,0,info.spawns[0].z);world.home=Ground(home.x,home.z);
            game.keep.transform.position=Site(home+new Vector3(-10,0,6),new Vector2(14,13),20,90);game.keep.transform.rotation=Quaternion.Euler(0,20,0);game.keep.radius=60;home=game.keep.transform.position+new Vector3(-12,0,-12);world.home=TerrainWorld.Ground(home);
            foreach(var building in Object.FindObjectsByType<Building>()){
                if(building.gameObject==game.keep.gameObject||building.GetComponent<ResourceStore>())continue;
                float yaw=Range(-65,70);building.transform.position=Site(home+new Vector3(Range(-24,24),0,Range(-26,20)),new Vector2(7.4f,9),yaw,55);building.transform.rotation=Quaternion.Euler(0,yaw,0);building.footprint=new Vector2(7.4f,9);Replace(building.gameObject,house);
            }
            for(int i=0;i<game.posts.Length;i++){
                var post=game.posts[i];var preferred=i==0?new Vector3(224,0,323):new Vector3(info.spawns[1].x,0,info.spawns[1].z);
                post.transform.position=Site(preferred,new Vector2(7,7),0,65);
                foreach(Transform child in post.transform.Cast<Transform>().ToArray())Object.DestroyImmediate(child.gameObject);
                var visual=(GameObject)PrefabUtility.InstantiatePrefab(integration.catalog.outpost,post.transform);visual.name="OutpostVisual";
                foreach(var hit in visual.GetComponentsInChildren<Collider>())Object.DestroyImmediate(hit);
                post.flag=visual.GetComponentsInChildren<Renderer>().First(r=>r.name.StartsWith("CaptureFlag")&&r.name.EndsWith("_LOD0"));visual.AddComponent<FlagOwnershipVisual>().post=post;
                var building=post.GetComponent<Building>();if(!building)building=post.gameObject.AddComponent<Building>();building.footprint=new Vector2(4,4);
                var obstacle=post.gameObject.AddComponent<BoxCollider>();obstacle.size=new Vector3(4,6,4);obstacle.center=Vector3.up*3;
                post.store.transform.position=Site(post.transform.position+Vector3.right*12,new Vector2(7.4f,9),Range(-25,25),25);post.store.radius=36;Replace(post.store.gameObject,house);
            }
            int soldier=0,worker=0,enemy=0,wolf=0;game.den=Ground(367,269);
            foreach(var unit in Object.FindObjectsByType<Unit>()){
                Vector3 p;
                if(unit.kind==UnitKind.Wolf)p=game.den+new Vector3((wolf++)*2,0,3);
                else if(unit.faction==Faction.Enemy)p=game.posts[1].transform.position+new Vector3(9+(enemy++)*2,0,-12);
                else if(unit.kind==UnitKind.Worker)p=home+new Vector3(10+(worker++)*2,0,-12);
                else if(unit.kind==UnitKind.Wagon)p=home+new Vector3(4,0,-19);
                else {p=home+new Vector3(-5+(soldier%4)*2,0,-9-(soldier/4)*2);soldier++;}
                unit.transform.position=TerrainWorld.Ground(p);unit.transform.rotation=Quaternion.Euler(0,135,0);integration.Install(unit);
            }
            DressRocks(map.transform,home,info);DressForests(map.transform,info);DressVillage(map.transform,home);
            MakeBridge(map.transform,info,home,game.posts[1].transform.position);
            ClearDetails();
            var camera=Camera.main;var controls=camera.GetComponent<RtsCamera>();controls.focus=world.home;controls.yaw=35;controls.pitch=43;controls.zoom=38;controls.ApplyPose();
            RenderSettings.fogDensity=.0009f;
            SetPresentation(map,camera);
            // Persist meshes/materials created from the existing procedural prop factory.
            PersistProcedural(map);
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(),Scene);
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Docs/Screenshots/Map01");
            Capture(camera,"Settlement");controls.focus=Ground(263,231);controls.zoom=57;controls.yaw=30;controls.pitch=40;controls.ApplyPose();Capture(camera,"RiverAndVillage");
            controls.focus=Ground(256,256);controls.zoom=155;controls.pitch=55;controls.ApplyPose();Capture(camera,"MapOverview");
            controls.focus=world.home;controls.zoom=38;controls.yaw=35;controls.pitch=43;controls.ApplyPose();
            // Restore the saved default view, never start gameplay or a simulation.
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(),Scene);
            File.WriteAllText("Docs/Map01StaticValidation.txt",$"Editor import/render only; no simulation.\nTerrain: {terrain.terrainData.size}, {terrain.terrainData.terrainLayers.Length} layers.\nRocks: {info.rocks.Length}; forest objects: {map.transform.Find("Forest clusters").childCount}.\nFree placement: 0.75m footprint sampling, max 7 degrees / 0.45m relief; no snapping, no height edits.\n");
            Debug.Log("MAP01 STATIC IMPORT AND RENDER COMPLETE");
        }
        static void DressRocks(Transform map,Vector3 home,MapInfo info){
            var rocks=map.Find("Rocks");foreach(Transform rock in rocks){
                // Keep entrances and existing foundations clear; supplied terrain is never flattened.
                bool overlap=false;for(int i=0;i<sites.Count;i++)if(Vector3.Distance(rock.position,sites[i])<radii[i]+3){overlap=true;break;}
                if(overlap){rock.gameObject.SetActive(false);continue;}
                if(!rock.name.Contains("large")&&!rock.name.Contains("formation"))continue;
                var bounds=new Bounds(rock.position,Vector3.zero);foreach(var r in rock.GetComponentsInChildren<Renderer>())bounds.Encapsulate(r.bounds);
                var collider=rock.gameObject.AddComponent<BoxCollider>();collider.center=rock.InverseTransformPoint(bounds.center);collider.size=bounds.size/rock.localScale.x;
                rock.gameObject.AddComponent<LandscapeObstacle>();
                if(Vector3.Distance(rock.position,new Vector3(322,rock.position.y,409))<35)rock.gameObject.AddComponent<ResourceNode>().resource=ResourceKind.Stone;
            }
        }
        static void DressForests(Transform map,MapInfo info){
            var holder=new GameObject("Forest clusters").transform;holder.SetParent(map,false);
            for(int c=0;c<info.treeClusters.Length;c+=3)for(int i=0;i<42;i++){
                float a=Range(0,Mathf.PI*2),r=Mathf.Sqrt(Range(0,1))*info.treeClusters[c+2];var p=Ground(info.treeClusters[c]+Mathf.Cos(a)*r,info.treeClusters[c+1]+Mathf.Sin(a)*r);
                if(TerrainWorld.Wet(p)||world.query.Slope(p.x,p.z)>29)continue;
                bool occupied=false;for(int k=0;k<sites.Count;k++)if(Vector3.Distance(p,sites[k])<radii[k]+4)occupied=true;if(occupied)continue;
                var tree=ModelFactory.Tree(p,Range(1.2f,2.2f),i%3==0);tree.transform.SetParent(holder,true);tree.transform.Rotate(0,Range(0,360),0);
                tree.AddComponent<LandscapeObstacle>();if(!tree.GetComponent<Collider>()){var trunk=tree.AddComponent<BoxCollider>();trunk.center=Vector3.up*2.5f;trunk.size=new Vector3(1.2f,5,1.2f);}
            }
        }
        static void DressVillage(Transform map,Vector3 home){
            var holder=new GameObject("Village supplies").transform;holder.SetParent(map,false);
            for(int i=0;i<12;i++){
                var p=Ground(home.x+17+Range(-4,4),home.z-17+Range(-4,4));
                var crate=ModelFactory.Crate(i%3==0?"Grain supplies":"Timber supplies",p);crate.transform.SetParent(holder,true);crate.transform.Rotate(0,Range(-40,40),0);
                crate.AddComponent<LandscapeObstacle>();
                if(i%3==0)crate.AddComponent<ResourceNode>().resource=ResourceKind.Food;
            }
        }
        static void MakeBridge(Transform map,MapInfo info,Vector3 home,Vector3 east){
            int best=0;float distance=float.MaxValue;var middle=(home+east)*.5f;
            for(int i=6;i<info.river.level.Length-6;i++){float d=Vector2.Distance(new Vector2(info.river.points[i*2],info.river.points[i*2+1]),new Vector2(middle.x,middle.z));if(d<distance){distance=d;best=i;}}
            var center=new Vector3(info.river.points[best*2],0,info.river.points[best*2+1]);
            var tangent=new Vector3(info.river.points[(best+1)*2]-info.river.points[(best-1)*2],0,info.river.points[(best+1)*2+1]-info.river.points[(best-1)*2+1]).normalized;
            var cross=Vector3.Cross(tangent,Vector3.up).normalized;float length=info.river.halfWidth[best]*2+9;
            center.y=Mathf.Max(TerrainWorld.Height(center-cross*length*.5f),TerrainWorld.Height(center+cross*length*.5f),info.river.level[best])+.3f;
            var bridge=new GameObject("Timber crossing");bridge.transform.SetParent(map,false);bridge.transform.position=center;bridge.transform.rotation=Quaternion.LookRotation(tangent);
            var wood=AssetDatabase.LoadAssetAtPath<Material>(Gen+"/Materials/House_Timber.mat");
            int count=Mathf.CeilToInt(length/.6f);for(int i=0;i<count;i++)ModelFactory.Part("Bridge plank",PrimitiveType.Cube,bridge.transform,new Vector3(-length*.5f+(i+.5f)*length/count,0,0),new Vector3(length/count-.02f,.25f,4.5f),wood);
            foreach(float side in new[]{-1f,1f}){ModelFactory.Part("Handrail",PrimitiveType.Cube,bridge.transform,new Vector3(0,1,side*2.15f),new Vector3(length,.15f,.15f),wood);for(int i=0;i<7;i++)ModelFactory.Part("Bridge post",PrimitiveType.Cube,bridge.transform,new Vector3(Mathf.Lerp(-length*.5f,length*.5f,i/6f),.3f,side*2.15f),new Vector3(.2f,1.8f,.2f),wood);}
            var collider=bridge.AddComponent<BoxCollider>();collider.size=new Vector3(length,.3f,4.5f);world.bridge=bridge.transform;world.bridgeSize=new Vector2(length,4.5f);
        }
        static void ClearDetails(){
            var data=terrain.terrainData;int res=data.detailResolution;
            for(int layer=0;layer<data.detailPrototypes.Length;layer++){
                var values=data.GetDetailLayer(0,0,res,res,layer);
                for(int i=0;i<sites.Count;i++){var p=sites[i];int radius=Mathf.CeilToInt(radii[i]);for(int z=Mathf.Max(0,(int)p.z-radius);z<Mathf.Min(res,(int)p.z+radius+1);z++)for(int x=Mathf.Max(0,(int)p.x-radius);x<Mathf.Min(res,(int)p.x+radius+1);x++)values[z,x]=0;}
                data.SetDetailLayer(0,0,layer,values);
            }EditorUtility.SetDirty(data);
        }
        static void PersistProcedural(GameObject map){
            foreach(var renderer in map.GetComponentsInChildren<Renderer>(true)){
                var materials=renderer.sharedMaterials;
                for(int i=0;i<materials.Length;i++)if(materials[i]&&!AssetDatabase.Contains(materials[i])){
                    string path=Gen+"/Materials/"+materials[i].name+".mat";
                    var existing=AssetDatabase.LoadAssetAtPath<Material>(path);
                    if(existing)materials[i]=existing;else AssetDatabase.CreateAsset(materials[i],path);
                }renderer.sharedMaterials=materials;
            }
            int index=0;foreach(var filter in map.GetComponentsInChildren<MeshFilter>(true))if(filter.sharedMesh&&!AssetDatabase.Contains(filter.sharedMesh)){string path=Gen+"/Meshes/Scenery_"+(index++)+".asset";AssetDatabase.CreateAsset(filter.sharedMesh,path);}
        }
        static void TuneOutpostLOD(GameObject prefab){
            string path=AssetDatabase.GetAssetPath(prefab);var root=PrefabUtility.LoadPrefabContents(path);
            foreach(var group in root.GetComponentsInChildren<LODGroup>()){
                var levels=group.GetLODs();float[] thresholds={.09f,.025f,.003f};
                for(int i=0;i<levels.Length;i++)levels[i].screenRelativeTransitionHeight=thresholds[Mathf.Min(i,2)];
                group.SetLODs(levels);
            }PrefabUtility.SaveAsPrefabAsset(root,path);PrefabUtility.UnloadPrefabContents(root);
        }
        static void SetPresentation(GameObject map,Camera camera){
            string path=Gen+"/Map01Presentation.asset";var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if(!profile){profile=ScriptableObject.CreateInstance<VolumeProfile>();AssetDatabase.CreateAsset(profile,path);}
            if(!profile.TryGet<ColorAdjustments>(out var color)){color=profile.Add<ColorAdjustments>(true);AssetDatabase.AddObjectToAsset(color,profile);}
            color.saturation.Override(-22);color.contrast.Override(7);color.postExposure.Override(-.1f);
            if(!profile.TryGet<Tonemapping>(out var tone)){tone=profile.Add<Tonemapping>(true);AssetDatabase.AddObjectToAsset(tone,profile);}
            tone.mode.Override(TonemappingMode.ACES);EditorUtility.SetDirty(profile);
            var volume=map.AddComponent<Volume>();volume.isGlobal=true;volume.priority=10;volume.sharedProfile=profile;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing=true;
        }
        static void Capture(Camera camera,string name){
            var rt=new RenderTexture(1920,1080,24);camera.targetTexture=rt;for(int i=0;i<4;i++)camera.Render();RenderTexture.active=rt;var image=new Texture2D(1920,1080,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1920,1080),0,0);image.Apply();File.WriteAllBytes("Docs/Screenshots/Map01/"+name+".png",image.EncodeToPNG());camera.targetTexture=null;RenderTexture.active=null;Object.DestroyImmediate(rt);Object.DestroyImmediate(image);
        }
    }
}
