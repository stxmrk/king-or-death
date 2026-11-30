using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace KingOrDeath.Mapping {
    // Additive menu extension: the original shell scene and script are preserved. After a test match the menu
    // opens straight back into the editor on the tested map.
    public sealed class MapEditorMenuEntry : MonoBehaviour {
        bool opened;
        Button button;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
        }

        static void Loaded(Scene scene, LoadSceneMode mode) {
            if (scene.name == MainMenu.MenuScene) new GameObject("Map editor menu entry").AddComponent<MapEditorMenuEntry>();
        }

        IEnumerator Start() {
            yield return null;
            MapEditorText.Register();
            var menu = FindAnyObjectByType<MainMenu>();
            if (!menu) yield break;
            var document = menu.GetComponent<UIDocument>();
            var list = document.rootVisualElement.Q(className: "menu-list");
            if (list == null) yield break;
            button = new Button(() => Open(menu, document)) { name = "mapEditorButton", text = Loc.T("menu.editor") };
            button.AddToClassList("menu-button");
            list.Insert(1, button);
            Loc.Changed += Relocalize;
            AddYourMaps(menu, document);
            if (!string.IsNullOrEmpty(RuntimeMapEditor.ReturnTo) || Array.IndexOf(Environment.GetCommandLineArgs(), "-map-editor") >= 0)
                Open(menu, document);
        }

        // New Game: the player's maps under the campaign, each with its preview, description and size; Start plays
        // the picked one in the custom-map scene. Without maps the entry opens the editor instead.
        void AddYourMaps(MainMenu menu, UIDocument document) {
            var root = document.rootVisualElement;
            var list = root.Q(className: "scenario-list");
            var catalog = Resources.Load<RuntimeMapCatalog>("RuntimeMapCatalog");
            if (list == null || !catalog) return;
            var placeholder = list.Q(className: "scenario-item--locked");
            if (placeholder != null) placeholder.style.display = DisplayStyle.None; // "random map · later": your maps take its place
            var caption = new Label(Loc.T("menu.mymaps")) { userData = "menu.mymaps" };
            caption.AddToClassList("caption");
            caption.style.marginTop = 14;
            list.Add(caption);
            var scroll = new ScrollView();
            scroll.style.maxHeight = 250;
            list.Add(scroll);
            var files = Directory.Exists(MapStorage.Folder) ? Directory.GetFiles(MapStorage.Folder, "*.kodmap").OrderByDescending(File.GetLastWriteTimeUtc).ToArray() : new string[0];
            foreach (var file in files) {
                MapDocument map;
                try {
                    map = MapStorage.Load(file, catalog);
                } catch (Exception e) {
                    Debug.LogWarning("Skipping map " + Path.GetFileName(file) + ": " + e.Message);
                    continue;
                }
                if (!map.objects.Any(o => o.castleSlot >= 0 && o.occupant == CastleOccupant.Player)) continue; // not playable yet
                int bots = map.objects.Count(o => o.castleSlot >= 0 && o.occupant == CastleOccupant.Bot);
                var item = Item(scroll, map.title, Loc.F("menu.mymap.meta", map.size.x, bots), "scnMap_" + map.id);
                var path = file;
                item.RegisterCallback<ClickEvent>(_ => PickMap(menu, root, map, path, bots));
            }
            if (files.Length == 0 || scroll.childCount == 0) {
                var make = Item(scroll, Loc.T("menu.mymap.new"), Loc.T("menu.mymap.new.meta"), "scnMapNew");
                make.RegisterCallback<ClickEvent>(_ => Open(menu, document));
            }
            // a campaign pick takes the map's picture off the card again
            foreach (var n in new[] { "scnFrontier", "scnStoneford" })
                root.Q(n)?.RegisterCallback<ClickEvent>(_ => root.Q("cardArt").style.backgroundImage = StyleKeyword.Null);
        }

        static VisualElement Item(VisualElement parent, string title, string meta, string name) {
            var item = new VisualElement { name = name };
            item.AddToClassList("scenario-item");
            item.AddToClassList("scenario-item--pick");
            var t = new Label(title);
            t.AddToClassList("item-title");
            item.Add(t);
            var m = new Label(meta);
            m.AddToClassList("item-meta");
            item.Add(m);
            parent.Add(item);
            return item;
        }

        static void PickMap(MainMenu menu, VisualElement root, MapDocument map, string file, int bots) {
            menu.gameScene = SaveSystem.CustomMapScene;
            SaveSystem.CustomMap = map.id;
            root.Query(className: "scenario-item--pick").ForEach(e => e.EnableInClassList("scenario-item--active", e.name == "scnMap_" + map.id));
            var art = root.Q("cardArt");
            art.EnableInClassList("card-art--stoneford", false);
            var png = Path.ChangeExtension(file, ".png");
            if (File.Exists(png)) {
                var tex = new Texture2D(2, 2);
                art.style.backgroundImage = tex.LoadImage(File.ReadAllBytes(png)) ? tex : null;
            } else art.style.backgroundImage = StyleKeyword.Null;
            // userData holds what Loc.Apply shows: a key, or here the author's own text (shown as is)
            root.Q<Label>("cardTitle").userData = map.title;
            root.Q<Label>("cardDesc").userData = string.IsNullOrWhiteSpace(map.settings.description) ? bots > 0 ? "brief.custom" : "brief.custom.sandbox" : map.settings.description;
            root.Q<Label>("cardTags").userData = Loc.F("menu.mymap.tags", map.size.x, bots);
            Loc.Apply(root.Q("scenarioScreen"));
            UiAudio.Play("ui_tab");
        }

        void Relocalize() {
            if (button != null) button.text = Loc.T("menu.editor");
        }

        void OnDestroy() => Loc.Changed -= Relocalize;

        void Open(MainMenu menu, UIDocument document) {
            if (opened) return;
            var catalog = Resources.Load<RuntimeMapCatalog>("RuntimeMapCatalog");
            if (!catalog) {
                Debug.LogError("Runtime map catalog is missing");
                return;
            }
            opened = true;
            menu.enabled = false;
            document.rootVisualElement.style.display = DisplayStyle.None;
            foreach (var camera in FindObjectsByType<Camera>()) camera.gameObject.SetActive(false);
            var scene = SceneManager.CreateScene("RuntimeMapStudio");
            SceneManager.SetActiveScene(scene);
            var go = new GameObject("In-game map editor");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<RuntimeMapEditor>().Initialize(catalog, document.panelSettings);
        }
    }
}
