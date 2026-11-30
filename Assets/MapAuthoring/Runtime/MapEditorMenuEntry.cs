using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace KingOrDeath.Mapping {
    // Additive menu extension: the original shell scene and script are preserved.
    public sealed class MapEditorMenuEntry:MonoBehaviour {
        bool opened;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;}
        static void Loaded(Scene scene,LoadSceneMode mode){if(scene.name==MainMenu.MenuScene)new GameObject("Map editor menu entry").AddComponent<MapEditorMenuEntry>();}
        IEnumerator Start(){
            yield return null;
            var menu=FindAnyObjectByType<MainMenu>();if(!menu)yield break;var document=menu.GetComponent<UIDocument>();var list=document.rootVisualElement.Q(className:"menu-list");if(list==null)yield break;
            var button=new Button(()=>Open(menu,document)){name="mapEditorButton",text="Редактор карт"};button.AddToClassList("menu-button");list.Insert(1,button);
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-map-editor")>=0)Open(menu,document);
        }
        void Open(MainMenu menu,UIDocument document){
            if(opened)return;var catalog=Resources.Load<RuntimeMapCatalog>("RuntimeMapCatalog");if(!catalog){Debug.LogError("Runtime map catalog is missing");return;}
            opened=true;menu.enabled=false;document.rootVisualElement.style.display=DisplayStyle.None;
            foreach(var camera in FindObjectsByType<Camera>(FindObjectsSortMode.None))camera.gameObject.SetActive(false);
            var scene=SceneManager.CreateScene("RuntimeMapStudio");SceneManager.SetActiveScene(scene);var go=new GameObject("In-game map editor");SceneManager.MoveGameObjectToScene(go,scene);go.AddComponent<RuntimeMapEditor>().Initialize(catalog,document.panelSettings);
        }
    }
}
