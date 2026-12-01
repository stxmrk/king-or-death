using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace KingOrDeath.Mapping {
    // The editor's panels: top toolbar, tool rail, the active tool's panel, minimap, status bar, toasts, dialogs.
    // Styles: Resources/RuntimeMapEditor.uss (the game shell's look). Strings: MapEditorText (EN/RU).
    public sealed partial class RuntimeMapEditor {
        public static readonly Color[] SlotColors = {
            new Color(.2f, .45f, .95f), new Color(.9f, .22f, .18f), new Color(.15f, .75f, .7f), new Color(.55f, .3f, .85f),
            new Color(.95f, .85f, .2f), new Color(.98f, .55f, .12f), new Color(.3f, .75f, .25f), new Color(.95f, .45f, .7f),
        };
        static readonly string[] Categories = { "all", "buildings", "trees", "resources", "props", "bushes", "rocks" };
        static readonly (EditorTool tool, Glyph glyph)[] Tools = {
            (EditorTool.Terrain, Glyph.Terrain), (EditorTool.Paint, Glyph.Paint), (EditorTool.Paths, Glyph.Road), (EditorTool.Objects, Glyph.Objects),
            (EditorTool.Units, Glyph.Units), (EditorTool.Players, Glyph.Players), (EditorTool.Water, Glyph.Water), (EditorTool.Select, Glyph.Select), (EditorTool.Erase, Glyph.Erase),
            (EditorTool.Regions, Glyph.Region),
        };

        UIDocument ui;
        VisualElement root, overlay, modal, side, toast, tip;
        ScrollView body;
        Label sideTitle, sideHint, statusHint, statusInfo, statusCoords, toastText, tipText, meta;
        TextField titleField;
        Button undoButton, redoButton, saveButton;
        readonly Dictionary<EditorTool, Button> railButtons = new Dictionary<EditorTool, Button>();
        readonly Label[] castleLabels = new Label[8];
        string category = "all", search = "", panelKey;
        float toastUntil;
        Button gridButton;
        bool uiHidden;

        public void ToggleGrid() {
            showGrid = !showGrid;
            gridButton?.EnableInClassList("ed-on", showGrid);
            Toast(T(showGrid ? "ed.n.grid.on" : "ed.n.grid.off"));
        }

        // H: only the map (and the toast that says how to come back).
        public void ToggleUI() {
            uiHidden = !uiHidden;
            foreach (var cls in new[] { "ed-top", "ed-rail", "ed-side", "ed-mini", "ed-status" })
                root.Q(className: cls).style.display = uiHidden ? DisplayStyle.None : DisplayStyle.Flex;
            if (uiHidden) Toast(T("ed.n.uihidden"));
        }

        void BuildUI(PanelSettings panel) {
            ui = gameObject.AddComponent<UIDocument>();
            ui.panelSettings = panel;
            ui.sortingOrder = 50;
            root = ui.rootVisualElement;
            var style = Resources.Load<StyleSheet>("RuntimeMapEditor");
            if (style) root.styleSheets.Add(style);
            root.AddToClassList("ed");
            root.pickingMode = PickingMode.Ignore;
            root.RegisterCallback<FocusInEvent>(e => typing = IsTextInput(e.target as VisualElement));
            root.RegisterCallback<FocusOutEvent>(_ => typing = false);

            overlay = new EditorOverlay(this);
            root.Add(overlay);
            for (int i = 0; i < 8; i++) {
                var l = new Label((i + 1).ToString()) { pickingMode = PickingMode.Ignore };
                l.AddToClassList("ed-castle-label");
                l.style.backgroundColor = SlotColors[i];
                root.Add(l);
                castleLabels[i] = l;
            }

            // top bar
            var top = Div(root, "ed-top");
            Div(top, "ed-emblem");
            var titles = Div(top, "ed-titles");
            Text(titles, "ed-app", T("ed.app"));
            var row = Div(titles, "ed-row");
            titleField = new TextField { maxLength = 80 };
            titleField.AddToClassList("ed-mapname");
            titleField.RegisterValueChangedCallback(e => {
                if (document == null || e.newValue == document.title) return;
                document.title = string.IsNullOrWhiteSpace(e.newValue) ? T("ed.untitled") : e.newValue;
                dirty = true;
                RefreshChrome();
            });
            row.Add(titleField);
            meta = Text(row, "ed-meta", "");
            Div(top, "ed-grow");
            ToolbarButton(top, Glyph.New, "ed.tb.new", "Ctrl+N", () => Guard(ShowNew));
            ToolbarButton(top, Glyph.Open, "ed.tb.open", "Ctrl+O", () => Guard(ShowLibrary));
            saveButton = ToolbarButton(top, Glyph.Save, "ed.tb.save", "Ctrl+S", () => Save());
            Div(top, "ed-sep");
            undoButton = ToolbarButton(top, Glyph.Undo, "ed.tb.undo", "Ctrl+Z", () => History(false));
            redoButton = ToolbarButton(top, Glyph.Redo, "ed.tb.redo", "Ctrl+Y", () => History(true));
            Div(top, "ed-sep");
            ToolbarButton(top, Glyph.Scenario, "ed.tb.scenario", "", ShowScenario);
            ToolbarButton(top, Glyph.Trigger, "ed.tb.triggers", "", ShowTriggers);
            ToolbarButton(top, Glyph.Play, "ed.tb.test", "F5", TestMap).AddToClassList("ed-tb--gold");
            ToolbarButton(top, Glyph.Exit, "ed.tb.exit", "", () => Guard(Exit));

            // tool rail
            var rail = Div(root, "ed-rail");
            for (int i = 0; i < Tools.Length; i++) {
                var (t, glyph) = Tools[i];
                var b = Btn(rail, "ed-tool", () => SetTool(t));
                b.Add(new EdIcon(glyph) { name = "icon" });
                Text(b, "ed-tool-name", T("ed.tool." + t.ToString().ToLowerInvariant()));
                Text(b, "ed-key", ((i + 1) % 10).ToString());
                Tip(b, T("ed.tool." + t.ToString().ToLowerInvariant() + ".tip") + "  [" + (i + 1) % 10 + "]");
                railButtons[t] = b;
            }

            // tool panel
            side = Div(root, "ed-side");
            sideTitle = Text(side, "ed-side-title", "");
            sideHint = Text(side, "ed-side-hint", "");
            Div(side, "ed-divider");
            body = new ScrollView(ScrollViewMode.Vertical);
            body.AddToClassList("ed-body");
            side.Add(body);

            // minimap
            var mini = Div(root, "ed-mini");
            Text(mini, "ed-mini-title", T("ed.minimap"));
            mini.Add(new MinimapView(this));

            // status bar, toast, tooltip
            var status = Div(root, "ed-status");
            statusHint = Text(status, "ed-status-hint", "");
            Div(status, "ed-grow");
            gridButton = Btn(status, "ed-status-btn", ToggleGrid);
            gridButton.Add(new EdIcon(Glyph.GridLines));
            Text(gridButton, "ed-status-btn-text", T("ed.grid"));
            Tip(gridButton, T("ed.grid.tip") + "  [Ctrl+G]");
            var hide = Btn(status, "ed-status-btn", ToggleUI);
            hide.Add(new EdIcon(Glyph.Eye));
            Text(hide, "ed-status-btn-text", T("ed.hideui"));
            Tip(hide, T("ed.hideui.tip") + "  [H]");
            statusInfo = Text(status, "ed-status-info", "");
            statusCoords = Text(status, "ed-status-coords", "");
            toast = Div(root, "ed-toast");
            toast.pickingMode = PickingMode.Ignore;
            toastText = Text(toast, "ed-toast-text", "");
            tip = Div(root, "ed-tip");
            tip.pickingMode = PickingMode.Ignore;
            tipText = Text(tip, "ed-tip-text", "");
            tip.style.display = DisplayStyle.None;
        }

        static bool IsTextInput(VisualElement e) {
            for (var v = e; v != null; v = v.parent)
                if (v is TextField || v is FloatField || v is IntegerField) return true;
            return false;
        }

        // ---------- small builders ----------

        static void Classes(VisualElement e, string cls) {
            foreach (var c in cls.Split(' ')) e.AddToClassList(c);
        }

        static VisualElement Div(VisualElement parent, string cls) {
            var d = new VisualElement();
            Classes(d, cls);
            parent.Add(d);
            return d;
        }

        static Label Text(VisualElement parent, string cls, string text) {
            var l = new Label(text);
            l.AddToClassList(cls);
            parent.Add(l);
            return l;
        }

        static Button Btn(VisualElement parent, string cls, Action click, string text = null) {
            var b = new Button(click) { text = text ?? "", focusable = false };
            Classes(b, cls);
            parent.Add(b);
            return b;
        }

        Button ToolbarButton(VisualElement parent, Glyph glyph, string key, string hotkey, Action click) {
            var b = Btn(parent, "ed-tb", click);
            b.Add(new EdIcon(glyph));
            Text(b, "ed-tb-text", T(key));
            Tip(b, T(key + ".tip") + (hotkey.Length > 0 ? "  [" + hotkey + "]" : ""));
            return b;
        }

        void Tip(VisualElement e, string text) {
            e.RegisterCallback<PointerEnterEvent>(_ => {
                tipText.text = text;
                tip.style.display = DisplayStyle.Flex;
                var r = e.worldBound;
                tip.style.left = Mathf.Min(r.xMax + 8, root.layout.width - 330);
                tip.style.top = r.y + 2;
            });
            e.RegisterCallback<PointerLeaveEvent>(_ => tip.style.display = DisplayStyle.None);
        }

        void Section(string key) => Text(body, "ed-section", T(key));

        void Note(string text) => Text(body, "ed-note", text);

        Slider SliderRow(string key, float min, float max, float value, Action<float> change) {
            var s = new Slider(T(key), min, max) { value = value, showInputField = true, focusable = false };
            s.AddToClassList("ed-slider");
            s.RegisterValueChangedCallback(e => change(e.newValue));
            body.Add(s);
            return s;
        }

        Toggle Check(string key, bool value, Action<bool> change, string hotkey = null) {
            var t = new Toggle { text = T(key) + (hotkey != null ? "  [" + hotkey + "]" : ""), value = value, focusable = false };
            t.AddToClassList("ed-check");
            t.RegisterValueChangedCallback(e => {
                change(e.newValue);
                Refresh();
            });
            body.Add(t);
            return t;
        }

        // A row of icon tiles, one active.
        void Tiles<TValue>(VisualElement parent, IEnumerable<(TValue value, Glyph glyph, string key)> tiles, TValue current, Action<TValue> pick, string cls = "ed-tile") {
            var grid = Div(parent, "ed-tiles");
            foreach (var (value, glyph, key) in tiles) {
                var b = Btn(grid, cls, () => {
                    pick(value);
                    Refresh();
                });
                b.Add(new EdIcon(glyph));
                if (key != null) {
                    Text(b, "ed-tile-name", T(key));
                    Tip(b, T(key + ".tip"));
                }
                b.EnableInClassList("ed-on", EqualityComparer<TValue>.Default.Equals(value, current));
            }
        }

        static void KeyHints(VisualElement parent, params string[] pairs) {
            var box = Div(parent, "ed-keys");
            for (int i = 0; i + 1 < pairs.Length; i += 2) {
                var r = Div(box, "ed-keyrow");
                Text(r, "ed-kbd", pairs[i]);
                Text(r, "ed-keydesc", Loc.T(pairs[i + 1]));
            }
        }

        // ---------- refresh ----------

        public void Refresh() {
            selected.RemoveAll(o => !o); // never keep a destroyed object picked
            RefreshChrome();
            string key = PanelKey();
            if (key == panelKey) return;
            panelKey = key;
            float scroll = body.scrollOffset.y;
            body.Clear();
            sideTitle.text = T("ed.tool." + tool.ToString().ToLowerInvariant());
            sideHint.text = T("ed.tool." + tool.ToString().ToLowerInvariant() + ".hint");
            switch (tool) {
                case EditorTool.Terrain: TerrainPanel(); break;
                case EditorTool.Paint: PaintPanel(); break;
                case EditorTool.Paths: PathsPanel(); break;
                case EditorTool.Objects: ObjectsPanel(); break;
                case EditorTool.Units: UnitsPanel(); break;
                case EditorTool.Players: PlayersPanel(); break;
                case EditorTool.Water: WaterPanel(); break;
                case EditorTool.Select: SelectPanel(); break;
                case EditorTool.Erase: ErasePanel(); break;
                case EditorTool.Regions: RegionsPanel(); break;
            }
            body.schedule.Execute(() => body.scrollOffset = new Vector2(0, scroll));
        }

        // What the panel shows; it is rebuilt only when this changes, so sliders keep their drag.
        string PanelKey() {
            string castles = string.Join(",", Enumerable.Range(0, 8).Select(s => Castle(s) ? (int)Castle(s).data.occupant : -1));
            return string.Join("|", tool, brush.sculpt, lowerMode, brush.shape, Mathf.Round(brush.radius * 10), paintLayer, mixPaint, smoothPaint,
                selectedItem, selectedUnit, squad, category, pathKind, pathPoints.Count, document.script.regions.Length, region?.id, randomYaw, randomScale, scatter, Mathf.Round(yaw), Mathf.Round(scale * 100), slot, occupant, castles,
                selected.Count, selection ? selection.data.instanceId : "", natureOnlyErase, Mathf.Round(eraseRadius * 10), Mathf.Round(document.waterLevel * 10),
                Mathf.Round(brush.targetHeight * 10), document.layerIds.Length, GameSettings.Language);
        }

        void RefreshChrome() {
            if (document == null || titleField == null) return;
            if (titleField.value != document.title) titleField.SetValueWithoutNotify(document.title);
            meta.text = (dirty ? "● " : "") + T("ed.meta", document.size.x, placed.Count);
            undoButton.SetEnabled(CanUndo);
            redoButton.SetEnabled(CanRedo);
            saveButton.EnableInClassList("ed-tb--dirty", dirty);
            foreach (var kv in railButtons) kv.Value.EnableInClassList("ed-on", kv.Key == tool);
        }

        void UpdateStatus() {
            statusHint.text = T("ed.tool." + tool.ToString().ToLowerInvariant() + ".status");
            int castles = placed.Count(o => o.data.castleSlot >= 0);
            statusInfo.text = T("ed.status.info", placed.Count, castles);
            statusCoords.text = hasHit ? T("ed.status.at", hit.x.ToString("0"), hit.z.ToString("0"), hit.y.ToString("0.0")) : "";
            UpdateRegionLabels();
            bool showToast = Time.unscaledTime < toastUntil;
            toast.EnableInClassList("ed-toast--on", showToast);
            // castle numbers over their start rings
            for (int s = 0; s < 8; s++) {
                var c = Castle(s);
                var l = castleLabels[s];
                if (!c || modal != null) {
                    l.style.display = DisplayStyle.None;
                    continue;
                }
                var p = c.transform.position + Vector3.up * 16;
                if (view.WorldToScreenPoint(p).z <= 0) {
                    l.style.display = DisplayStyle.None;
                    continue;
                }
                var at = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, p, view);
                l.style.display = DisplayStyle.Flex;
                l.style.left = at.x - 14;
                l.style.top = at.y - 14;
            }
        }

        public void Toast(string message, bool alert = false) {
            if (toastText == null) return;
            toastText.text = message;
            toast.EnableInClassList("ed-toast--alert", alert);
            toastUntil = Time.unscaledTime + (alert ? 3.5f : 2.2f);
        }

        // ---------- tool panels ----------

        void BrushSliders(bool rotation) {
            SliderRow("ed.s.size", .5f, 60, brush.radius, v => brush.radius = v);
            SliderRow("ed.s.strength", .02f, 1, brush.strength, v => brush.strength = v);
            SliderRow("ed.s.hardness", 0, .95f, brush.hardness, v => brush.hardness = v);
            if (rotation) SliderRow("ed.s.rotation", 0, 360, brush.rotation, v => brush.rotation = v);
        }

        void Shapes() {
            Section("ed.sec.shape");
            Tiles(body, new[] {
                (BrushShape.Soft, Glyph.ShapeSoft, "ed.shape.soft"), (BrushShape.Hard, Glyph.ShapeHard, "ed.shape.hard"),
                (BrushShape.Noise, Glyph.ShapeNoise, "ed.shape.noise"), (BrushShape.Ridge, Glyph.ShapeRidge, "ed.shape.ridge"),
                (BrushShape.Square, Glyph.ShapeSquare, "ed.shape.square"),
            }, brush.shape, v => brush.shape = v, "ed-tile ed-tile--small");
        }

        void TerrainPanel() {
            Section("ed.sec.action");
            int mode = lowerMode && brush.sculpt == SculptMode.Raise ? 1 : brush.sculpt == SculptMode.Raise ? 0 : (int)brush.sculpt + 1;
            Tiles(body, new[] {
                (0, Glyph.Raise, "ed.mode.raise"), (1, Glyph.Lower, "ed.mode.lower"), (2, Glyph.Smooth, "ed.mode.smooth"),
                (3, Glyph.Flatten, "ed.mode.flatten"), (4, Glyph.Noise, "ed.mode.noise"), (5, Glyph.Terrace, "ed.mode.terrace"),
            }, mode, v => {
                lowerMode = v == 1;
                brush.sculpt = v <= 1 ? SculptMode.Raise : (SculptMode)(v - 1);
            });
            Shapes();
            Section("ed.sec.brush");
            BrushSliders(brush.shape == BrushShape.Square || brush.shape == BrushShape.Ridge);
            switch (brush.sculpt) {
                case SculptMode.Flatten:
                    SliderRow("ed.s.height", 0, 120, brush.targetHeight, v => brush.targetHeight = v);
                    Note(T("ed.note.pickheight"));
                    break;
                case SculptMode.Terrace:
                    SliderRow("ed.s.step", .2f, 12, brush.terraceStep, v => brush.terraceStep = v);
                    break;
                case SculptMode.Noise:
                    SliderRow("ed.s.noisescale", .02f, .5f, brush.noiseScale, v => brush.noiseScale = v);
                    SliderRow("ed.s.speed", .1f, 25, brush.heightRate, v => brush.heightRate = v);
                    break;
                case SculptMode.Raise:
                    SliderRow("ed.s.speed", .1f, 25, brush.heightRate, v => brush.heightRate = v);
                    break;
            }
            var limits = new Foldout { text = T("ed.sec.limits"), value = false };
            limits.AddToClassList("ed-fold");
            body.Add(limits);
            SliderRowIn(limits, "ed.s.minslope", 0, 90, brush.minSlope, v => brush.minSlope = v);
            SliderRowIn(limits, "ed.s.maxslope", 0, 90, brush.maxSlope, v => brush.maxSlope = v);
            KeyHints(body, "ЛКМ / LMB", "ed.k.paint", "Shift", "ed.k.invert", "Ctrl+LMB", "ed.k.pick", "[  ]", "ed.k.size");
        }

        void SliderRowIn(VisualElement parent, string key, float min, float max, float value, Action<float> change) {
            var s = new Slider(T(key), min, max) { value = value, showInputField = true, focusable = false };
            s.AddToClassList("ed-slider");
            s.RegisterValueChangedCallback(e => change(e.newValue));
            parent.Add(s);
        }

        void PaintPanel() {
            var layers = terrain.terrainData.terrainLayers;
            Section("ed.sec.layers");
            var grid = Div(body, "ed-swatches");
            for (int i = 0; i < layers.Length; i++) {
                int n = i;
                var b = Btn(grid, "ed-swatch", () => {
                    paintLayer = n;
                    mixPaint = false;
                    Refresh();
                });
                var img = Div(b, "ed-swatch-img");
                img.style.backgroundImage = layers[i].diffuseTexture;
                Text(b, "ed-swatch-name", LayerName(layers[i].name));
                b.EnableInClassList("ed-on", !mixPaint && i == paintLayer);
            }
            Shapes();
            Section("ed.sec.brush");
            BrushSliders(brush.shape == BrushShape.Square || brush.shape == BrushShape.Ridge);
            Check("ed.c.smooth", smoothPaint, v => smoothPaint = v, "Shift");
            Check("ed.c.mix", mixPaint, v => mixPaint = v);
            if (mixPaint) {
                var names = layers.Select(l => LayerName(l.name)).ToList();
                for (int i = 0; i < 5; i++) {
                    int n = i;
                    var d = new DropdownField(T("ed.s.layer", i + 1), names, Mathf.Max(0, Array.IndexOf(layers, brush.layers[i])));
                    d.AddToClassList("ed-dropdown");
                    d.RegisterValueChangedCallback(_ => brush.layers[n] = layers[d.index]);
                    body.Add(d);
                    SliderRow("ed.s.share", 0, 1, brush.weights[i], v => brush.weights[n] = v);
                }
                SliderRow("ed.s.variety", 0, 1, brush.noiseAmount, v => brush.noiseAmount = v);
            }
            KeyHints(body, "ЛКМ / LMB", "ed.k.paintlayer", "Shift", "ed.k.blend", "[  ]", "ed.k.size");
        }

        void PathsPanel() {
            Section("ed.sec.path");
            Tiles(body, new[] { (PathKind.Road, Glyph.Road, "ed.path.road"), (PathKind.River, Glyph.River, "ed.path.river"), (PathKind.Wall, Glyph.Wall, "ed.path.wall") }, pathKind, v => pathKind = v);
            Section("ed.sec.brush");
            if (pathKind == PathKind.Wall)
                Note(T("ed.note.wall"));
            else if (pathKind == PathKind.Road) {
                SliderRow("ed.s.width", 2, 16, roadWidth, v => roadWidth = v);
                SliderRow("ed.s.flatten", 0, 1, roadFlatten, v => roadFlatten = v);
            } else {
                SliderRow("ed.s.width", 4, 40, riverWidth, v => riverWidth = v);
                SliderRow("ed.s.depth", .5f, 8, riverDepth, v => riverDepth = v);
                Note(T("ed.note.river", document.waterLevel.ToString("0.0")));
            }
            Text(body, "ed-big", T("ed.path.points", pathPoints.Count));
            var row = Div(body, "ed-actions");
            ActionButton(row, Glyph.Play, "ed.a.lay", "Enter", ApplyPath).SetEnabled(pathPoints.Count >= 2);
            ActionButton(row, Glyph.Undo, "ed.a.backpoint", "Backspace", UndoPathPoint).SetEnabled(pathPoints.Count > 0);
            ActionButton(row, Glyph.Delete, "ed.a.clearpath", "Esc", ClearPath).SetEnabled(pathPoints.Count > 0);
            KeyHints(body, "ЛКМ / LMB", "ed.k.point", "2× LMB", "ed.k.lay", "Enter", "ed.k.lay", "Backspace", "ed.k.backpoint", "Esc", "ed.k.clearpath");
        }

        public static string LayerName(string id) => Loc.T("ed.layer." + id, id.Replace('_', ' '));

        public static string ItemName(RuntimeMapCatalog.Item item) {
            if (item.castle) return Loc.T("ed.obj.castle");
            if (item.title.StartsWith("SM_RF_")) return Loc.F("ed.obj.rock", int.TryParse(item.title.Substring(item.title.LastIndexOf('_') + 1), out int k) ? k + 1 : 1);
            return Loc.T("ed.obj." + item.title, item.title.Replace('_', ' '));
        }

        void ObjectsPanel() {
            var bar = Div(body, "ed-cats");
            foreach (var c in Categories) {
                if (c != "all" && !catalog.items.Any(i => i.category == c)) continue;
                var b = Btn(bar, "ed-cat", () => {
                    category = c;
                    Refresh();
                });
                b.Add(new EdIcon(CategoryGlyph(c)));
                b.EnableInClassList("ed-on", category == c);
                Tip(b, T("ed.cat." + c));
            }
            var find = new TextField { value = search };
            find.AddToClassList("ed-search");
            find.textEdition.placeholder = T("ed.search");
            find.RegisterValueChangedCallback(e => {
                search = e.newValue ?? "";
                FillObjects(body.Q("objects"));
            });
            body.Add(find);
            var grid = Div(body, "ed-objects");
            grid.name = "objects";
            FillObjects(grid);
            Section("ed.sec.placement");
            SliderRow("ed.s.rotation", 0, 360, yaw, v => yaw = v);
            Check("ed.c.randomyaw", randomYaw, v => randomYaw = v, "R");
            SliderRow("ed.s.scale", .2f, 3, scale, v => scale = v);
            Check("ed.c.randomscale", randomScale, v => randomScale = v);
            Check("ed.c.scatter", scatter, v => scatter = v);
            if (scatter) SliderRow("ed.s.spacing", 1, 15, spacing, v => spacing = v);
            KeyHints(body, "ЛКМ / LMB", "ed.k.place", "Q / E", "ed.k.turn", "[  ]", "ed.k.scale", "R", "ed.k.random");
        }

        void FillObjects(VisualElement grid) {
            grid.Clear();
            for (int i = 0; i < catalog.items.Length; i++) {
                var item = catalog.items[i];
                if (item.castle || item.unit || category != "all" && item.category != category) continue;
                string name = ItemName(item);
                if (search.Length > 0 && name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 && item.title.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                int n = i;
                ObjectTile(grid, n, n == selectedItem, () => selectedItem = n);
            }
        }

        void ObjectTile(VisualElement grid, int n, bool on, Action pick) {
            var item = catalog.items[n];
            var b = Btn(grid, "ed-object", () => {
                pick();
                Refresh();
                Toast(T("ed.n.picked.obj", ItemName(item)));
            });
            var pic = new Image { image = Thumbnail(item), scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            pic.AddToClassList("ed-object-img");
            b.Add(pic);
            Text(b, "ed-object-name", ItemName(item));
            b.EnableInClassList("ed-on", on);
        }

        void UnitsPanel() {
            foreach (var (faction, key) in new[] { (Faction.Player, "ed.faction.crown"), (Faction.Enemy, "ed.faction.ashen"), (Faction.Wildlife, "ed.faction.wild") }) {
                Section(key);
                var grid = Div(body, "ed-objects");
                for (int i = 0; i < catalog.items.Length; i++) {
                    var item = catalog.items[i];
                    if (!item.unit || item.faction != faction) continue;
                    int n = i;
                    ObjectTile(grid, n, n == selectedUnit, () => selectedUnit = n);
                }
            }
            Section("ed.sec.placement");
            var count = new SliderInt(T("ed.s.squad"), 1, 12) { value = squad, showInputField = true, focusable = false };
            count.AddToClassList("ed-slider");
            count.RegisterValueChangedCallback(e => squad = e.newValue);
            body.Add(count);
            SliderRow("ed.s.rotation", 0, 360, yaw, v => yaw = v);
            Check("ed.c.randomyaw", randomYaw, v => randomYaw = v, "R");
            Note(T("ed.note.units"));
            KeyHints(body, "ЛКМ / LMB", "ed.k.unit", "Q / E", "ed.k.turn", "R", "ed.k.random");
        }

        static Glyph CategoryGlyph(string c) => c switch {
            "buildings" => Glyph.House, "trees" => Glyph.Objects, "resources" => Glyph.Ore, "props" => Glyph.Crate,
            "bushes" => Glyph.Bush, "rocks" => Glyph.Rock, _ => Glyph.Grid,
        };

        void PlayersPanel() {
            Note(T("ed.note.players"));
            for (int s = 0; s < 8; s++) {
                int n = s;
                var c = Castle(s);
                var r = Div(body, "ed-slot");
                r.EnableInClassList("ed-on", s == slot);
                r.RegisterCallback<ClickEvent>(_ => {
                    slot = n;
                    Refresh();
                });
                var chip = Text(r, "ed-chip", (s + 1).ToString());
                chip.style.backgroundColor = SlotColors[s];
                var info = Div(r, "ed-slot-info");
                Text(info, "ed-slot-name", T("ed.slot", s + 1));
                Text(info, "ed-slot-state", c ? T("ed.slot.at", c.transform.position.x.ToString("0"), c.transform.position.z.ToString("0")) : T("ed.slot.empty"));
                var who = c ? c.data.occupant : s == slot ? occupant : CastleOccupant.Bot;
                var seg = Div(r, "ed-seg");
                foreach (var o in new[] { CastleOccupant.Player, CastleOccupant.Bot }) {
                    var b = Btn(seg, "ed-seg-btn", () => {
                        slot = n;
                        SetOccupant(n, o);
                    }, T(o == CastleOccupant.Player ? "ed.player" : "ed.bot"));
                    b.EnableInClassList("ed-on", c ? c.data.occupant == o : n == slot && occupant == o);
                }
                if (c) {
                    var show = Btn(r, "ed-icon-btn", () => FocusOn(Castle(n).transform.position));
                    show.Add(new EdIcon(Glyph.Focus));
                    Tip(show, T("ed.slot.show"));
                    var del = Btn(r, "ed-icon-btn", () => RemoveCastle(n));
                    del.Add(new EdIcon(Glyph.Delete));
                    Tip(del, T("ed.slot.remove"));
                }
            }
            bool hasPlayer = placed.Any(o => o.data.castleSlot >= 0 && o.data.occupant == CastleOccupant.Player);
            Note(hasPlayer ? T("ed.note.ready") : T("ed.note.noplayer"));
            KeyHints(body, "ЛКМ / LMB", "ed.k.castle", "F", "ed.k.focus");
        }

        void WaterPanel() {
            Text(body, "ed-big", T("ed.water.level", document.waterLevel.ToString("0.0")));
            var s = SliderRow("ed.s.water", 0, 60, document.waterLevel, v => SetWater(v, false));
            s.RegisterCallback<PointerDownEvent>(_ => Remember(), TrickleDown.TrickleDown);
            Note(T("ed.note.water"));
            KeyHints(body, "ЛКМ / LMB", "ed.k.waterclick");
        }

        void SelectPanel() {
            if (selected.Count == 0) {
                Note(T("ed.note.select"));
                KeyHints(body, "ЛКМ / LMB", "ed.k.select", "Shift+LMB", "ed.k.add", "Drag", "ed.k.box", "Ctrl+A", "ed.k.all",
                    "G", "ed.k.move", "Q / E", "ed.k.turn", "Ctrl+D", "ed.k.copy", "Ctrl+C / V", "ed.k.paste", "Del", "ed.k.delete", "Esc", "ed.k.deselect");
                return;
            }
            var card = Div(body, "ed-card");
            var item = catalog.Find(selection.data.assetId);
            var pic = new Image { image = Thumbnail(item), scaleMode = ScaleMode.ScaleToFit };
            pic.AddToClassList("ed-card-img");
            card.Add(pic);
            var info = Div(card, "ed-card-info");
            if (selected.Count == 1) {
                Text(info, "ed-card-name", selection.data.castleSlot >= 0 ? T("ed.slot", selection.data.castleSlot + 1) : ItemName(item));
                var at = selection.transform.position;
                Text(info, "ed-card-meta", T("ed.cat." + item.category) + " · " + T("ed.status.at", at.x.ToString("0"), at.z.ToString("0"), at.y.ToString("0.0")));
            } else {
                Text(info, "ed-card-name", T("ed.selected", selected.Count));
                // what is in the group, most first
                var kinds = selected.GroupBy(o => o.data.assetId).OrderByDescending(g => g.Count()).Take(4)
                    .Select(g => ItemName(catalog.Find(g.Key)) + " ×" + g.Count());
                Text(info, "ed-card-meta", string.Join(" · ", kinds));
            }
            var actions = Div(body, "ed-actions");
            ActionButton(actions, Glyph.Move, "ed.a.move", "G", StartMove);
            ActionButton(actions, Glyph.RotateLeft, "ed.a.left", "Q", () => RotateSelection(-15));
            ActionButton(actions, Glyph.RotateRight, "ed.a.right", "E", () => RotateSelection(15));
            if (selected.Any(o => o.data.castleSlot < 0)) {
                ActionButton(actions, Glyph.Copy, "ed.a.copy", "Ctrl+D", DuplicateSelection);
                ActionButton(actions, Glyph.Grid, "ed.a.same", "", SelectSame);
            }
            ActionButton(actions, Glyph.Focus, "ed.a.focus", "F", () => FocusOn(SelectionCentre()));
            ActionButton(actions, Glyph.Delete, "ed.a.delete", "Del", DeleteSelection).AddToClassList("ed-action--danger");
            if (selected.Any(o => o.data.castleSlot < 0)) {
                var s = SliderRow("ed.s.scale", .2f, 3, selection.transform.localScale.x, ScaleSelection);
                s.RegisterCallback<PointerDownEvent>(_ => Remember(), TrickleDown.TrickleDown);
            }
            KeyHints(body, "Shift+LMB", "ed.k.add", "Drag", "ed.k.dragmove", "Ctrl+C / V", "ed.k.paste", "Esc", "ed.k.deselect");
        }

        Button ActionButton(VisualElement parent, Glyph glyph, string key, string hotkey, Action click) {
            var b = Btn(parent, "ed-action", click);
            b.Add(new EdIcon(glyph));
            Text(b, "ed-action-name", T(key));
            Tip(b, T(key) + "  [" + hotkey + "]");
            return b;
        }

        void ErasePanel() {
            SliderRow("ed.s.size", 1, 60, eraseRadius, v => eraseRadius = v);
            Check("ed.c.natureonly", natureOnlyErase, v => natureOnlyErase = v);
            Note(T("ed.note.erase"));
            KeyHints(body, "ЛКМ / LMB", "ed.k.erase", "[  ]", "ed.k.size");
        }

        // ---------- dialogs ----------

        VisualElement Dialog(string title, string cls = "") {
            CloseDialog();
            modal = Div(root, "ed-modal");
            var box = Div(modal, "ed-dialog");
            if (cls.Length > 0) box.AddToClassList(cls);
            Text(box, "ed-dialog-title", title);
            Div(box, "ed-divider");
            return box;
        }

        void CloseDialog() {
            if (modal == null) return;
            modal.RemoveFromHierarchy();
            modal = null;
        }

        void Guard(Action proceed) {
            EndChange();
            if (!dirty) {
                proceed();
                return;
            }
            var box = Dialog(T("ed.d.unsaved"));
            Text(box, "ed-dialog-text", T("ed.d.unsaved.text", document.title));
            var row = Div(box, "ed-dialog-buttons");
            Btn(row, "ed-btn ed-btn--gold", () => {
                if (Save()) {
                    CloseDialog();
                    proceed();
                }
            }, T("ed.d.save"));
            Btn(row, "ed-btn", () => {
                CloseDialog();
                dirty = false;
                proceed();
            }, T("ed.d.discard"));
            Btn(row, "ed-btn", CloseDialog, T("ed.d.cancel"));
        }

        static MapGenerator.Options generator = MapGenerator.Default;
        static bool randomMap;

        // New map: empty (one ground layer) or generated (seed, hills, water, forest, bots).
        void ShowNew() {
            int size = 256, ground = 0;
            var box = Dialog(T("ed.d.new"), "ed-dialog--wide");
            var kind = Div(box, "ed-seg ed-seg--wide");
            var content = new VisualElement();
            box.Add(content);
            void Fill() {
                kind.Clear();
                foreach (var (random, key) in new[] { (false, "ed.d.empty"), (true, "ed.d.random") }) {
                    var b = Btn(kind, "ed-seg-btn", () => {
                        randomMap = random;
                        Fill();
                    }, T(key));
                    b.EnableInClassList("ed-on", randomMap == random);
                }
                content.Clear();
                Text(content, "ed-dialog-label", T("ed.d.size"));
                var sizes = Div(content, "ed-sizes");
                foreach (var (m, key) in new[] { (128, "ed.size.s"), (256, "ed.size.m"), (512, "ed.size.l"), (1024, "ed.size.xl") }) {
                    var b = Btn(sizes, "ed-size", () => {
                        size = m;
                        Fill();
                    });
                    Text(b, "ed-size-name", T(key));
                    Text(b, "ed-size-m", m + " × " + m + " m");
                    b.EnableInClassList("ed-on", m == size);
                }
                if (!randomMap) {
                    Text(content, "ed-dialog-label", T("ed.d.ground"));
                    var row = Div(content, "ed-swatches ed-swatches--row");
                    int count = Mathf.Min(catalog.starterLayers, catalog.layers.Length);
                    for (int i = 0; i < count; i++) {
                        int n = i;
                        var b = Btn(row, "ed-swatch", () => {
                            ground = n;
                            Fill();
                        });
                        Div(b, "ed-swatch-img").style.backgroundImage = catalog.layers[i].diffuseTexture;
                        Text(b, "ed-swatch-name", LayerName(catalog.layers[i].name));
                        b.EnableInClassList("ed-on", n == ground);
                    }
                    return;
                }
                Text(content, "ed-dialog-label", T("ed.d.landscape"));
                var seedRow = Div(content, "ed-row");
                var seed = new IntegerField(T("ed.gen.seed")) { value = generator.seed };
                seed.AddToClassList("ed-seed");
                seed.RegisterValueChangedCallback(e => generator.seed = e.newValue);
                seedRow.Add(seed);
                var dice = Btn(seedRow, "ed-icon-btn ed-icon-btn--big", () => {
                    generator.seed = UnityEngine.Random.Range(1, 99999);
                    Fill();
                });
                dice.Add(new EdIcon(Glyph.Dice));
                Tip(dice, T("ed.gen.dice"));
                SliderRowIn(content, "ed.gen.hills", 0, 1, generator.hills, v => generator.hills = v);
                SliderRowIn(content, "ed.gen.water", 0, 1, generator.water, v => generator.water = v);
                SliderRowIn(content, "ed.gen.forest", 0, 1, generator.forest, v => generator.forest = v);
                IntRow(content, "ed.gen.bots", 0, 7, generator.bots, v => generator.bots = v);
                Text(content, "ed-note", T("ed.gen.note"));
            }
            Fill();
            var buttons = Div(box, "ed-dialog-buttons");
            Btn(buttons, "ed-btn ed-btn--gold", () => {
                CloseDialog();
                if (!randomMap) {
                    NewMap(size, ground, 8);
                    return;
                }
                var map = MapGenerator.Generate(catalog, size, generator);
                Open(map);
                dirty = true; // generated work: leaving asks to save it
                Toast(T("ed.n.generated", map.objects.Length));
                Refresh();
            }, T("ed.d.create"));
            Btn(buttons, "ed-btn", CloseDialog, T("ed.d.cancel"));
        }

        void ShowLibrary() {
            var box = Dialog(T("ed.d.library"), "ed-dialog--wide");
            var list = new ScrollView();
            list.AddToClassList("ed-library");
            box.Add(list);
            Directory.CreateDirectory(MapStorage.Folder);
            var files = Directory.GetFiles(MapStorage.Folder, "*.kodmap").OrderByDescending(File.GetLastWriteTimeUtc).ToArray();
            if (files.Length == 0) Text(list, "ed-dialog-text", T("ed.d.nomaps"));
            foreach (var file in files) {
                try {
                    var map = MapStorage.Load(file, catalog);
                    var card = Div(list, "ed-mapcard");
                    var preview = Div(card, "ed-mapcard-img");
                    var png = Path.ChangeExtension(file, ".png");
                    if (File.Exists(png)) {
                        var tex = new Texture2D(2, 2);
                        if (tex.LoadImage(File.ReadAllBytes(png))) preview.style.backgroundImage = tex;
                    }
                    var info = Div(card, "ed-mapcard-info");
                    Text(info, "ed-mapcard-name", map.title);
                    int castles = map.objects.Count(o => o.castleSlot >= 0), bots = map.objects.Count(o => o.castleSlot >= 0 && o.occupant == CastleOccupant.Bot);
                    Text(info, "ed-mapcard-meta", T("ed.d.mapmeta", map.size.x, castles, bots, File.GetLastWriteTime(file).ToString("g")));
                    if (!string.IsNullOrWhiteSpace(map.settings.description)) Text(info, "ed-mapcard-desc", map.settings.description);
                    Btn(card, "ed-btn ed-btn--small ed-btn--gold", () => {
                        try {
                            CloseDialog();
                            Open(MapStorage.Load(file, catalog));
                        } catch (Exception e) {
                            Toast(T("ed.n.openfail", e.Message), true);
                        }
                    }, T("ed.d.open"));
                    string path = file;
                    Btn(card, "ed-btn ed-btn--small", () => ConfirmDelete(path, map.title), T("ed.d.delete"));
                } catch (Exception e) {
                    Text(list, "ed-dialog-text", Path.GetFileName(file) + ": " + e.Message);
                }
            }
            var row = Div(box, "ed-dialog-buttons");
            Btn(row, "ed-btn", () => Application.OpenURL(new Uri(MapStorage.Folder + Path.DirectorySeparatorChar).AbsoluteUri), T("ed.d.folder"));
            Btn(row, "ed-btn", CloseDialog, T("ed.d.close"));
        }

        // The scenario: briefing text, the player's start, the bots' raids. One undo step for the whole dialog.
        void ShowScenario() {
            EndChange();
            var before = MapStorage.Encode(Capture(), catalog, true);
            var st = document.settings;
            string was = JsonUtility.ToJson(st);
            var box = Dialog(T("ed.d.scenario"), "ed-dialog--wide");
            var scroll = new ScrollView();
            scroll.AddToClassList("ed-library");
            box.Add(scroll);
            void Fill() {
                scroll.Clear();
                Text(scroll, "ed-dialog-label", T("ed.sc.description"));
                var desc = new TextField { multiline = true, value = st.description, maxLength = 1000 };
                desc.AddToClassList("ed-desc");
                desc.textEdition.placeholder = T("ed.sc.description.hint");
                desc.RegisterValueChangedCallback(e => st.description = e.newValue ?? "");
                scroll.Add(desc);
                Text(scroll, "ed-dialog-label", T("ed.sc.start"));
                IntRow(scroll, "ed.sc.wood", 0, 2000, st.wood, v => st.wood = v);
                IntRow(scroll, "ed.sc.stone", 0, 2000, st.stone, v => st.stone = v);
                IntRow(scroll, "ed.sc.food", 0, 2000, st.food, v => st.food = v);
                var troops = new Toggle { text = T("ed.sc.troops"), value = st.troops, focusable = false };
                troops.AddToClassList("ed-check");
                troops.RegisterValueChangedCallback(e => st.troops = e.newValue);
                scroll.Add(troops);
                Text(scroll, "ed-dialog-label", T("ed.sc.bots"));
                var presets = Div(scroll, "ed-seg ed-seg--wide");
                for (int i = 0; i < 4; i++) {
                    int n = i;
                    var b = Btn(presets, "ed-seg-btn", () => {
                        if (n < 3) st.Use(n);
                        else st.difficulty = 3;
                        Fill();
                    }, T("ed.sc.diff." + n));
                    b.EnableInClassList("ed-on", st.difficulty == n);
                }
                void Custom() => st.difficulty = 3;
                IntRow(scroll, "ed.sc.raidstart", 0, 30, Mathf.RoundToInt(st.raidStart / 60), v => { st.raidStart = v * 60; Custom(); });
                IntRow(scroll, "ed.sc.interval", 1, 10, Mathf.RoundToInt(st.raidInterval / 60), v => { st.raidInterval = v * 60; Custom(); });
                IntRow(scroll, "ed.sc.size", 1, 20, st.raidSize, v => { st.raidSize = v; Custom(); });
                IntRow(scroll, "ed.sc.growth", 0, 6, st.raidGrowth, v => { st.raidGrowth = v; Custom(); });
                IntRow(scroll, "ed.sc.guards", 0, 20, st.guards, v => { st.guards = v; Custom(); });
                Text(scroll, "ed-note", T("ed.sc.note"));
            }
            Fill();
            var row = Div(box, "ed-dialog-buttons");
            Btn(row, "ed-btn ed-btn--gold", () => {
                st.Clamp();
                CloseDialog();
                if (JsonUtility.ToJson(st) == was) return;
                undo.Add(before);
                redo.Clear();
                TrimHistory();
                dirty = true;
                Toast(T("ed.n.scenario"));
                Refresh();
            }, T("ed.d.done"));
        }

        static void IntRow(VisualElement parent, string key, int min, int max, int value, Action<int> change) {
            var s = new SliderInt(Loc.T(key), min, max) { value = Mathf.Clamp(value, min, max), showInputField = true, focusable = false };
            s.AddToClassList("ed-slider");
            s.RegisterValueChangedCallback(e => change(e.newValue));
            parent.Add(s);
        }

        void ConfirmDelete(string path, string title) {
            var box = Dialog(T("ed.d.delete.title"));
            Text(box, "ed-dialog-text", T("ed.d.delete.text", title));
            var row = Div(box, "ed-dialog-buttons");
            Btn(row, "ed-btn ed-btn--danger", () => {
                File.Delete(path);
                foreach (var extra in new[] { path + ".bak", Path.ChangeExtension(path, ".png") })
                    if (File.Exists(extra)) File.Delete(extra);
                Toast(T("ed.n.mapdeleted", title));
                ShowLibrary();
            }, T("ed.d.delete"));
            Btn(row, "ed-btn", ShowLibrary, T("ed.d.cancel"));
        }
    }
}
