using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace KingOrDeath.Mapping {
    public sealed partial class RuntimeMapEditor : MonoBehaviour {
        public RuntimeMapCatalog catalog;
        public MapDocument document;
        public Terrain terrain;
        public readonly List<RuntimeMapObject> placed = new List<RuntimeMapObject>();
        public MapBrush brush = new MapBrush();
        Camera view;
        Transform world, objectsRoot;
        readonly List<byte[]> undo = new List<byte[]>(), redo = new List<byte[]>();
        int tool, selectedItem, slot; CastleOccupant occupant;
        float yaw, scale = 1, distance = 155, azimuth = 30, elevation = 48;
        Vector3 focus, hit, previousHit;
        bool pointerOverUI, hasHit, stroke, dirty, smoothPaint, scatter;
        float spacing=4; Vector2 lastMouse;
        LineRenderer ring; GameObject ghost; int ghostItem=-1; Material ringMaterial, ghostMaterial, waterMaterial; GameObject water;
        byte[] beforeStroke;
        UIDocument ui;
        VisualElement root, controls, modal, sidebar;
        Label notice, titleLabel; string status = "Создайте карту или откройте сохранённую";

        public void Initialize(RuntimeMapCatalog assets,PanelSettings panel) {
            catalog=assets;
            world=new GameObject("Map environment").transform;world.SetParent(transform);
            objectsRoot=new GameObject("Authored objects").transform;objectsRoot.SetParent(world);
            view=new GameObject("Editor camera",typeof(Camera),typeof(AudioListener)).GetComponent<Camera>();view.transform.SetParent(transform);view.tag="MainCamera";view.fieldOfView=48;view.farClipPlane=2500;view.clearFlags=CameraClearFlags.SolidColor;view.backgroundColor=new Color(.16f,.22f,.27f);
            var sun=new GameObject("Map sun").AddComponent<Light>();sun.transform.SetParent(transform);sun.type=LightType.Directional;sun.intensity=1.1f;sun.shadows=LightShadows.Soft;sun.transform.rotation=Quaternion.Euler(48,-30,0);
            RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.35f,.39f,.43f);RenderSettings.fog=false;
            ringMaterial=new Material(Shader.Find("Universal Render Pipeline/Unlit"));ringMaterial.SetColor("_BaseColor",new Color(.3f,.85f,1));
            ring=new GameObject("Brush preview").AddComponent<LineRenderer>();ring.transform.SetParent(transform);ring.sharedMaterial=ringMaterial;ring.positionCount=97;ring.widthMultiplier=.16f;ring.useWorldSpace=true;ring.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            ghostMaterial=new Material(ringMaterial);ghostMaterial.SetColor("_BaseColor",new Color(.3f,.85f,.75f));
            waterMaterial=new Material(ringMaterial);waterMaterial.SetColor("_BaseColor",new Color(.12f,.35f,.43f));
            ui=gameObject.AddComponent<UIDocument>();ui.panelSettings=panel;ui.sortingOrder=50;root=ui.rootVisualElement;
            BuildUI();NewMap(256);Shader.SetGlobalFloat("_KODWindPreview",0);Shader.SetGlobalFloat("_VegPushCount",0);
        }
        public void NewMap(int metres) {
            var map=new MapDocument{size=new Vector3(metres,128,metres),layerIds=catalog.layers.Select(l=>l.name).ToArray()};
            map.heights=Enumerable.Repeat(.08f,257*257).ToArray();map.splats=new float[256*256*map.layerIds.Length];for(int i=0;i<256*256;i++)map.splats[i*map.layerIds.Length]=1;
            Apply(map);undo.Clear();redo.Clear();dirty=false;focus=new Vector3(metres*.5f,10,metres*.5f);distance=metres*.65f;SetStatus("Пустая карта готова. Начните с рельефа или стартовых замков.");
        }
        public MapDocument Capture() {
            var data=terrain.terrainData;var h=data.GetHeights(0,0,257,257);var a=data.GetAlphamaps(0,0,256,256);
            document.heights=new float[h.Length];Buffer.BlockCopy(h,0,document.heights,0,h.Length*sizeof(float));document.splats=new float[a.Length];Buffer.BlockCopy(a,0,document.splats,0,a.Length*sizeof(float));
            document.objects=placed.Where(p=>p).Select(p=>{p.data.position=p.transform.position;p.data.yaw=p.transform.eulerAngles.y;p.data.scale=p.transform.localScale.x;p.data.groundOffset=p.attachment.offset;return p.data;}).ToArray();return document;
        }
        public void Apply(MapDocument map) {
            map.Validate(catalog);
            selection=null;moving=false;
            // Validation completes before replacing the current map.
            if(terrain){var old=terrain.terrainData;terrain.gameObject.SetActive(false);Destroy(terrain.gameObject);Destroy(old);}
            foreach(var p in placed)if(p){p.gameObject.SetActive(false);Destroy(p.gameObject);}placed.Clear();
            document=map;var data=new TerrainData{heightmapResolution=257,alphamapResolution=256,size=map.size};data.terrainLayers=map.layerIds.Select(id=>catalog.layers.First(l=>l.name==id)).ToArray();
            var h=new float[257,257];Buffer.BlockCopy(map.heights,0,h,0,map.heights.Length*sizeof(float));data.SetHeights(0,0,h);
            var a=new float[256,256,map.layerIds.Length];Buffer.BlockCopy(map.splats,0,a,0,map.splats.Length*sizeof(float));data.SetAlphamaps(0,0,a);
            terrain=Terrain.CreateTerrainGameObject(data).GetComponent<Terrain>();terrain.transform.SetParent(world);terrain.materialTemplate=catalog.terrainMaterial;terrain.heightmapPixelError=3;
            foreach(var o in map.objects)Spawn(o);
            for(int i=0;i<5;i++)brush.layers[i]=data.terrainLayers[i];UpdateWater();RebuildControls();UpdateTitle();
        }
        void UpdateWater() {
            if(!water){water=GameObject.CreatePrimitive(PrimitiveType.Plane);water.name="Water level";water.transform.SetParent(world);Destroy(water.GetComponent<Collider>());water.GetComponent<Renderer>().sharedMaterial=waterMaterial;}
            water.transform.position=new Vector3(document.size.x*.5f,document.waterLevel,document.size.z*.5f);water.transform.localScale=new Vector3(document.size.x/10,1,document.size.z/10);
        }
        RuntimeMapObject Spawn(MapObjectData data) {
            var item=catalog.Find(data.assetId);var go=Instantiate(item.prefab,objectsRoot);go.name=item.title;go.transform.SetPositionAndRotation(data.position,Quaternion.Euler(0,data.yaw,0));go.transform.localScale=Vector3.one*data.scale;
            var marker=go.AddComponent<RuntimeMapObject>();marker.data=data;marker.attachment=go.AddComponent<TerrainAttachment>();marker.attachment.terrain=terrain;marker.attachment.foundation=item.building;marker.attachment.footprint=item.footprint;marker.attachment.offset=data.groundOffset;marker.attachment.Snap();placed.Add(marker);return marker;
        }
        void FollowTerrain() {foreach(var p in placed)if(p)p.attachment.Snap();}
        void StartStroke() {beforeStroke=MapStorage.Encode(Capture(),catalog);stroke=true;previousHit=hit;}
        void EndStroke() {if(!stroke)return;stroke=false;terrain.terrainData.SyncHeightmap();FollowTerrain();if(beforeStroke!=null){undo.Add(beforeStroke);redo.Clear();TrimHistory();beforeStroke=null;}dirty=true;UpdateTitle();}
        void TrimHistory(){while(undo.Count>12||undo.Sum(b=>(long)b.Length)>64*1024*1024)undo.RemoveAt(0);}
        void Remember(){EndStroke();undo.Add(MapStorage.Encode(Capture(),catalog));redo.Clear();TrimHistory();dirty=true;}
        void History(bool forward) {
            EndStroke();var source=forward?redo:undo;var target=forward?undo:redo;if(source.Count==0)return;
            var next=MapStorage.Decode(source[source.Count-1],catalog);target.Add(MapStorage.Encode(Capture(),catalog));source.RemoveAt(source.Count-1);Apply(next);dirty=true;UpdateTitle();SetStatus(forward?"Действие повторено":"Действие отменено");
        }
        bool Placement(Vector3 p,RuntimeMapCatalog.Item item,out string reason) {
            reason="";var size=item.footprint*scale;float min=float.MaxValue,max=float.MinValue;
            int n=item.building?10:0;
            for(int z=0;z<=n;z++)for(int x=0;x<=n;x++){
                var q=n==0?p:p+Quaternion.Euler(0,yaw,0)*new Vector3((x/(float)n-.5f)*size.x,0,(z/(float)n-.5f)*size.y);
                if(q.x<0||q.z<0||q.x>document.size.x||q.z>document.size.z){reason="Основание выходит за край карты";return false;}
                float h=terrain.SampleHeight(q);min=Mathf.Min(h,min);max=Mathf.Max(h,max);
                if(item.building&&terrain.terrainData.GetSteepness(q.x/document.size.x,q.z/document.size.z)>7){reason="Для здания нужен уклон не более 7°";return false;}
            }
            if(min<document.waterLevel){reason="Под водой размещать нельзя";return false;}
            if(item.building&&max-min>.45f){reason="Выровняйте площадку: перепад больше 0,45 м";return false;}
            if(item.castle&&placed.Any(o=>o.data.castleSlot==slot)){reason="Это стартовое место уже занято. Выберите другое или переместите замок.";return false;}
            if(item.castle&&occupant==CastleOccupant.Player&&placed.Any(o=>o.data.castleSlot>=0&&o.data.occupant==CastleOccupant.Player)){reason="Место игрока уже установлено; для остальных выберите бота";return false;}
            foreach(var other in placed){var old=catalog.Find(other.data.assetId);float gap=item.building||old.building?(Mathf.Max(size.x,size.y)+Mathf.Max(old.footprint.x,old.footprint.y)*other.data.scale)*.5f:.7f;if(Vector2.Distance(new Vector2(p.x,p.z),new Vector2(other.transform.position.x,other.transform.position.z))<gap){reason="Объекты пересекаются";return false;}}
            return true;
        }
        void StampObject(Vector3 p) {
            if(placed.Count>=12000){SetStatus("Достигнут предел объектов карты");return;}var item=catalog.items[selectedItem];
            if(!Placement(p,item,out var reason)){SetStatus(reason);return;}
            Spawn(new MapObjectData{instanceId=Guid.NewGuid().ToString("N"),assetId=item.id,position=p,yaw=yaw,scale=scale,castleSlot=item.castle?slot:-1,occupant=occupant});
            SetStatus(item.castle?$"Место {slot+1}: {(occupant==CastleOccupant.Player?"игрок":"бот")}":item.title);
        }
        void Update() {
            if(!terrain||root==null)return;
            bool dialog=modal!=null;var mouse=(Vector2)Input.mousePosition;
            bool textFocus=root.focusController?.focusedElement is TextField || root.focusController?.focusedElement is TextElement;
            var screenPoint=new Vector2(mouse.x,Screen.height-mouse.y);var panelPoint=RuntimePanelUtils.ScreenToPanel(root.panel,screenPoint);var picked=root.panel.Pick(panelPoint);
            pointerOverUI=dialog||(picked!=null&&picked!=root);
            if(!dialog&&!textFocus){
                if(Input.GetKeyDown(KeyCode.Escape)){EndStroke();if(moving){moving=false;SetStatus("Перемещение отменено");}else ConfirmExit();return;}
                if(Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl)){if(Input.GetKeyDown(KeyCode.Z))History(false);if(Input.GetKeyDown(KeyCode.Y))History(true);if(Input.GetKeyDown(KeyCode.S))SaveMap();}
                Vector3 right=Quaternion.Euler(0,azimuth,0)*Vector3.right,forward=Quaternion.Euler(0,azimuth,0)*Vector3.forward;
                float dx=(Input.GetKey(KeyCode.D)?1:0)-(Input.GetKey(KeyCode.A)?1:0),dz=(Input.GetKey(KeyCode.W)?1:0)-(Input.GetKey(KeyCode.S)?1:0);
                if(!Input.GetKey(KeyCode.LeftControl))focus+=(right*dx+forward*dz)*distance*.45f*Time.unscaledDeltaTime;
                if(!pointerOverUI){distance=Mathf.Clamp(distance-Input.mouseScrollDelta.y*distance*.08f,15,900);if(Input.GetMouseButton(2)){focus-=right*(mouse.x-lastMouse.x)*distance*.0015f;focus-=forward*(mouse.y-lastMouse.y)*distance*.0015f;}if(Input.GetMouseButton(1)){azimuth+=(mouse.x-lastMouse.x)*.25f;elevation=Mathf.Clamp(elevation-(mouse.y-lastMouse.y)*.15f,25,78);}}
            }
            lastMouse=mouse;focus.x=Mathf.Clamp(focus.x,0,document.size.x);focus.z=Mathf.Clamp(focus.z,0,document.size.z);focus.y=terrain.SampleHeight(focus);
            view.transform.rotation=Quaternion.Euler(elevation,azimuth,0);view.transform.position=focus-view.transform.forward*distance;
            hasHit=!pointerOverUI&&terrain.GetComponent<TerrainCollider>().Raycast(view.ScreenPointToRay(mouse),out _,5000);
            if(hasHit){terrain.GetComponent<TerrainCollider>().Raycast(view.ScreenPointToRay(mouse),out var info,5000);hit=info.point;}
            if(Input.GetMouseButtonUp(0)||pointerOverUI||!hasHit)EndStroke();
            if(hasHit&&!dialog){
                if(Input.GetMouseButtonDown(0)){
                    if(tool==3){SelectObject();}
                    else {StartStroke();if(tool==2)StampObject(hit);}
                }
                if(stroke&&Input.GetMouseButton(0)){
                    bool lower=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);float dt=Mathf.Min(.05f,Time.unscaledDeltaTime);
                    if(tool<2){int n=Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(previousHit,hit)/Mathf.Max(.5f,brush.radius*.2f)),1,24);for(int i=1;i<=n;i++){var p=Vector3.Lerp(previousHit,hit,i/(float)n);if(tool==0)brush.Sculpt(terrain,p,dt/n,lower);else brush.Paint(terrain,p,dt/n,smoothPaint||lower);}if(tool==0)FollowTerrain();previousHit=hit;}
                    else if(tool==2&&scatter&&!catalog.items[selectedItem].building&&Vector3.Distance(previousHit,hit)>spacing){StampObject(hit);previousHit=hit;}
                }
            }
            Preview();
        }
        void Preview(){
            ring.enabled=hasHit&&tool<3;if(!ring.enabled){if(ghost)ghost.SetActive(false);return;}
            var item=catalog.items[selectedItem];bool valid=tool!=2||Placement(hit,item,out _);var color=valid?new Color(.3f,.85f,.8f):new Color(1,.3f,.2f);ringMaterial.SetColor("_BaseColor",color);ring.widthMultiplier=.12f+.035f*Mathf.Sin(Time.unscaledTime*5);
            float radius=tool==2?Mathf.Max(.6f,Mathf.Max(item.footprint.x,item.footprint.y)*scale*.5f):brush.radius;
            for(int i=0;i<97;i++){float a=i*Mathf.PI*2/96;var d=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));if(tool<2&&brush.shape==BrushShape.Square)d/=Mathf.Max(Mathf.Abs(d.x),Mathf.Abs(d.z));var p=hit+Quaternion.Euler(0,brush.rotation,0)*d*radius;p.y=terrain.SampleHeight(p)+.15f;ring.SetPosition(i,p);}
            if(tool==2){if(ghostItem!=selectedItem||!ghost){if(ghost)Destroy(ghost);ghost=Instantiate(item.prefab,transform);ghost.name="Placement preview";foreach(var c in ghost.GetComponentsInChildren<Collider>())c.enabled=false;foreach(var r in ghost.GetComponentsInChildren<Renderer>()){r.sharedMaterials=Enumerable.Repeat(ghostMaterial,r.sharedMaterials.Length).ToArray();r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;}ghostItem=selectedItem;}ghost.SetActive(true);ghostMaterial.SetColor("_BaseColor",color);var p=hit;p.y=TerrainAttachment.Support(terrain,p,Quaternion.Euler(0,yaw,0),item.footprint*scale,item.building);ghost.transform.SetPositionAndRotation(p,Quaternion.Euler(0,yaw,0));ghost.transform.localScale=Vector3.one*scale;}else if(ghost)ghost.SetActive(false);
        }
        void OnApplicationFocus(bool focus){if(!focus)EndStroke();}
        void OnDestroy(){if(terrain)Destroy(terrain.terrainData);if(ringMaterial)Destroy(ringMaterial);if(ghostMaterial)Destroy(ghostMaterial);if(waterMaterial)Destroy(waterMaterial);}
        void SetStatus(string message){status=message;if(notice!=null)notice.text=message;}
        void UpdateTitle(){if(titleLabel!=null)titleLabel.text=(dirty?"● ":"")+document.title+"  ·  "+document.size.x+" м";}
    }
}
