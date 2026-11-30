using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace KingOrDeath.Mapping {
    public sealed partial class RuntimeMapEditor {
        RuntimeMapObject selection;
        bool moving;
        void BuildUI(){
            var style=Resources.Load<StyleSheet>("RuntimeMapEditor");if(style)root.styleSheets.Add(style);root.AddToClassList("map-studio");
            root.style.flexGrow=1;root.pickingMode=PickingMode.Ignore;
            var header=new VisualElement();header.style.flexDirection=FlexDirection.Row;header.style.height=48;header.style.backgroundColor=new Color(.07f,.10f,.12f,.97f);root.Add(header);
            titleLabel=new Label("РЕДАКТОР КАРТ");titleLabel.style.fontSize=19;titleLabel.style.color=new Color(.95f,.85f,.58f);titleLabel.style.flexGrow=1;titleLabel.style.marginLeft=16;titleLabel.style.unityTextAlign=TextAnchor.MiddleLeft;header.Add(titleLabel);
            Button(header,"Новая",()=>Guard(()=>ShowNew()));Button(header,"Мои карты",()=>Guard(()=>ShowLibrary()));Button(header,"Сохранить",SaveMap);Button(header,"Отмена",()=>History(false));Button(header,"Повтор",()=>History(true));Button(header,"В меню",ConfirmExit);
            sidebar=new VisualElement();sidebar.style.position=Position.Absolute;sidebar.style.top=56;sidebar.style.left=8;sidebar.style.bottom=50;sidebar.style.width=310;sidebar.style.backgroundColor=new Color(.08f,.12f,.14f,.96f);sidebar.style.paddingLeft=10;sidebar.style.paddingRight=10;sidebar.style.paddingTop=10;root.Add(sidebar);
            var tabs=new VisualElement();tabs.style.flexDirection=FlexDirection.Row;tabs.style.flexWrap=Wrap.Wrap;sidebar.Add(tabs);
            string[] names={"Рельеф","5 текстур","Объекты","Выбор"};for(int i=0;i<names.Length;i++){int t=i;Button(tabs,names[i],()=>{EndStroke();tool=t;moving=false;RebuildControls();});}
            controls=new ScrollView();controls.style.flexGrow=1;sidebar.Add(controls);
            notice=new Label(status);notice.style.position=Position.Absolute;notice.style.left=8;notice.style.right=8;notice.style.bottom=8;notice.style.minHeight=32;notice.style.paddingLeft=12;notice.style.paddingTop=8;notice.style.backgroundColor=new Color(.07f,.1f,.12f,.95f);notice.style.color=Color.white;root.Add(notice);
            root.style.color=new Color(.9f,.92f,.9f);root.style.fontSize=14;
        }
        static Button Button(VisualElement parent,string label,Action clicked){var b=new Button(clicked){text=label};b.style.minHeight=30;b.style.marginTop=3;b.style.marginBottom=3;parent.Add(b);return b;}
        static void Label(VisualElement parent,string value){var l=new Label(value);l.style.whiteSpace=WhiteSpace.Normal;l.style.marginTop=8;l.style.marginBottom=6;parent.Add(l);}
        static void Slider(VisualElement parent,string name,float min,float max,float value,Action<float> change){var s=new Slider(name,min,max){value=value,showInputField=true};s.style.marginTop=8;parent.Add(s);s.RegisterValueChangedCallback(e=>change(e.newValue));}
        static void Choice(VisualElement parent,string name,string[] choices,int index,Action<int> change){var d=new DropdownField(name,choices.ToList(),Mathf.Clamp(index,0,choices.Length-1));d.style.marginTop=8;parent.Add(d);d.RegisterValueChangedCallback(e=>change(d.index));}
        void RebuildControls(){
            if(controls==null||document==null)return;controls.Clear();
            var title=new TextField("Название"){value=document.title,maxLength=80};controls.Add(title);title.RegisterValueChangedCallback(e=>{document.title=string.IsNullOrWhiteSpace(e.newValue)?"Новая карта":e.newValue;dirty=true;UpdateTitle();});
            Label(controls,"WASD — камера · колесо — зум\nПКМ — поворот · СКМ — сдвиг\nЛКМ — кисть · Shift — обратный мазок");
            if(tool<2){
                Choice(controls,"Кисть",new[]{"Мягкая","Жёсткая","Шум","Гребень","Квадрат"},(int)brush.shape,v=>brush.shape=(BrushShape)v);
                Slider(controls,"Радиус",.5f,60,brush.radius,v=>brush.radius=v);Slider(controls,"Сила",.02f,1,brush.strength,v=>brush.strength=v);Slider(controls,"Жёсткость",0,.95f,brush.hardness,v=>brush.hardness=v);Slider(controls,"Поворот",0,360,brush.rotation,v=>brush.rotation=v);
                if(tool==0){Choice(controls,"Действие",new[]{"Поднять / опустить","Сгладить","Высота","Шум","Террасы"},(int)brush.sculpt,v=>brush.sculpt=(SculptMode)v);Slider(controls,"Высота",0,100,brush.targetHeight,v=>brush.targetHeight=v);Slider(controls,"Скорость",.1f,25,brush.heightRate,v=>brush.heightRate=v);Slider(controls,"Ступень",.2f,12,brush.terraceStep,v=>brush.terraceStep=v);Label(controls,"Объекты следуют земле. Замки сохраняют вертикальное положение; для основания на склоне выровняйте площадку.");}
                else {var layers=terrain.terrainData.terrainLayers;string[] names=layers.Select(l=>l.name).ToArray();for(int i=0;i<5;i++){int n=i;Choice(controls,"Слой "+(i+1),names,Array.IndexOf(layers,brush.layers[i]),v=>brush.layers[n]=layers[v]);Slider(controls,"Доля "+(i+1),0,1,brush.weights[i],v=>brush.weights[n]=v);}Slider(controls,"Неоднородность",0,1,brush.noiseAmount,v=>brush.noiseAmount=v);var smooth=new Toggle("Сглаживать переход"){value=smoothPaint};smooth.RegisterValueChangedCallback(e=>smoothPaint=e.newValue);controls.Add(smooth);Label(controls,"Все пять выбранных слоёв смешиваются в одном мазке. Shift смягчает существующую границу.");}
            }else if(tool==2){
                Slider(controls,"Масштаб",.2f,3,scale,v=>scale=v);Slider(controls,"Поворот",0,360,yaw,v=>yaw=v);
                var sc=new Toggle("Расстановка вдоль мазка"){value=scatter};sc.RegisterValueChangedCallback(e=>scatter=e.newValue);controls.Add(sc);Slider(controls,"Интервал",1,15,spacing,v=>spacing=v);
                Choice(controls,"Стартовое место",Enumerable.Range(1,8).Select(n=>"Замок "+n).ToArray(),slot,v=>slot=v);Choice(controls,"Владелец замка",new[]{"Игрок","Бот"},(int)occupant,v=>occupant=(CastleOccupant)v);
                Label(controls,"Один замок = одно стартовое место. Эти параметры применяются к следующему замку.");
                string[] groups=new[]{"Все"}.Concat(catalog.items.Select(i=>i.category).Distinct()).ToArray();var filter=new DropdownField("Категория",groups.ToList(),0);controls.Add(filter);var list=new VisualElement();controls.Add(list);
                Action fill=()=>{list.Clear();for(int i=0;i<catalog.items.Length;i++){int n=i;var item=catalog.items[i];if(filter.index>0&&item.category!=filter.value)continue;var b=Button(list,(item.castle?"♜ ":"")+item.title,()=>{selectedItem=n;SetStatus("Выбрано: "+item.title);});if(item.thumbnail){var pic=new Image{image=item.thumbnail,scaleMode=ScaleMode.ScaleToFit};pic.style.width=56;pic.style.height=48;pic.pickingMode=PickingMode.Ignore;b.Insert(0,pic);b.style.flexDirection=FlexDirection.Row;}b.style.minHeight=52;}};filter.RegisterValueChangedCallback(_=>fill());fill();
            }else{
                Label(controls,"Нажмите на объект на карте, чтобы изменить его или удалить.");
                if(selection){var chosen=selection;Label(controls,catalog.Find(chosen.data.assetId).title);Button(controls,"Переместить выбранный",()=>{moving=true;SetStatus("Нажмите на свободное место карты. Escape — отмена.");});Button(controls,"Удалить выбранный",()=>{Remember();placed.Remove(chosen);chosen.gameObject.SetActive(false);Destroy(chosen.gameObject);selection=null;RebuildControls();UpdateTitle();});
                    var turn=new FloatField("Поворот"){value=chosen.transform.eulerAngles.y};controls.Add(turn);Button(controls,"Применить поворот",()=>{if(!float.IsFinite(turn.value))return;Remember();chosen.transform.rotation=Quaternion.Euler(0,turn.value,0);chosen.attachment.Snap();UpdateTitle();});
                    if(chosen.data.castleSlot>=0){Choice(controls,"Стартовое место",Enumerable.Range(1,8).Select(n=>"Замок "+n).ToArray(),chosen.data.castleSlot,v=>{if(placed.Any(p=>p!=chosen&&p.data.castleSlot==v)){SetStatus("Это место уже занято");RebuildControls();return;}Remember();chosen.data.castleSlot=v;});Choice(controls,"Управление",new[]{"Игрок","Бот"},(int)chosen.data.occupant,v=>{if(v==0&&placed.Any(p=>p!=chosen&&p.data.castleSlot>=0&&p.data.occupant==CastleOccupant.Player)){SetStatus("Сначала назначьте предыдущего игрока ботом");RebuildControls();return;}Remember();chosen.data.occupant=(CastleOccupant)v;});}
                }
                Label(controls,Capture().SlotSummary());
            }
            Label(controls,"Уровень воды");var waterHeight=new FloatField("Высота, м"){value=document.waterLevel};controls.Add(waterHeight);Button(controls,"Применить уровень воды",()=>{Remember();document.waterLevel=Mathf.Clamp(float.IsFinite(waterHeight.value)?waterHeight.value:4,0,128);UpdateWater();});
        }
        void SelectObject(){
            if(moving&&selection){var chosen=selection;var oldScale=scale;var oldYaw=yaw;scale=chosen.data.scale;yaw=chosen.transform.eulerAngles.y;int oldSlot=slot;var oldOwner=occupant;slot=chosen.data.castleSlot;occupant=chosen.data.occupant;placed.Remove(chosen);bool okay=Placement(hit,catalog.Find(chosen.data.assetId),out var reason);placed.Add(chosen);scale=oldScale;yaw=oldYaw;slot=oldSlot;occupant=oldOwner;if(!okay){SetStatus(reason);return;}Remember();chosen.transform.position=hit;chosen.attachment.Snap();moving=false;SetStatus("Объект перемещён");return;}
            if(Physics.Raycast(view.ScreenPointToRay(Input.mousePosition),out var result,5000))selection=result.collider.GetComponentInParent<RuntimeMapObject>();else selection=null;RebuildControls();
        }
        void SaveMap(){try{EndStroke();MapStorage.Save(Capture(),catalog);dirty=false;UpdateTitle();SetStatus("Карта сохранена · "+document.SlotSummary());}catch(Exception e){SetStatus("Не удалось сохранить: "+e.Message);}}
        void Guard(Action proceed){EndStroke();if(!dirty){proceed();return;}Dialog("Есть несохранённые изменения",box=>{Button(box,"Сохранить и продолжить",()=>{SaveMap();if(!dirty){CloseDialog();proceed();}});Button(box,"Продолжить без сохранения",()=>{CloseDialog();proceed();});Button(box,"Остаться в редакторе",CloseDialog);});}
        void ConfirmExit(){Guard(()=>SceneManager.LoadScene(MainMenu.MenuScene));}
        void Dialog(string title,Action<VisualElement> contents){CloseDialog();modal=new VisualElement();modal.style.position=Position.Absolute;modal.style.left=0;modal.style.right=0;modal.style.top=0;modal.style.bottom=0;modal.style.backgroundColor=new Color(0,0,0,.72f);modal.style.alignItems=Align.Center;modal.style.justifyContent=Justify.Center;root.Add(modal);var box=new VisualElement();box.style.width=580;box.style.maxHeight=Length.Percent(85);box.style.backgroundColor=new Color(.10f,.14f,.17f);box.style.paddingLeft=24;box.style.paddingRight=24;box.style.paddingTop=18;box.style.paddingBottom=18;modal.Add(box);Label(box,title);contents(box);}
        void CloseDialog(){if(modal!=null){modal.RemoveFromHierarchy();modal=null;}}
        void ShowNew(){Dialog("Создать карту",box=>{foreach(int size in new[]{128,256,512,1024}){int n=size;Button(box,$"{n} × {n} м",()=>{CloseDialog();NewMap(n);});}Button(box,"Назад",CloseDialog);});}
        void ShowLibrary(){Dialog("Мои карты",box=>{var list=new ScrollView();list.style.maxHeight=430;box.Add(list);Directory.CreateDirectory(MapStorage.Folder);var files=Directory.GetFiles(MapStorage.Folder,"*.kodmap").OrderByDescending(File.GetLastWriteTimeUtc).ToArray();if(files.Length==0)Label(list,"Сохранённых карт пока нет");foreach(var file in files){try{var map=MapStorage.Load(file,catalog);Button(list,map.title+" · "+map.size.x+" м\n"+map.SlotSummary(),()=>{try{Apply(MapStorage.Load(file,catalog));undo.Clear();redo.Clear();dirty=false;selection=null;focus=new Vector3(document.size.x/2,10,document.size.z/2);distance=document.size.x*.65f;CloseDialog();UpdateTitle();SetStatus("Карта загружена");}catch(Exception e){SetStatus("Не удалось открыть карту: "+e.Message);}});}catch(Exception e){Label(list,Path.GetFileName(file)+": "+e.Message);}}Button(box,"Открыть папку карт",()=>Application.OpenURL(new Uri(MapStorage.Folder+Path.DirectorySeparatorChar).AbsoluteUri));Button(box,"Назад",CloseDialog);});}
    }
}
