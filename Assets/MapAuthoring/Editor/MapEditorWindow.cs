using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
namespace KingOrDeath.Mapping.Editor {
    public sealed class MapEditorWindow:EditorWindow {
        [SerializeField] MapBrush brush=new MapBrush();
        [SerializeField] Terrain terrain;
        [SerializeField] int tab,category,template=0,mapSize=256;
        [SerializeField] string mapName="MyFrontier",search="";
        [SerializeField] bool active=true,scatter,smoothBlend,erase;
        [SerializeField] GameObject prefab;
        [SerializeField] float objectScale=1,objectYaw,scatterSpacing=3;
        Vector2 scroll;Vector3 hit,lastStamp;bool hasHit,stroke,lower;int undoGroup;double lastTick;float previewPhase;
        GameObject[] palette=Array.Empty<GameObject>();Material ghostMaterial;string status="Выберите шаблон или создайте карту";
        static readonly string[] Tabs={"Рельеф","5 текстур","Объекты","Карта","Скалы"};
        static readonly string[] Shapes={"Мягкая","Жёсткая","Шумовая","Гребень","Квадрат"};
        static readonly string[] Tools={"Поднять / опустить","Сгладить","Задать высоту","Шум рельефа","Террасы"};
        [MenuItem("KING OR DEATH/Map Editor — Редактор карт",false,0)]
        public static void Open(){var w=GetWindow<MapEditorWindow>();w.titleContent=new GUIContent("Редактор карт");w.minSize=new Vector2(370,560);var main=EditorGUIUtility.GetMainWindowPosition();if(!w.docked)w.position=new Rect(main.xMax-440,main.y+110,420,Mathf.Max(560,Mathf.Min(820,main.height-170)));w.Show();}
        void OnEnable(){SceneView.duringSceneGui+=SceneGUI;EditorApplication.update+=Tick;Undo.undoRedoPerformed+=UndoRefresh;RefreshPalette();lastTick=EditorApplication.timeSinceStartup;}
        void OnDisable(){EndStroke();SceneView.duringSceneGui-=SceneGUI;EditorApplication.update-=Tick;Undo.undoRedoPerformed-=UndoRefresh;if(ghostMaterial)DestroyImmediate(ghostMaterial);}
        void UndoRefresh(){if(terrain)terrain.terrainData.SyncHeightmap();SceneView.RepaintAll();Repaint();}
        void Tick(){
            double now=EditorApplication.timeSinceStartup;if(now-lastTick<.05)return;float dt=Mathf.Min(.1f,(float)(now-lastTick));lastTick=now;previewPhase=(float)now;
            if(stroke&&hasHit&&MapFiles.Editable(terrain)&&tab<2){
                int steps=Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(lastStamp,hit)/Mathf.Max(.5f,brush.radius*.15f)),1,32);
                for(int i=1;i<=steps;i++){var p=Vector3.Lerp(lastStamp,hit,(float)i/steps);if(tab==0)brush.Sculpt(terrain,p,dt/steps,lower);else brush.Paint(terrain,p,dt/steps,smoothBlend||lower);}
                lastStamp=hit;EditorUtility.SetDirty(terrain.terrainData);
            }
            if(active&&hasHit)SceneView.RepaintAll();
        }
        void OnGUI(){
            EditorGUILayout.Space(5);EditorGUILayout.LabelField("KING OR DEATH  /  MAP STUDIO",EditorStyles.boldLabel);
            using(new EditorGUILayout.HorizontalScope(EditorStyles.toolbar)){
                active=GUILayout.Toggle(active,"Кисть",EditorStyles.toolbarButton);
                if(GUILayout.Button("Отменить",EditorStyles.toolbarButton)){EndStroke();EditorApplication.delayCall+=()=>Undo.PerformUndo();}
                if(GUILayout.Button("Повторить",EditorStyles.toolbarButton)){EndStroke();EditorApplication.delayCall+=()=>Undo.PerformRedo();}
                if(GUILayout.Button("Сохранить",EditorStyles.toolbarButton))MapFiles.Save();
            }
            var selected=(Terrain)EditorGUILayout.ObjectField("Ландшафт",terrain,typeof(Terrain),true);if(selected!=terrain){EndStroke();terrain=selected;InitLayers();}
            if(!terrain){terrain=Object.FindAnyObjectByType<Terrain>();InitLayers();}
            bool editable=MapFiles.Editable(terrain);
            EditorGUILayout.HelpBox(editable?"Редактируется независимая копия карты":"Шаблон защищён. На вкладке «Карта» создайте независимую копию.",editable?MessageType.Info:MessageType.Warning);
            int next=GUILayout.Toolbar(tab,Tabs);if(next!=tab){EndStroke();tab=next;}
            scroll=EditorGUILayout.BeginScrollView(scroll);
            if(tab<2){BrushControls();if(tab==0)SculptControls();else BlendControls();Filters();}
            else if(tab==2)ObjectControls();else if(tab==3)MapControls();else RockForgeBridge.Draw(RefreshPalette);
            EditorGUILayout.Space();EditorGUILayout.HelpBox(status,MessageType.None);EditorGUILayout.EndScrollView();
            EditorGUILayout.LabelField("ЛКМ — мазок · Shift — вниз / сгладить смесь · [ ] — радиус",EditorStyles.miniLabel);
        }
        void BrushControls(){
            brush.shape=(BrushShape)EditorGUILayout.Popup("Форма кисти",(int)brush.shape,Shapes);
            brush.radius=EditorGUILayout.Slider("Радиус, м",brush.radius,.4f,80);
            brush.strength=EditorGUILayout.Slider("Сила",brush.strength,.01f,1);
            brush.hardness=EditorGUILayout.Slider("Жёсткость края",brush.hardness,0,.95f);
            brush.rotation=EditorGUILayout.Slider("Поворот",brush.rotation,0,360);
            brush.noiseScale=EditorGUILayout.Slider("Частота шума",brush.noiseScale,.01f,1);
            brush.seed=EditorGUILayout.IntField("Seed",brush.seed);
        }
        void SculptControls(){
            brush.sculpt=(SculptMode)EditorGUILayout.Popup("Действие",(int)brush.sculpt,Tools);
            brush.heightRate=EditorGUILayout.Slider("Скорость, м/сек",brush.heightRate,.1f,30);
            brush.targetHeight=EditorGUILayout.FloatField("Целевая высота, м",brush.targetHeight);
            if(brush.sculpt==SculptMode.Flatten)EditorGUILayout.HelpBox("Ctrl+ЛКМ — взять высоту под курсором",MessageType.None);
            if(brush.sculpt==SculptMode.Terrace)brush.terraceStep=EditorGUILayout.Slider("Высота ступени, м",brush.terraceStep,.2f,12);
        }
        void InitLayers(){if(!terrain)return;var layers=terrain.terrainData.terrainLayers;for(int i=0;i<5;i++)if(i<layers.Length&&!brush.layers[i])brush.layers[i]=layers[i];}
        void BlendControls(){
            smoothBlend=EditorGUILayout.Toggle("Сглаживать существующий переход",smoothBlend);
            using(new EditorGUILayout.HorizontalScope()){
                if(GUILayout.Button("Луг"))BlendPreset(new[]{"grass_meadow","grass_dry","dirt_dry","gravel","cliff_rock"});
                if(GUILayout.Button("Берег"))BlendPreset(new[]{"sand_dry","sand_wet","pebbles_shore","dirt_wet","grass_meadow"});
                if(GUILayout.Button("Лес"))BlendPreset(new[]{"forest_floor","grass_lush","dirt_wet","cliff_rock","gravel"});
            }
            EditorGUILayout.LabelField("Смесь из пяти слоёв",EditorStyles.boldLabel);
            if(GUILayout.Button("Новая поставка: трава и брусчатка")){
                brush.layers=new[]{Update2Importer.Layer("grass_green_painted"),Update2Importer.Layer("grass_golden"),Update2Importer.Layer("cobblestone"),AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/StrategyEnv/Generated/TerrainLayers/gravel.terrainlayer"),AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/StrategyEnv/Generated/TerrainLayers/cliff_rock.terrainlayer")};AddLayers();
            }
            float sum=brush.weights.Sum();
            for(int i=0;i<5;i++)using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox)){
                using(new EditorGUILayout.HorizontalScope()){
                    var layer=(TerrainLayer)EditorGUILayout.ObjectField(brush.layers[i],typeof(TerrainLayer),false);
                    if(layer!=brush.layers[i])brush.layers[i]=layer;
                    if(layer&&layer.diffuseTexture)GUILayout.Label(AssetPreview.GetAssetPreview(layer.diffuseTexture)??layer.diffuseTexture,GUILayout.Width(38),GUILayout.Height(38));
                }
                brush.weights[i]=EditorGUILayout.Slider("Доля "+(sum>0?Mathf.RoundToInt(brush.weights[i]/sum*100):0)+"%",brush.weights[i],0,1);
                var own=brush.layers[i];if(own&&AssetDatabase.GetAssetPath(own).StartsWith(MapFiles.Root+"/")){
                    EditorGUI.BeginChangeCheck();float tile=EditorGUILayout.Slider("Тайлинг, м",own.tileSize.x,.5f,30);float normals=EditorGUILayout.Slider("Сила normal map",own.normalScale,0,2);
                    if(EditorGUI.EndChangeCheck()){Undo.RecordObject(own,"Terrain layer appearance");own.tileSize=new Vector2(tile,tile);own.normalScale=normals;EditorUtility.SetDirty(own);}
                }
            }
            brush.noiseAmount=EditorGUILayout.Slider("Неоднородность перехода",brush.noiseAmount,0,1);
            if(GUILayout.Button("Добавить выбранные слои в эту карту"))AddLayers();
            EditorGUILayout.HelpBox("Слои плавно смешиваются в одной точке. Shift разглаживает границы существующего покрытия. Normal map слоя добавляет мелкий рельеф освещения.",MessageType.Info);
            if(terrain){
                int missing=brush.layers.Count(l=>l&&!terrain.terrainData.terrainLayers.Contains(l));
                if(missing>0)EditorGUILayout.HelpBox("Не подключено слоёв: "+missing+". Нажмите кнопку выше.",MessageType.Warning);
            }
        }
        void BlendPreset(string[] names){for(int i=0;i<5;i++)brush.layers[i]=AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/StrategyEnv/Generated/TerrainLayers/"+names[i]+".terrainlayer");AddLayers();}
        void AddLayers(){
            if(!MapFiles.Editable(terrain))return;EndStroke();var data=terrain.terrainData;Undo.RegisterCompleteObjectUndo(data,"Add paint layers");var list=data.terrainLayers.ToList();
            string folder=System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(data)).Replace('\\','/');
            for(int i=0;i<5;i++)if(brush.layers[i]&&!list.Contains(brush.layers[i])){
                var layer=Instantiate(brush.layers[i]);AssetDatabase.CreateAsset(layer,AssetDatabase.GenerateUniqueAssetPath(folder+"/"+layer.name.Replace("(Clone)","")+".terrainlayer"));list.Add(layer);brush.layers[i]=layer;
            }data.terrainLayers=list.ToArray();EditorUtility.SetDirty(data);
        }
        void Filters(){
            EditorGUILayout.Space();EditorGUILayout.LabelField("Ограничить мазок",EditorStyles.boldLabel);
            EditorGUILayout.MinMaxSlider(new GUIContent($"Уклон {brush.minSlope:F0}–{brush.maxSlope:F0}°"),ref brush.minSlope,ref brush.maxSlope,0,90);
            brush.minHeight=EditorGUILayout.FloatField("Высота от",brush.minHeight);brush.maxHeight=EditorGUILayout.FloatField("Высота до",brush.maxHeight);
        }
        void RefreshPalette(){
            palette=AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/_Game/Prefabs/Kit","Assets/Map01Content/LegacyArt/Prefabs","Assets/StrategyEnv/Generated/Prefabs","Assets/RockForge","Assets/VegetationV2/Prefabs"}.Where(AssetDatabase.IsValidFolder).ToArray()).Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<GameObject>).Where(p=>p).OrderBy(p=>p.name).ToArray();Repaint();
        }
        void ObjectControls(){
            VegetationWindPreview.Enabled=EditorGUILayout.Toggle("Предпросмотр ветра",VegetationWindPreview.Enabled);
            erase=EditorGUILayout.Toggle("Ластик размещённых объектов",erase);scatter=EditorGUILayout.Toggle("Кисть расстановки",scatter);
            objectScale=EditorGUILayout.Slider("Масштаб",objectScale,.2f,3);objectYaw=EditorGUILayout.Slider("Поворот",objectYaw,0,360);scatterSpacing=EditorGUILayout.Slider("Минимальное расстояние, м",scatterSpacing,.5f,12);
            category=EditorGUILayout.Popup("Категория",category,new[]{"Все","Скалы Rock Forge","Здания","Природа","Юниты"});search=EditorGUILayout.TextField("Поиск",search);
            if(GUILayout.Button("Обновить каталог"))RefreshPalette();
            var filtered=palette.Where(p=>p&&p.name.IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0&&Category(p)).ToArray();
            for(int start=0;start<filtered.Length;start+=3)using(new EditorGUILayout.HorizontalScope())for(int j=start;j<Mathf.Min(start+3,filtered.Length);j++){
                var item=filtered[j];var image=AssetPreview.GetAssetPreview(item)??AssetPreview.GetMiniThumbnail(item);var old=GUI.backgroundColor;if(item==prefab)GUI.backgroundColor=new Color(.35f,.8f,.65f);
                var style=new GUIStyle(GUI.skin.button){imagePosition=ImagePosition.ImageAbove,fontSize=10,wordWrap=true};if(GUILayout.Button(new GUIContent(item.name,image),style,GUILayout.Width(Mathf.Max(90,(position.width-44)/3)),GUILayout.Height(94)))prefab=item;GUI.backgroundColor=old;
            }
            if(prefab)EditorGUILayout.LabelField("Выбрано: "+prefab.name,EditorStyles.boldLabel);Filters();
        }
        bool Category(GameObject p){var path=AssetDatabase.GetAssetPath(p);return category==0||category==1&&path.StartsWith("Assets/RockForge")||category==2&&path.Contains("Buildings")||category==3&&(path.Contains("Nature")||path.Contains("Rocks")||path.Contains("VegetationV2"))||category==4&&path.Contains("Units");}
        void MapControls(){
            mapName=EditorGUILayout.TextField("Имя новой карты",mapName);template=EditorGUILayout.Popup("Шаблон",template,new[]{"Текущая сцена","Первый рубеж","Каменный брод","Map01"});
            if(GUILayout.Button("Создать независимую копию",GUILayout.Height(32))){EndStroke();string[] paths={"","Assets/_Game/Scenes/Frontier.unity","Assets/_Game/Scenes/StoneFord.unity","Assets/Map01Content/Scenes/Map01.unity"};terrain=MapFiles.CopyScene(paths[template],mapName);brush.layers=new TerrainLayer[5];InitLayers();Frame();}
            mapSize=EditorGUILayout.IntPopup("Размер пустой карты",mapSize,new[]{"128 × 128 м","256 × 256 м","512 × 512 м","1024 × 1024 м"},new[]{128,256,512,1024});
            if(GUILayout.Button("Создать пустой ландшафт")){EndStroke();terrain=MapFiles.Empty(mapName,mapSize);brush.layers=new TerrainLayer[5];InitLayers();Frame();}
            EditorGUILayout.HelpBox("У копии свои TerrainData, слои и материал. Исходные карты и префабы остаются шаблонами. Пустая карта содержит окружение; для игровой карты используйте копию «Первого рубежа» или «Каменного брода».",MessageType.Info);
            using(new EditorGUI.DisabledScope(!MapFiles.Editable(terrain))){
                var level=Object.FindAnyObjectByType<Level>();if(level){
                    EditorGUI.BeginChangeCheck();float water=EditorGUILayout.FloatField("Уровень воды (игровое правило)",level.waterLevel);float ford=EditorGUILayout.Slider("Глубина брода",level.fordDepth,0,3);float slope=EditorGUILayout.Slider("Проходимый уклон",level.maxSlope,5,60);
                    if(EditorGUI.EndChangeCheck()){Undo.RecordObject(level,"Map rules");level.waterLevel=water;level.fordDepth=ford;level.maxSlope=slope;EditorUtility.SetDirty(level);EditorSceneManager.MarkSceneDirty(level.gameObject.scene);}
                }
                if(GUILayout.Button("Сохранить карту"))MapFiles.Save();
                if(GUILayout.Button("Показать папку карты"))EditorUtility.RevealInFinder(System.IO.Path.GetFullPath(System.IO.Path.GetDirectoryName(SceneManager.GetActiveScene().path)));
            }
        }
        void Frame(){if(terrain&&SceneView.lastActiveSceneView)SceneView.lastActiveSceneView.LookAt(terrain.transform.position+terrain.terrainData.size*.5f,Quaternion.Euler(48,35,0),terrain.terrainData.size.x*.55f);status="Карта готова: "+SceneManager.GetActiveScene().path;}
        void EndStroke(){if(!stroke)return;stroke=false;if(terrain)terrain.terrainData.SyncHeightmap();Undo.CollapseUndoOperations(undoGroup);EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());}
        void SceneGUI(SceneView view){
            if(!active||!terrain||tab>2||EditorApplication.isPlaying)return;var e=Event.current;
            if(e.type==EventType.MouseLeaveWindow||e.type==EventType.Ignore){EndStroke();return;}
            if(e.type==EventType.KeyDown&&(e.keyCode==KeyCode.LeftBracket||e.keyCode==KeyCode.RightBracket)){brush.radius=Mathf.Clamp(brush.radius*(e.keyCode==KeyCode.RightBracket?1.15f:1/1.15f),.4f,80);e.Use();Repaint();}
            var ray=HandleUtility.GUIPointToWorldRay(e.mousePosition);hasHit=terrain.GetComponent<TerrainCollider>().Raycast(ray,out var rayHit,10000);if(hasHit)hit=rayHit.point;lower=e.shift;
            if(e.type==EventType.MouseUp&&e.button==0){EndStroke();if(GUIUtility.hotControl!=0)GUIUtility.hotControl=0;}
            if(e.type==EventType.KeyDown&&e.keyCode==KeyCode.Escape){EndStroke();active=false;e.Use();Repaint();return;}
            if(e.alt){EndStroke();return;}if(!hasHit)return;
            int control=GUIUtility.GetControlID("KODMapBrush".GetHashCode(),FocusType.Passive);if(e.type==EventType.Layout)HandleUtility.AddDefaultControl(control);
            if(e.type==EventType.Repaint)DrawPreview();
            if(e.type==EventType.MouseDown&&e.button==0){
                if(!MapFiles.Editable(terrain)){status="Сначала создайте копию на вкладке «Карта»";Repaint();e.Use();return;}
                if(e.control&&tab==0){brush.targetHeight=hit.y;Repaint();e.Use();return;}
                Undo.IncrementCurrentGroup();undoGroup=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Map brush stroke");stroke=true;lastStamp=hit;GUIUtility.hotControl=control;
                if(tab<2){if(tab==0)TerrainAttachmentEditor.Prepare(terrain);Undo.RegisterCompleteObjectUndo(terrain.terrainData,"Terrain stroke");if(tab==0)brush.Sculpt(terrain,hit,.05f,lower);else brush.Paint(terrain,hit,.05f,smoothBlend||lower);}
                else PlaceOrErase();e.Use();
            }
            if(e.type==EventType.MouseDrag&&stroke&&e.button==0){if(tab==2&&Vector3.Distance(lastStamp,hit)>scatterSpacing){PlaceOrErase();lastStamp=hit;}e.Use();}
        }
        Bounds PrefabBounds(){if(!prefab)return new Bounds(Vector3.zero,Vector3.one);var renderers=prefab.GetComponentsInChildren<Renderer>();var bounds=new Bounds(Vector3.zero,Vector3.zero);bool first=true;foreach(var r in renderers){if(first){bounds=r.bounds;first=false;}else bounds.Encapsulate(r.bounds);}return bounds;}
        bool CanPlace(Vector3 p,out string reason){
            var offset=p-terrain.transform.position;var extent=terrain.terrainData.size;
            if(offset.x<0||offset.z<0||offset.x>extent.x||offset.z>extent.z){reason="За границей карты";return false;}
            reason="";if(!prefab){reason="Выберите объект";return false;}if(!brush.Accept(terrain,p)){reason="За пределами фильтра высоты / уклона";return false;}
            var building=prefab.GetComponent<Building>();if(building){
                var size=building.footprint*objectScale;float lo=float.MaxValue,hi=float.MinValue;var rotation=Quaternion.Euler(0,objectYaw,0);
                int nx=Mathf.CeilToInt(size.x/.65f),nz=Mathf.CeilToInt(size.y/.65f);
                for(int ix=0;ix<=nx;ix++)for(int iz=0;iz<=nz;iz++){float x=Mathf.Lerp(-size.x/2,size.x/2,(float)ix/nx),z=Mathf.Lerp(-size.y/2,size.y/2,(float)iz/nz);var q=p+rotation*new Vector3(x,0,z);float h=terrain.SampleHeight(q)+terrain.transform.position.y;lo=Mathf.Min(lo,h);hi=Mathf.Max(hi,h);var local=q-terrain.transform.position;var ts=terrain.terrainData.size;if(local.x<0||local.z<0||local.x>ts.x||local.z>ts.z||terrain.terrainData.GetSteepness(local.x/ts.x,local.z/ts.z)>7){reason="Основание вне карты или уклон больше 7°";return false;}}
                if(hi-lo>.45f){reason="Перепад основания больше 0,45 м";return false;}
                var level=Object.FindAnyObjectByType<Level>();if(level&&lo<level.waterLevel){reason="Основание под водой";return false;}
            }
            var bounds=PrefabBounds();var center=p+Quaternion.Euler(0,objectYaw,0)*(bounds.center*objectScale);var extents=bounds.extents*objectScale*.9f;extents.y=Mathf.Max(.2f,extents.y);
            Physics.SyncTransforms();foreach(var collider in Physics.OverlapBox(center,extents,Quaternion.Euler(0,objectYaw,0)))if(!(collider is TerrainCollider)){reason="Пересечение с объектом";return false;}
            return true;
        }
        void PlaceOrErase(){
            if(erase){foreach(var marker in Object.FindObjectsByType<MapPlacedObject>())if(Vector2.Distance(new Vector2(marker.transform.position.x,marker.transform.position.z),new Vector2(hit.x,hit.z))<brush.radius)Undo.DestroyObjectImmediate(marker.gameObject);return;}
            if(!prefab)return;int count=scatter?5:1;
            for(int i=0;i<count;i++){
                Vector3 p=hit;if(scatter){var random=UnityEngine.Random.insideUnitCircle*brush.radius;p+=new Vector3(random.x,0,random.y);p.y=terrain.SampleHeight(p)+terrain.transform.position.y;}
                bool close=Object.FindObjectsByType<MapPlacedObject>().Any(o=>Vector3.Distance(o.transform.position,p)<scatterSpacing);
                if(close||!CanPlace(p,out status))continue;
                var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab);Undo.RegisterCreatedObjectUndo(go,"Place map object");go.transform.SetPositionAndRotation(p,Quaternion.Euler(0,objectYaw,0));go.transform.localScale*=objectScale;
                Undo.AddComponent<MapPlacedObject>(go).sourceAsset=AssetDatabase.GetAssetPath(prefab);status="Размещён: "+prefab.name;
            }Repaint();
        }
        void DrawPreview(){
            bool valid=MapFiles.Editable(terrain);if(tab==2&&!erase)valid&=CanPlace(hit,out _);
            Color color=!valid?new Color(1,.3f,.24f):tab==1?new Color(.35f,.85f,.75f):new Color(.3f,.65f,1);
            var depth=Handles.zTest;Handles.zTest=CompareFunction.LessEqual;float radius=brush.radius;
            if(tab==2&&!scatter&&!erase)radius=Mathf.Max(PrefabBounds().extents.x,PrefabBounds().extents.z)*objectScale;
            for(int ring=0;ring<2;ring++){
                var points=new Vector3[97];float factor=ring==0?1:.2f+Mathf.Repeat(previewPhase*.38f, .8f);
                for(int i=0;i<points.Length;i++){float a=i*Mathf.PI*2/96;var direction=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));if(tab<2&&brush.shape==BrushShape.Square)direction/=Mathf.Max(Mathf.Abs(direction.x),Mathf.Abs(direction.z));var p=hit+Quaternion.Euler(0,brush.rotation,0)*direction*radius*factor;p.y=terrain.SampleHeight(p)+terrain.transform.position.y+.15f;points[i]=p;}
                Handles.color=new Color(color.r,color.g,color.b,ring==0?.95f:.35f);Handles.DrawAAPolyLine(ring==0?3:1.5f,points);
            }
            if(tab<2){
                if(brush.shape==BrushShape.Square){float angle=brush.rotation*Mathf.Deg2Rad;radius*=Mathf.Abs(Mathf.Cos(angle))+Mathf.Abs(Mathf.Sin(angle));}
                const int n=13;float step=radius*2/(n-1);
                for(int z=0;z<n-1;z++)for(int x=0;x<n-1;x++){
                    var p=hit+new Vector3(-radius+(x+.5f)*step,0,-radius+(z+.5f)*step);float mask=brush.Mask(p,hit);if(mask<.02f||!brush.Accept(terrain,p))continue;
                    var quad=new Vector3[4];int[] dx={0,1,1,0},dz={0,0,1,1};
                    for(int k=0;k<4;k++){var q=hit+new Vector3(-radius+(x+dx[k])*step,0,-radius+(z+dz[k])*step);q.y=terrain.SampleHeight(q)+terrain.transform.position.y;
                        if(tab==0){float avg=0;foreach(var offset in new[]{Vector3.left,Vector3.right,Vector3.forward,Vector3.back})avg+=terrain.SampleHeight(q+offset)+terrain.transform.position.y;q.y=brush.SculptHeight(q.y,avg/4,q,hit,.45f,lower);}q.y+=.09f;quad[k]=q;}
                    Handles.color=new Color(color.r,color.g,color.b,.09f+mask*.18f);Handles.DrawAAConvexPolygon(quad);
                }
                if(tab==0){Handles.color=color;float direction=lower?-1:1;Handles.ArrowHandleCap(0,hit+Vector3.up*.2f,Quaternion.LookRotation(Vector3.up*direction),1.2f+.3f*Mathf.Sin(previewPhase*3),EventType.Repaint);}
            }
            else if(prefab&&!erase){
                if(!ghostMaterial){ghostMaterial=new Material(Shader.Find("Hidden/Internal-Colored")){hideFlags=HideFlags.HideAndDontSave};ghostMaterial.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);ghostMaterial.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);ghostMaterial.SetInt("_Cull",(int)CullMode.Off);ghostMaterial.SetInt("_ZWrite",0);}
                ghostMaterial.SetColor("_Color",new Color(color.r,color.g,color.b,.25f));ghostMaterial.SetPass(0);var matrix=Matrix4x4.TRS(hit,Quaternion.Euler(0,objectYaw,0),Vector3.one*objectScale);
                var lod=prefab.GetComponent<LODGroup>();var filters=lod?lod.GetLODs()[0].renderers.Select(r=>r.GetComponent<MeshFilter>()).Where(f=>f).ToArray():prefab.GetComponentsInChildren<MeshFilter>();
                foreach(var filter in filters)if(filter.sharedMesh)Graphics.DrawMeshNow(filter.sharedMesh,matrix*prefab.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix);
            }
            Handles.zTest=depth;Handles.Label(hit+Vector3.up*1.4f,$"{Tabs[tab]} · {hit.x:F1}, {hit.z:F1} · h {hit.y:F2} м"+(valid?"":" · шаблон / запрещено"));
        }
    }
}
