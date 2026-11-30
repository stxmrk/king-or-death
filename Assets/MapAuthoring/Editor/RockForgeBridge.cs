using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Concurrent;
using UnityEngine;
using UnityEditor;
namespace KingOrDeath.Mapping.Editor {
    [InitializeOnLoad] public static class RockForgeBridge {
        [Serializable] public class Config {public string output,sourceBlend,shape="MIXED",palette="GREY_BLUE";public int seed=329,count=6,triangles=2400,resolution=1024,cuts=6;public float size=3.5f,moss=.4f,strata=.55f,softness=.045f;}
        static Config config=new Config();static string blender="C:/Program Files/Blender Foundation/Blender 4.2/blender.exe",status="Генерация GREENSHIFT Rock Forge через Blender";
        static Process process;static string destination,staging,logPath;static Action complete;static readonly ConcurrentQueue<string> lines=new ConcurrentQueue<string>();static double started;
        static RockForgeBridge(){EditorApplication.update+=Poll;AssemblyReloadEvents.beforeAssemblyReload+=Cancel;}
        public static void Draw(Action refresh){
            EditorGUILayout.LabelField("GREENSHIFT ROCK FORGE",EditorStyles.boldLabel);EditorGUILayout.HelpBox("Генератор создаёт формы в Blender, запекает PBR и импортирует готовые префабы с тремя LOD. Игре Blender не нужен.",MessageType.Info);
            blender=EditorGUILayout.TextField("Blender.exe",blender);
            using(new EditorGUI.DisabledScope(process!=null)){
                config.seed=EditorGUILayout.IntField("Seed",config.seed);config.count=EditorGUILayout.IntSlider("Варианты",config.count,1,16);config.triangles=EditorGUILayout.IntSlider("Бюджет LOD0",config.triangles,300,6000);config.size=EditorGUILayout.Slider("Размер, м",config.size,.3f,10);
                string[] shapes={"MIXED","BOULDER","SLAB","FORMATION"};int s=Array.IndexOf(shapes,config.shape);config.shape=shapes[EditorGUILayout.Popup("Форма",Mathf.Max(0,s),new[]{"Набор форм","Валун","Плита","Скальная группа"})];
                string[] palettes={"GREY_BLUE","SANDSTONE","BASALT","VIOLET"};int p=Array.IndexOf(palettes,config.palette);config.palette=palettes[EditorGUILayout.Popup("Порода",Mathf.Max(0,p),new[]{"Серо-голубая","Песчаник","Базальт","Фиолетовая"})];
                config.moss=EditorGUILayout.Slider("Мох",config.moss,0,1);config.strata=EditorGUILayout.Slider("Слоистость",config.strata,0,1.5f);config.softness=EditorGUILayout.Slider("Скругление",config.softness,.005f,.15f);config.cuts=EditorGUILayout.IntSlider("Число сколов",config.cuts,0,12);
                config.resolution=EditorGUILayout.IntPopup("Текстуры",config.resolution,new[]{"512","1024"},new[]{512,1024});
                if(GUILayout.Button("Сгенерировать и импортировать",GUILayout.Height(34)))Generate(refresh);
                if(GUILayout.Button("Обновить скалы в игровых картах")){if(UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()){RockForgeImporter.BuildOverlay();status="Дополнительные скалы включены для Frontier и StoneFord";}}
            }
            if(process!=null){EditorGUILayout.LabelField("Генерация: "+(EditorApplication.timeSinceStartup-started).ToString("F0")+" сек.");if(GUILayout.Button("Отменить генерацию"))Cancel();}
            EditorGUILayout.HelpBox(status,MessageType.None);
        }
        static string Quote(string value)=>"\""+value+"\"";
        static void Generate(Action refresh){
            if(!File.Exists(blender)){status="Укажите существующий Blender.exe";return;}
            string project=Directory.GetParent(Application.dataPath).FullName;string batch="Batch_"+config.seed+"_"+DateTime.Now.ToString("yyyyMMdd_HHmmss");
            staging=Path.Combine(project,"Library/RockForgeStaging",batch);destination="Assets/RockForge/Generated/"+batch;Directory.CreateDirectory(staging);
            config.output=staging;config.sourceBlend=Path.Combine(project,"ArtSource/RockForge/Generated",batch+".blend");string cfg=Path.Combine(staging,"request.json");File.WriteAllText(cfg,JsonUtility.ToJson(config,true));logPath=Path.Combine(staging,"generation.log");
            var info=new ProcessStartInfo{FileName=blender,Arguments="--background --factory-startup --python "+Quote(Path.Combine(project,"ArtSource/RockForge/generate_unity.py"))+" -- --config "+Quote(cfg),WorkingDirectory=project,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
            try{process=new Process{StartInfo=info};process.OutputDataReceived+=(s,e)=>{if(e.Data!=null)lines.Enqueue(e.Data);};process.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)lines.Enqueue(e.Data);};process.Start();process.BeginOutputReadLine();process.BeginErrorReadLine();started=EditorApplication.timeSinceStartup;complete=refresh;status="Создание геометрии и запекание…";}catch(Exception e){status=e.Message;process?.Dispose();process=null;}
        }
        static void Poll(){
            if(process==null)return;while(lines.TryDequeue(out var line)){File.AppendAllText(logPath,line+Environment.NewLine);if(line.StartsWith("ROCK_FORGE_ASSET"))status="Готова очередная скала; идёт запекание набора…";}
            if(!process.HasExited)return;process.WaitForExit();int code=process.ExitCode;process.Dispose();process=null;
            while(lines.TryDequeue(out var tail))File.AppendAllText(logPath,tail+Environment.NewLine);
            if(code!=0||!File.Exists(Path.Combine(staging,"manifest.json"))){status="Генерация не завершена. Лог: "+logPath;return;}
            try{
                Directory.CreateDirectory(destination);foreach(var file in Directory.GetFiles(staging,"*",SearchOption.AllDirectories)){
                    string relative=file.Substring(staging.Length+1);if(relative=="request.json"||relative=="generation.log")continue;
                    string target=Path.Combine(destination,relative);Directory.CreateDirectory(Path.GetDirectoryName(target));File.Copy(file,target,false);
                }
                var rocks=RockForgeImporter.Import(destination);status="Готово: "+rocks.Length+" префабов, по 3 LOD. Они доступны в палитре объектов.";complete?.Invoke();
            }catch(Exception e){status="Ошибка импорта: "+e.Message;UnityEngine.Debug.LogException(e);}
        }
        static void Cancel(){if(process==null)return;try{if(!process.HasExited)process.Kill();}finally{process.Dispose();process=null;status="Генерация отменена. Готовые ассеты сохранены.";}}
    }
}
