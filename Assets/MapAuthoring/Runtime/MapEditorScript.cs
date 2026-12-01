using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace KingOrDeath.Mapping {
    // The map's script in the editor: the Regions tool (click empty ground for a new region, click one to pick it,
    // drag to move it) and the Triggers dialog, World Editor style: objectives and "when ... do ..." triggers.
    public sealed partial class RuntimeMapEditor {
        MapRegion region;
        float regionRadius = 12;
        bool regionDrag, regionMoved;
        Vector3 regionFrom;
        Vector2 regionOrigin;
        readonly List<Label> regionLabels = new List<Label>();

        public MapRegion SelectedRegion => region;
        public MapScript Script => document.script;

        MapRegion RegionAt(Vector3 p) => document.script.regions
            .Where(r => (new Vector2(r.x - p.x, r.z - p.z)).sqrMagnitude <= r.radius * r.radius)
            .OrderBy(r => r.radius).FirstOrDefault();

        public static string RegionName(MapScript script, MapRegion r) =>
            r == null ? "—" : !string.IsNullOrWhiteSpace(r.name) ? r.name : Loc.F("ed.region.n", Array.IndexOf(script.regions, r) + 1);

        void RegionClick(Vector3 p) {
            var at = RegionAt(p);
            if (at != null) {
                region = at;
                regionDrag = true;
                regionMoved = false;
                regionFrom = p;
                regionOrigin = new Vector2(at.x, at.z);
            } else {
                Remember();
                region = new MapRegion { x = p.x, z = p.z, radius = regionRadius };
                region.name = Loc.F("ed.region.n", document.script.regions.Length + 1);
                document.script.regions = document.script.regions.Append(region).ToArray();
                Toast(T("ed.n.region", region.name));
            }
            Refresh();
        }

        void RegionFollow(Vector3 p) {
            if (!regionDrag || region == null || (p - regionFrom).sqrMagnitude < .25f && !regionMoved) return;
            if (!regionMoved) Remember(); // one undo step per drag
            regionMoved = true;
            region.x = Mathf.Clamp(regionOrigin.x + p.x - regionFrom.x, 0, document.size.x);
            region.z = Mathf.Clamp(regionOrigin.y + p.z - regionFrom.z, 0, document.size.z);
        }

        public void DeleteRegion(MapRegion r) {
            if (r == null) return;
            Remember();
            document.script.regions = document.script.regions.Where(x => x != r).ToArray();
            document.script.Clamp(document.size); // objectives and triggers drop the reference
            if (region == r) region = null;
            Toast(T("ed.n.deleted"));
            Refresh();
        }

        void RegionsPanel() {
            var s = SliderRow("ed.s.regionsize", 2, 80, region != null ? region.radius : regionRadius, v => {
                if (region != null) {
                    region.radius = v;
                    dirty = true;
                } else regionRadius = v;
            });
            s.RegisterCallback<PointerDownEvent>(_ => {
                if (region != null) Remember();
            }, TrickleDown.TrickleDown);
            Section("ed.sec.regions");
            if (document.script.regions.Length == 0) Note(T("ed.note.regions"));
            foreach (var r in document.script.regions) {
                var row = Div(body, "ed-slot");
                row.EnableInClassList("ed-on", r == region);
                var picked = r;
                row.RegisterCallback<ClickEvent>(_ => {
                    region = picked;
                    Refresh();
                });
                var name = new TextField { value = r.name, maxLength = 40 };
                name.AddToClassList("ed-region-name");
                name.RegisterValueChangedCallback(e => {
                    picked.name = e.newValue;
                    dirty = true;
                });
                row.Add(name);
                Text(row, "ed-slot-state", Mathf.RoundToInt(r.radius) + " m");
                var show = Btn(row, "ed-icon-btn", () => FocusOn(picked.Centre));
                show.Add(new EdIcon(Glyph.Focus));
                Tip(show, T("ed.slot.show"));
                var del = Btn(row, "ed-icon-btn", () => DeleteRegion(picked));
                del.Add(new EdIcon(Glyph.Delete));
                Tip(del, T("ed.a.delete"));
            }
            Note(T("ed.note.regions.use"));
            KeyHints(body, "ЛКМ / LMB", "ed.k.region", "Drag", "ed.k.regiondrag", "Del", "ed.k.regiondel");
        }

        // Region names over the map while the Regions tool is on.
        void UpdateRegionLabels() {
            var regions = document.script.regions;
            while (regionLabels.Count < regions.Length) {
                var l = new Label { pickingMode = PickingMode.Ignore };
                l.AddToClassList("ed-region-label");
                root.Insert(1, l); // under the panels
                regionLabels.Add(l);
            }
            for (int i = 0; i < regionLabels.Count; i++) {
                var l = regionLabels[i];
                bool show = i < regions.Length && tool == EditorTool.Regions && modal == null;
                Vector3 p = default;
                if (show) {
                    p = regions[i].Centre;
                    p.y = terrain.SampleHeight(p) + 2;
                    show = view.WorldToScreenPoint(p).z > 0;
                }
                l.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (!show) continue;
                var at = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, p, view);
                l.text = RegionName(document.script, regions[i]);
                l.style.left = at.x - 60;
                l.style.top = at.y - 10;
                l.EnableInClassList("ed-on", regions[i] == region);
            }
        }

        // ---------- Triggers dialog ----------

        static List<string> Names<T>(string prefix) where T : Enum => Enum.GetNames(typeof(T)).Select(n => Loc.T(prefix + n)).ToList();

        static DropdownField Drop(VisualElement parent, List<string> choices, int index, Action<int> change, string cls = "ed-drop") {
            var d = new DropdownField(choices, Mathf.Clamp(index, 0, Math.Max(0, choices.Count - 1))) { focusable = false };
            Classes(d, cls);
            d.RegisterValueChangedCallback(_ => change(d.index));
            parent.Add(d);
            return d;
        }

        static void Number(VisualElement parent, string label, int value, int min, int max, Action<int> change) {
            if (label != null) Text(parent, "ed-srow-label", label);
            var f = new IntegerField { value = value };
            f.AddToClassList("ed-num");
            f.RegisterValueChangedCallback(e => change(Mathf.Clamp(e.newValue, min, max)));
            parent.Add(f);
        }

        static void Words(VisualElement parent, string value, string hint, Action<string> change, string cls = "ed-words") {
            var f = new TextField { value = value, maxLength = 300 };
            Classes(f, cls);
            f.textEdition.placeholder = hint;
            f.RegisterValueChangedCallback(e => change(e.newValue ?? ""));
            parent.Add(f);
        }

        List<string> RegionChoices() => new[] { "—" }.Concat(document.script.regions.Select(r => RegionName(document.script, r))).ToList();
        int RegionIndex(string id) => Array.FindIndex(document.script.regions, r => r.id == id) + 1;
        string RegionId(int index) => index > 0 && index <= document.script.regions.Length ? document.script.regions[index - 1].id : "";

        // Building ids the player can build (the Crown kit), for Build objectives.
        List<string> BuildIds() => catalog.items
            .Select(i => i.source ? i.source.GetComponent<Building>() : null)
            .Where(b => b && b.def && !b.def.id.StartsWith("ashen") && b.def.id != "keep")
            .Select(b => b.def.id).Distinct().ToList();

        static readonly ResourceKind[] Stocks = { ResourceKind.Wood, ResourceKind.Stone, ResourceKind.Food };

        List<RuntimeMapCatalog.Item> UnitItems() => catalog.items.Where(i => i.unit).ToList();

        void ShowTriggers() {
            EndChange();
            var before = MapStorage.Encode(Capture(), catalog, true);
            string was = JsonUtility.ToJson(document.script);
            var box = Dialog(T("ed.d.triggers"), "ed-dialog--wide");
            var scroll = new ScrollView();
            scroll.AddToClassList("ed-library");
            scroll.AddToClassList("ed-script");
            box.Add(scroll);
            var sc = document.script;
            void Fill() {
                float y = scroll.scrollOffset.y;
                scroll.Clear();
                // objectives
                Text(scroll, "ed-dialog-label", T("ed.sc.objectives"));
                Text(scroll, "ed-note", T("ed.note.objectives"));
                for (int i = 0; i < sc.objectives.Length; i++) {
                    var o = sc.objectives[i];
                    var row = Div(scroll, "ed-srow");
                    Text(row, "ed-chip ed-chip--num", (i + 1).ToString());
                    Drop(row, Names<ObjectiveKind>("ed.ok."), (int)o.kind, v => {
                        o.kind = (ObjectiveKind)v;
                        Fill();
                    });
                    switch (o.kind) {
                        case ObjectiveKind.Build: {
                            var ids = BuildIds();
                            Number(row, null, o.count, 1, 50, v => o.count = v);
                            Drop(row, ids.Select(id => Loc.T("bld." + id, id)).ToList(), Math.Max(0, ids.IndexOf(o.target)), v => o.target = ids[v]);
                            if (!ids.Contains(o.target) && ids.Count > 0) o.target = ids[0];
                            break;
                        }
                        case ObjectiveKind.Stock: {
                            Number(row, null, o.count, 1, 100000, v => o.count = v);
                            int index = Array.FindIndex(Stocks, r => r.ToString() == o.target);
                            if (index < 0) o.target = ResourceKind.Wood.ToString();
                            Drop(row, Stocks.Select(r => Loc.T("res." + r)).ToList(), Math.Max(0, index), v => o.target = Stocks[v].ToString());
                            break;
                        }
                        case ObjectiveKind.Army:
                        case ObjectiveKind.Population:
                            Number(row, null, o.count, 1, 500, v => o.count = v);
                            break;
                        case ObjectiveKind.Survive:
                            Number(row, T("ed.srow.min"), o.count, 1, 240, v => o.count = v);
                            break;
                        case ObjectiveKind.Reach:
                            Drop(row, RegionChoices(), RegionIndex(o.region), v => o.region = RegionId(v));
                            break;
                    }
                    Words(row, o.text, T("ed.srow.text"), v => o.text = v);
                    int at = i;
                    var del = Btn(row, "ed-icon-btn", () => {
                        sc.objectives = sc.objectives.Where((_, k) => k != at).ToArray();
                        Fill();
                    });
                    del.Add(new EdIcon(Glyph.Delete));
                }
                Btn(scroll, "ed-btn ed-btn--small ed-add", () => {
                    sc.objectives = sc.objectives.Append(new MapObjective()).ToArray();
                    Fill();
                }, T("ed.sc.addobjective")).SetEnabled(sc.objectives.Length < 16);
                // triggers
                Text(scroll, "ed-dialog-label", T("ed.sc.triggers"));
                Text(scroll, "ed-note", T("ed.note.triggers"));
                for (int i = 0; i < sc.triggers.Length; i++) {
                    var t = sc.triggers[i];
                    var card = Div(scroll, "ed-trigger");
                    var head = Div(card, "ed-srow");
                    Words(head, t.name, T("ed.srow.name", i + 1), v => t.name = v, "ed-words ed-words--name");
                    int at = i;
                    var del = Btn(head, "ed-icon-btn", () => {
                        sc.triggers = sc.triggers.Where((_, k) => k != at).ToArray();
                        Fill();
                    });
                    del.Add(new EdIcon(Glyph.Delete));
                    var when = Div(card, "ed-srow");
                    Text(when, "ed-srow-label ed-srow-label--key", T("ed.srow.when"));
                    Drop(when, Names<TriggerEvent>("ed.te."), (int)t.when, v => {
                        t.when = (TriggerEvent)v;
                        Fill();
                    });
                    switch (t.when) {
                        case TriggerEvent.Time:
                            var minutes = new FloatField { value = t.minutes };
                            minutes.AddToClassList("ed-num");
                            minutes.RegisterValueChangedCallback(e => t.minutes = Mathf.Clamp(float.IsFinite(e.newValue) ? e.newValue : 1, 0, 600));
                            when.Add(minutes);
                            Text(when, "ed-srow-label", T("ed.srow.min"));
                            break;
                        case TriggerEvent.PlayerEnters:
                        case TriggerEvent.EnemyEnters:
                            Drop(when, RegionChoices(), RegionIndex(t.region), v => t.region = RegionId(v));
                            break;
                        case TriggerEvent.ObjectiveDone:
                            Drop(when, Enumerable.Range(1, Math.Max(1, sc.objectives.Length)).Select(n => T("ed.srow.objective", n)).ToList(), t.number - 1, v => t.number = v + 1);
                            break;
                        case TriggerEvent.TownsRazed:
                            Number(when, null, t.number, 1, 7, v => t.number = v);
                            break;
                    }
                    for (int k = 0; k < t.actions.Length; k++) {
                        var a = t.actions[k];
                        var row = Div(card, "ed-srow");
                        Text(row, "ed-srow-label ed-srow-label--key", k == 0 ? T("ed.srow.do") : "");
                        Drop(row, Names<ActionKind>("ed.ak."), (int)a.kind, v => {
                            a.kind = (ActionKind)v;
                            Fill();
                        });
                        switch (a.kind) {
                            case ActionKind.Message:
                                Words(row, a.text, T("ed.srow.message"), v => a.text = v);
                                break;
                            case ActionKind.Spawn: {
                                var units = UnitItems();
                                int index = units.FindIndex(u => u.unitKind == a.unit && u.faction == a.faction);
                                if (index < 0 && units.Count > 0) {
                                    index = 0;
                                    a.unit = units[0].unitKind;
                                    a.faction = units[0].faction;
                                }
                                Number(row, null, a.count, 1, 30, v => a.count = v);
                                Drop(row, units.Select(ItemName).ToList(), index, v => {
                                    a.unit = units[v].unitKind;
                                    a.faction = units[v].faction;
                                });
                                Text(row, "ed-srow-label", T("ed.srow.in"));
                                Drop(row, RegionChoices(), RegionIndex(a.region), v => a.region = RegionId(v));
                                break;
                            }
                            case ActionKind.Give:
                                Number(row, null, a.count, 1, 10000, v => a.count = v);
                                Drop(row, Stocks.Select(r => Loc.T("res." + r)).ToList(), Array.IndexOf(Stocks, a.resource), v => a.resource = Stocks[v]);
                                break;
                        }
                        int ak = k;
                        var x = Btn(row, "ed-icon-btn", () => {
                            t.actions = t.actions.Where((_, n) => n != ak).ToArray();
                            Fill();
                        });
                        x.Add(new EdIcon(Glyph.Delete));
                    }
                    Btn(card, "ed-btn ed-btn--small ed-add", () => {
                        t.actions = t.actions.Append(new MapAction()).ToArray();
                        Fill();
                    }, T("ed.sc.addaction")).SetEnabled(t.actions.Length < 12);
                }
                Btn(scroll, "ed-btn ed-btn--small ed-add", () => {
                    sc.triggers = sc.triggers.Append(new MapTrigger { actions = new[] { new MapAction() } }).ToArray();
                    Fill();
                }, T("ed.sc.addtrigger")).SetEnabled(sc.triggers.Length < 64);
                scroll.schedule.Execute(() => scroll.scrollOffset = new Vector2(0, y));
            }
            Fill();
            var buttons = Div(box, "ed-dialog-buttons");
            Btn(buttons, "ed-btn ed-btn--gold", () => {
                sc.Clamp(document.size);
                CloseDialog();
                if (JsonUtility.ToJson(sc) == was) return;
                undo.Add(before);
                redo.Clear();
                TrimHistory();
                dirty = true;
                Toast(T("ed.n.triggers", sc.objectives.Length, sc.triggers.Length));
                Refresh();
            }, T("ed.d.done"));
        }
    }
}
