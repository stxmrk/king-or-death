using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace KingOrDeath.Mapping.Editor {
    public static class RuntimeMapBuild {
        const string Folder="Assets/MapAuthoring/RuntimeContent";
        public static void Prepare(){PrepareCatalog(true);Validate();RepairWorkshop();AssetDatabase.SaveAssets();Debug.Log("RUNTIME MAP EDITOR PREPARED AND VERIFIED");}

        // The palette alone: safe to re-run, touches no scene. refreshVisuals re-saves the inert editor prefabs
        // (after kit models change); otherwise existing ones are kept so their files do not churn.
        public static void PrepareCatalog(bool refreshVisuals){
            Directory.CreateDirectory(Folder+"/Prefabs");Directory.CreateDirectory("Docs/MapEditor");AssetDatabase.Refresh();
            var path="Assets/MapAuthoring/Resources/RuntimeMapCatalog.asset";var catalog=AssetDatabase.LoadAssetAtPath<RuntimeMapCatalog>(path);if(!catalog){catalog=ScriptableObject.CreateInstance<RuntimeMapCatalog>();AssetDatabase.CreateAsset(catalog,path);}
            var sources=AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/_Game/Prefabs/Kit/Buildings","Assets/_Game/Prefabs/Kit/Nature","Assets/_Game/Prefabs/Kit/Units","Assets/RockForge/Prefabs","Assets/VegetationV2/Prefabs"}.Where(AssetDatabase.IsValidFolder).ToArray()).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p=>p).ToArray();
            // Rock importer stores prefabs next to generated assets in some deliveries.
            sources=sources.Concat(AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/RockForge"}).Select(AssetDatabase.GUIDToAssetPath)).Distinct().ToArray();
            var items=new List<RuntimeMapCatalog.Item>();
            foreach(var source in sources){
                if(source.IndexOf("bridge",StringComparison.OrdinalIgnoreCase)>=0)continue;
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(source);if(!prefab)continue;
                var building=prefab.GetComponent<Building>();bool isBuilding=building;bool castle=prefab.name.Equals("keep",StringComparison.OrdinalIgnoreCase);var footprint=building?building.footprint:Vector2.one*1.4f;
                bool resource=prefab.GetComponent<ResourceNode>();var unit=prefab.GetComponent<Unit>();
                if(unit)footprint=Vector2.one*(unit.kind==UnitKind.Wagon?3:1.2f);
                // kit trees carry their mesh on the root (terrain tree prototypes); a match plants them on the terrain
                bool tree=!isBuilding&&!resource&&prefab.GetComponent<MeshFilter>();
                string id=AssetDatabase.AssetPathToGUID(source);string dest=Folder+"/Prefabs/"+id+".prefab";
                var visual=refreshVisuals?null:AssetDatabase.LoadAssetAtPath<GameObject>(dest);
                if(!visual){
                    var staging=new GameObject("Inactive asset preparation");staging.SetActive(false);var go=Object.Instantiate(prefab,staging.transform);go.name=prefab.name;
                    foreach(var script in go.GetComponentsInChildren<MonoBehaviour>(true).Reverse())Object.DestroyImmediate(script); // dependents (RequireComponent) were added later: remove them first
                    foreach(var body in go.GetComponentsInChildren<Rigidbody>(true))Object.DestroyImmediate(body);
                    foreach(var listener in go.GetComponentsInChildren<AudioSource>(true))Object.DestroyImmediate(listener);
                    if(!go.GetComponentInChildren<Collider>()){
                        var rs=go.GetComponentsInChildren<Renderer>();if(rs.Length>0){var bounds=rs[0].bounds;foreach(var r in rs)bounds.Encapsulate(r.bounds);var collider=go.AddComponent<BoxCollider>();collider.center=go.transform.InverseTransformPoint(bounds.center);collider.size=bounds.size;}
                    }
                    visual=PrefabUtility.SaveAsPrefabAsset(go,dest);Object.DestroyImmediate(staging);
                }
                string category=unit?"units":castle?"castle":isBuilding&&building.def?"buildings":source.Contains("VegetationV2")?"bushes":source.Contains("RockForge")?"rocks":tree?"trees":resource?"resources":"props";
                items.Add(new RuntimeMapCatalog.Item{id=id,title=prefab.name,category=category,prefab=visual,source=prefab,building=isBuilding,castle=castle,tree=tree,footprint=footprint,unit=unit,unitKind=unit?unit.kind:default,faction=unit?unit.faction:default});
            }
            catalog.items=items.OrderByDescending(i=>i.castle).ThenBy(i=>i.category).ThenBy(i=>i.title).ToArray();
            // the game's hand-painted layers first (new maps use them), then the older StrategyEnv set that saved maps may use
            var game=new[]{"grass","meadow","flowers","dirt","road","rock","sand","forest","field"}.Select(n=>AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/_Game/Art/Terrain/"+n+".terrainlayer")).Where(l=>l).ToArray();
            string layerRoot="Assets/StrategyEnv/Generated/TerrainLayers/";
            var legacy=new[]{"grass_meadow","path_trodden","cliff_rock","grass_dry","gravel","forest_floor","sand_dry","sand_wet"}.Select(n=>AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerRoot+n+".terrainlayer")).Concat(new[]{Update2Importer.Layer("grass_green_painted"),Update2Importer.Layer("grass_golden"),Update2Importer.Layer("cobblestone")}).Where(l=>l);
            catalog.layers=game.Concat(legacy).ToArray();catalog.starterLayers=Mathf.Max(5,game.Length);
            catalog.enemyCastle=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Kit/Buildings/ashen_hall.prefab");catalog.water=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Terrain/Water.mat");
            var mat=AssetDatabase.LoadAssetAtPath<Material>(Folder+"/Terrain.mat");if(!mat){mat=new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));AssetDatabase.CreateAsset(mat,Folder+"/Terrain.mat");}mat.DisableKeyword("_TERRAIN_BLEND_HEIGHT");mat.SetFloat("_EnableHeightBlend",0);catalog.terrainMaterial=mat;EditorUtility.SetDirty(catalog);EditorUtility.SetDirty(mat);AssetDatabase.SaveAssets();
            if(!catalog.items.Any(i=>i.castle))throw new Exception("Starting castle missing from runtime palette");
            if(!catalog.enemyCastle)throw new Exception("Ashen hall missing: bots need it");
            File.WriteAllText("Docs/MapEditor/RuntimeCatalog.txt",$"{catalog.items.Length} inert visual prefabs, each with its game prefab for matches; {catalog.layers.Length} terrain layers ({catalog.starterLayers} for new maps).\n");
        }
        static void Check(bool condition,string message,List<string> report){if(!condition)throw new Exception(message);report.Add("PASS "+message);}
        public static void Validate(){
            var report=new List<string>();var catalog=Resources.Load<RuntimeMapCatalog>("RuntimeMapCatalog");Check(catalog&&catalog.items.Length>20,"Runtime palette exists",report);Check(catalog.items.All(i=>i.prefab.GetComponentsInChildren<MonoBehaviour>(true).Length==0),"Editor prefabs have no gameplay scripts",report);
            var map=new MapDocument{title="Persistence / slots test",layerIds=catalog.layers.Select(l=>l.name).ToArray()};map.heights=new float[257*257];for(int z=0;z<257;z++)for(int x=0;x<257;x++)map.heights[z*257+x]=.08f+x*.0001f;
            int layers=map.layerIds.Length;map.splats=new float[256*256*layers];for(int i=0;i<256*256;i++)for(int l=0;l<5;l++)map.splats[i*layers+l]=.2f;
            var keep=catalog.items.First(i=>i.castle);map.objects=new[]{new MapObjectData{instanceId="castle-player",assetId=keep.id,position=new Vector3(40,10,40),castleSlot=0,occupant=CastleOccupant.Player},new MapObjectData{instanceId="castle-bot",assetId=keep.id,position=new Vector3(190,10,190),castleSlot=3,occupant=CastleOccupant.Bot}};
            var bytes=MapStorage.Encode(map,catalog);var read=MapStorage.Decode(bytes,catalog);Check(read.heights.SequenceEqual(map.heights)&&read.splats.SequenceEqual(map.splats),"Height and five-layer mixtures round-trip exactly",report);Check(read.objects[0].castleSlot==0&&read.objects[0].occupant==CastleOccupant.Player&&read.objects[1].castleSlot==3&&read.objects[1].occupant==CastleOccupant.Bot,"Castle slots and player/bot ownership survive reload",report);
            string testFolder=Path.GetFullPath("Library/MapEditorValidation");MapStorage.Save(map,catalog,testFolder);map.title="Second revision";MapStorage.Save(map,catalog,testFolder);string saved=MapStorage.PathFor(testFolder,map.id);Check(MapStorage.Load(saved,catalog).title=="Second revision"&&File.Exists(saved+".bak"),"Atomic overwrite and previous revision backup",report);
            bool rejected=false;map.objects[1].castleSlot=0;try{map.Validate(catalog);}catch(InvalidDataException){rejected=true;}Check(rejected,"Duplicate castle slots rejected",report);map.objects[1].castleSlot=3;map.objects[1].occupant=CastleOccupant.Player;rejected=false;try{map.Validate(catalog);}catch(InvalidDataException){rejected=true;}Check(rejected,"Duplicate human player rejected",report);map.objects[1].occupant=CastleOccupant.Bot;
            rejected=false;try{MapStorage.Decode(bytes.Take(bytes.Length/2).ToArray(),catalog);}catch{rejected=true;}Check(rejected,"Truncated files rejected",report);
            var data=new TerrainData{heightmapResolution=33,size=new Vector3(32,40,32)};var heights=new float[33,33];for(int z=0;z<33;z++)for(int x=0;x<33;x++)heights[z,x]=.1f;data.SetHeights(0,0,heights);var ground=Terrain.CreateTerrainGameObject(data).GetComponent<Terrain>();ground.transform.position=new Vector3(7,3,9);
            var go=new GameObject("Ground attachment test");go.transform.position=new Vector3(23,7,25);var anchor=go.AddComponent<TerrainAttachment>();anchor.terrain=ground;anchor.foundation=true;anchor.footprint=new Vector2(6,6);anchor.Snap();Check(Mathf.Abs(go.transform.position.y-7)<.01f,"Attachment uses translated terrain origin",report);
            for(int z=13;z<=19;z++)for(int x=13;x<=19;x++)heights[z,x]=.45f;data.SetHeights(0,0,heights);anchor.Snap();Check(go.transform.position.y>20.9f&&go.transform.up==Vector3.up,"Raised ground lifts the entire castle foundation without tilting",report);
            for(int z=0;z<33;z++)for(int x=0;x<33;x++)heights[z,x]=.05f;data.SetHeights(0,0,heights);anchor.Snap();Check(Mathf.Abs(go.transform.position.y-5)<.01f,"Lowered ground lowers the castle",report);
            anchor.foundation=false;anchor.offset=-.15f;anchor.Snap();Check(Mathf.Abs(go.transform.position.y-4.85f)<.01f,"Decorative root keeps intentional burial offset",report);
            Object.DestroyImmediate(go);Object.DestroyImmediate(ground.gameObject);Object.DestroyImmediate(data);
            report.Add("No gameplay simulation or performance scenario executed.");File.WriteAllLines("Docs/MapEditor/RuntimeValidation.txt",report);
        }
        static void RepairWorkshop(){
            var path=File.ReadAllText("Docs/MapEditor/WorkspacePath.txt").Trim();EditorSceneManager.OpenScene(path);var terrain=Object.FindAnyObjectByType<Terrain>();
            var original=terrain.terrainData.GetHeights(0,0,terrain.terrainData.heightmapResolution,terrain.terrainData.heightmapResolution);int existing=Object.FindObjectsByType<TerrainAttachment>(FindObjectsSortMode.None).Length;
            TerrainAttachmentEditor.Snap(terrain,false);EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            var keep=Object.FindObjectsByType<Building>().First(b=>b.def&&b.def.id=="keep");
            Vector3 start=keep.transform.position;float height=terrain.SampleHeight(start);
            Undo.ClearAll();Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();Undo.RegisterCompleteObjectUndo(terrain.terrainData,"Attachment regression");
            var brush=new MapBrush{radius=20,strength=1,heightRate=12};brush.Sculpt(terrain,start,.5f,false);terrain.terrainData.SyncHeightmap();Undo.FlushUndoRecordObjects();Undo.CollapseUndoOperations(group);
            if(keep.transform.position.y<start.y+.2f)throw new Exception("Terrain callback failed to lift workshop keep");
            Undo.PerformUndo();terrain.terrainData.SyncHeightmap();if(Mathf.Abs(keep.transform.position.y-start.y)>.005f||Mathf.Abs(terrain.SampleHeight(start)-height)>.005f)throw new Exception("Undo must restore terrain AND castle");
            Undo.PerformRedo();terrain.terrainData.SyncHeightmap();if(keep.transform.position.y<start.y+.2f)throw new Exception("Redo must restore attached castle height");
            Undo.PerformUndo();terrain.terrainData.SyncHeightmap();Undo.ClearAll();
            var after=terrain.terrainData.GetHeights(0,0,terrain.terrainData.heightmapResolution,terrain.terrainData.heightmapResolution);if(!original.Cast<float>().SequenceEqual(after.Cast<float>()))throw new Exception("User terrain was changed by attachment repair");
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());File.AppendAllText("Docs/MapEditor/RuntimeValidation.txt","PASS workshop sculpt callback + Undo/Redo move castle and terrain together; user heightmap unchanged.\n");
            File.WriteAllText("Docs/MapEditor/TerrainAttachmentRepair.txt",$"Bound authored roots: {Object.FindObjectsByType<TerrainAttachment>(FindObjectsSortMode.None).Length}; previously {existing}. User heightmap preserved; only object roots and attachment components changed.\n");
        }
        public static void Build(){Prepare();KingOrDeath.Editor.PrototypeBuilder.BuildWindows();}
    }
}
