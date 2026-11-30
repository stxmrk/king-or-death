using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace KingOrDeath.Mapping {
    public enum EditorTool { Terrain, Paint, Paths, Objects, Units, Players, Water, Select, Erase }

    // The in-game map editor (World Editor style): terrain sculpt and paint, objects, player starts, water, select
    // and erase, with undo, a minimap and a test match. This half is the world and input; RuntimeMapEditorUI the panels.
    public sealed partial class RuntimeMapEditor : MonoBehaviour {
        // A map id to reopen when the menu comes back after a test match.
        public static string ReturnTo;

        public RuntimeMapCatalog catalog;
        public MapDocument document;
        public Terrain terrain;
        public readonly List<RuntimeMapObject> placed = new List<RuntimeMapObject>();
        public MapBrush brush = new MapBrush();
        public EditorTool tool;

        // tool state
        bool lowerMode, mixPaint, smoothPaint, randomYaw = true, randomScale, scatter, natureOnlyErase;
        int selectedItem = -1, selectedUnit = -1, paintLayer, slot, squad = 1;
        float yaw, scale = 1, spacing = 4, eraseRadius = 6;
        CastleOccupant occupant;
        RuntimeMapObject selection, hover;
        bool moving, dragging;
        Vector3 dragFrom, moveOrigin;

        // camera
        Camera view;
        Vector3 focus;
        float distance = 155, azimuth = 30, elevation = 48;
        Vector2 lastMouse;

        // world helpers
        Transform world, objectsRoot;
        LineRenderer ring;
        GameObject ghost, water;
        int ghostItem = -1;
        Material ringMaterial, ghostMaterial, waterMaterial;
        Vector3 hit, previousHit;
        bool hasHit, pointerOverUI, stroke, strokeChanged, dirty, typing;

        readonly List<byte[]> undo = new List<byte[]>(), redo = new List<byte[]>();
        byte[] beforeStroke;
        const int HelperLayer = 5; // UI layer: brush ring and ghost stay out of the minimap and thumbnails

        public bool Dirty => dirty;
        public bool CanUndo => undo.Count > 0;
        public bool CanRedo => redo.Count > 0;
        public Camera View => view;
        public RuntimeMapObject Selection => selection;
        // the Objects and Units tools each keep their own pick
        public RuntimeMapCatalog.Item SelectedItem {
            get {
                int i = tool == EditorTool.Units ? selectedUnit : selectedItem;
                return i >= 0 && i < catalog.items.Length ? catalog.items[i] : null;
            }
        }

        public void Initialize(RuntimeMapCatalog assets, PanelSettings panel) {
            catalog = assets;
            MapEditorText.Register();
            world = new GameObject("Map environment").transform;
            world.SetParent(transform);
            objectsRoot = new GameObject("Authored objects").transform;
            objectsRoot.SetParent(world);
            view = new GameObject("Editor camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            view.transform.SetParent(transform);
            view.tag = "MainCamera";
            view.fieldOfView = 45;
            view.farClipPlane = 3000;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color(.09f, .12f, .13f);
            // the game's levels light: warm sun, trilight ambient
            var sun = new GameObject("Map sun").AddComponent<Light>();
            sun.transform.SetParent(transform);
            sun.type = LightType.Directional;
            sun.color = new Color(1, .9f, .76f);
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = .75f;
            sun.transform.rotation = Quaternion.Euler(48, -38, 0);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.56f, .62f, .66f);
            RenderSettings.ambientEquatorColor = new Color(.4f, .43f, .38f);
            RenderSettings.ambientGroundColor = new Color(.24f, .24f, .2f);
            RenderSettings.fog = false;
            ringMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            ringMaterial.SetColor("_BaseColor", new Color(.95f, .8f, .45f));
            ring = new GameObject("Brush preview").AddComponent<LineRenderer>();
            ring.gameObject.layer = HelperLayer;
            ring.transform.SetParent(transform);
            ring.sharedMaterial = ringMaterial;
            ring.positionCount = 97;
            ring.widthMultiplier = .16f;
            ring.useWorldSpace = true;
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ghostMaterial = new Material(ringMaterial);
            waterMaterial = WaterMaterial();
            BuildUI(panel);
            NewMap(256, 0, 8);
            Shader.SetGlobalFloat("_KODWindPreview", 0);
            Shader.SetGlobalFloat("_VegPushCount", 0);
            if (!string.IsNullOrEmpty(ReturnTo)) {
                string id = ReturnTo;
                ReturnTo = null;
                try {
                    Open(MapStorage.Load(MapStorage.PathFor(MapStorage.Folder, id), catalog));
                } catch (Exception e) {
                    Toast(T("ed.n.openfail", e.Message), true);
                }
            }
        }

        // The game's water (the level kit's material) so the map looks as it will in a match.
        Material WaterMaterial() {
            if (catalog.water) return new Material(catalog.water);
            var m = new Material(ringMaterial);
            m.SetColor("_BaseColor", new Color(.2f, .45f, .55f));
            return m;
        }

        static string T(string key) => Loc.T(key);
        static string T(string key, params object[] args) => Loc.F(key, args);

        // ---------- document ----------

        public void NewMap(int metres, int baseLayer, float height) {
            int layers = Mathf.Min(catalog.starterLayers, catalog.layers.Length), res = MapDocument.HeightResolutionFor(metres);
            var map = new MapDocument {
                size = new Vector3(metres, 128, metres),
                heightResolution = res,
                alphaResolution = res - 1,
                title = T("ed.untitled"),
                layerIds = catalog.layers.Take(layers).Select(l => l.name).ToArray(),
                waterLevel = Mathf.Max(0, height - 4),
            };
            map.heights = Enumerable.Repeat(Mathf.Clamp01(height / 128), res * res).ToArray();
            map.splats = new float[(res - 1) * (res - 1) * layers];
            baseLayer = Mathf.Clamp(baseLayer, 0, layers - 1);
            for (int i = 0; i < (res - 1) * (res - 1); i++)
                map.splats[i * layers + baseLayer] = 1;
            Apply(map);
            undo.Clear();
            redo.Clear();
            dirty = false;
            Frame();
            Toast(T("ed.n.new"));
            Refresh();
        }

        public void Open(MapDocument map) {
            Apply(map);
            undo.Clear();
            redo.Clear();
            dirty = false;
            Frame();
            Toast(T("ed.n.opened", map.title));
            Refresh();
        }

        void Frame() {
            focus = new Vector3(document.size.x / 2, 0, document.size.z / 2);
            distance = document.size.x * .7f;
        }

        public MapDocument Capture() {
            var data = terrain.terrainData;
            var h = data.GetHeights(0, 0, document.heightResolution, document.heightResolution);
            var a = data.GetAlphamaps(0, 0, document.alphaResolution, document.alphaResolution);
            document.heights = new float[h.Length];
            Buffer.BlockCopy(h, 0, document.heights, 0, h.Length * sizeof(float));
            document.splats = new float[a.Length];
            Buffer.BlockCopy(a, 0, document.splats, 0, a.Length * sizeof(float));
            document.objects = placed.Where(p => p).Select(p => {
                p.data.position = p.transform.position;
                p.data.yaw = p.transform.eulerAngles.y;
                p.data.scale = p.transform.localScale.x;
                p.data.groundOffset = p.attachment.offset;
                return p.data;
            }).ToArray();
            return document;
        }

        public void Apply(MapDocument map) {
            map.Validate(catalog); // before anything of the current map is replaced
            selection = hover = null;
            moving = dragging = false;
            if (terrain) {
                var old = terrain.terrainData;
                terrain.gameObject.SetActive(false);
                Destroy(terrain.gameObject);
                Destroy(old);
            }
            foreach (var p in placed)
                if (p) {
                    p.gameObject.SetActive(false);
                    Destroy(p.gameObject);
                }
            placed.Clear();
            document = map;
            var data = new TerrainData { heightmapResolution = map.heightResolution, alphamapResolution = map.alphaResolution, size = map.size };
            data.terrainLayers = map.layerIds.Select(id => catalog.layers.First(l => l.name == id)).ToArray();
            var h = new float[map.heightResolution, map.heightResolution];
            Buffer.BlockCopy(map.heights, 0, h, 0, map.heights.Length * sizeof(float));
            data.SetHeights(0, 0, h);
            var a = new float[map.alphaResolution, map.alphaResolution, map.layerIds.Length];
            Buffer.BlockCopy(map.splats, 0, a, 0, map.splats.Length * sizeof(float));
            data.SetAlphamaps(0, 0, a);
            terrain = Terrain.CreateTerrainGameObject(data).GetComponent<Terrain>();
            terrain.transform.SetParent(world);
            terrain.materialTemplate = catalog.terrainMaterial;
            terrain.heightmapPixelError = 3;
            terrain.basemapDistance = 1500;
            foreach (var o in map.objects)
                Spawn(o);
            paintLayer = Mathf.Clamp(paintLayer, 0, data.terrainLayers.Length - 1);
            for (int i = 0; i < 5; i++)
                brush.layers[i] = data.terrainLayers[Mathf.Min(i, data.terrainLayers.Length - 1)];
            UpdateWater();
            MarkMinimap();
        }

        void UpdateWater() {
            if (!water) {
                water = GameObject.CreatePrimitive(PrimitiveType.Plane);
                water.name = "Water level";
                water.transform.SetParent(world);
                Destroy(water.GetComponent<Collider>());
                var r = water.GetComponent<Renderer>();
                r.sharedMaterial = waterMaterial;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            water.transform.position = new Vector3(document.size.x * .5f, document.waterLevel, document.size.z * .5f);
            water.transform.localScale = new Vector3(document.size.x / 10, 1, document.size.z / 10);
            MarkMinimap();
        }

        // A bot's castle shows the Ashen hall it becomes in a match; everything else its own visual.
        GameObject VisualFor(MapObjectData data) {
            var item = catalog.Find(data.assetId);
            if (item.castle && data.occupant == CastleOccupant.Bot) {
                var hall = catalog.items.FirstOrDefault(i => i.source == catalog.enemyCastle);
                if (hall != null) return hall.prefab;
            }
            return item.prefab;
        }

        RuntimeMapObject Spawn(MapObjectData data) {
            var item = catalog.Find(data.assetId);
            var go = Instantiate(VisualFor(data), objectsRoot);
            go.name = item.title;
            go.transform.SetPositionAndRotation(data.position, Quaternion.Euler(0, data.yaw, 0));
            go.transform.localScale = Vector3.one * data.scale;
            var marker = go.AddComponent<RuntimeMapObject>();
            marker.data = data;
            marker.attachment = go.AddComponent<TerrainAttachment>();
            marker.attachment.terrain = terrain;
            marker.attachment.foundation = item.building;
            marker.attachment.footprint = item.footprint;
            marker.attachment.offset = data.groundOffset;
            marker.attachment.Snap();
            placed.Add(marker);
            MarkMinimap();
            return marker;
        }

        void Remove(RuntimeMapObject o) {
            placed.Remove(o);
            if (selection == o) selection = null;
            if (hover == o) hover = null;
            o.gameObject.SetActive(false);
            Destroy(o.gameObject);
            MarkMinimap();
        }

        void FollowTerrain() {
            foreach (var p in placed)
                if (p) p.attachment.Snap();
        }

        // ---------- history ----------

        void BeginChange() {
            if (beforeStroke == null) beforeStroke = MapStorage.Encode(Capture(), catalog, true);
            stroke = true;
            strokeChanged = false;
            previousHit = hit;
        }

        void Changed() {
            strokeChanged = true;
            dirty = true;
        }

        void EndChange() {
            if (!stroke) return;
            stroke = false;
            terrain.terrainData.SyncHeightmap();
            FollowTerrain();
            if (strokeChanged && beforeStroke != null) {
                undo.Add(beforeStroke);
                redo.Clear();
                TrimHistory();
                MarkMinimap();
                Refresh();
            }
            beforeStroke = null;
        }

        // A one-shot change (a button, a key): snapshot first, then change.
        void Remember() {
            EndChange();
            undo.Add(MapStorage.Encode(Capture(), catalog, true));
            redo.Clear();
            TrimHistory();
            dirty = true;
        }

        void TrimHistory() {
            while (undo.Count > 30 || undo.Sum(b => (long)b.Length) > 96 * 1024 * 1024)
                undo.RemoveAt(0);
        }

        public void History(bool forward) {
            EndChange();
            var source = forward ? redo : undo;
            var target = forward ? undo : redo;
            if (source.Count == 0) return;
            var next = MapStorage.Decode(source[source.Count - 1], catalog);
            target.Add(MapStorage.Encode(Capture(), catalog, true));
            source.RemoveAt(source.Count - 1);
            Apply(next);
            dirty = true;
            Toast(T(forward ? "ed.n.redo" : "ed.n.undo"));
            Refresh();
        }

        // ---------- placement ----------

        bool Placement(Vector3 p, RuntimeMapCatalog.Item item, float objectYaw, float objectScale, RuntimeMapObject ignore, int castleSlot, CastleOccupant castleOwner, out string reason) {
            reason = "";
            var size = item.footprint * objectScale;
            float min = float.MaxValue, max = float.MinValue;
            int n = item.building ? 10 : 0;
            for (int z = 0; z <= n; z++)
                for (int x = 0; x <= n; x++) {
                    var q = n == 0 ? p : p + Quaternion.Euler(0, objectYaw, 0) * new Vector3((x / (float)n - .5f) * size.x, 0, (z / (float)n - .5f) * size.y);
                    if (q.x < 0 || q.z < 0 || q.x > document.size.x || q.z > document.size.z) {
                        reason = T("ed.r.edge");
                        return false;
                    }
                    float h = terrain.SampleHeight(q);
                    min = Mathf.Min(h, min);
                    max = Mathf.Max(h, max);
                    if (item.building && terrain.terrainData.GetSteepness(q.x / document.size.x, q.z / document.size.z) > 7) {
                        reason = T("ed.r.slope");
                        return false;
                    }
                }
            if (min < document.waterLevel) {
                reason = T("ed.r.water");
                return false;
            }
            if (item.building && max - min > .45f) {
                reason = T("ed.r.level");
                return false;
            }
            if (item.castle && castleOwner == CastleOccupant.Player && placed.Any(o => o != ignore && o.data.castleSlot >= 0 && o.data.castleSlot != castleSlot && o.data.occupant == CastleOccupant.Player)) {
                reason = T("ed.r.oneplayer");
                return false;
            }
            foreach (var other in placed) {
                if (other == ignore || item.castle && other.data.castleSlot == castleSlot) continue;
                var old = catalog.Find(other.data.assetId);
                float gap = item.building || old.building
                    ? (Mathf.Max(size.x, size.y) + Mathf.Max(old.footprint.x, old.footprint.y) * other.data.scale) * .5f
                    : .7f;
                if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(other.transform.position.x, other.transform.position.z)) < gap) {
                    reason = T("ed.r.overlap");
                    return false;
                }
            }
            return true;
        }

        bool CanPlace(Vector3 p, out string reason) {
            var item = SelectedItem;
            if (item == null) {
                reason = T("ed.r.pick");
                return false;
            }
            return Placement(p, item, yaw, scale, null, -1, CastleOccupant.Player, out reason);
        }

        void StampObject(Vector3 p) {
            var item = SelectedItem;
            if (placed.Count >= 12000) {
                Toast(T("ed.r.limit"), true);
                return;
            }
            if (!CanPlace(p, out var reason)) {
                if (!scatter) Toast(reason, true);
                return;
            }
            float s = randomScale ? scale * UnityEngine.Random.Range(.85f, 1.2f) : scale;
            Spawn(new MapObjectData { instanceId = Guid.NewGuid().ToString("N"), assetId = item.id, position = p, yaw = yaw, scale = s });
            Changed();
            if (randomYaw) yaw = UnityEngine.Random.Range(0, 360f);
        }

        // A unit squad in a loose grid round p; each unit is checked on its own.
        void StampSquad(Vector3 p) {
            var item = SelectedItem;
            int n = item != null && item.unit ? squad : 1, columns = Mathf.CeilToInt(Mathf.Sqrt(n));
            float gap = item != null && item.unitKind == UnitKind.Wagon ? 4.5f : 2.2f;
            var turn = Quaternion.Euler(0, yaw, 0);
            for (int i = 0; i < n; i++) {
                var offset = new Vector3((i % columns - (columns - 1) / 2f) * gap, 0, (i / columns - (n - 1) / columns / 2f) * gap);
                var at = p + turn * offset;
                at.y = terrain.SampleHeight(at);
                float keep = yaw;
                StampObject(at);
                if (n > 1) yaw = keep; // a squad faces one way
            }
            if (n > 1 && randomYaw) yaw = UnityEngine.Random.Range(0, 360f);
        }

        public RuntimeMapObject Castle(int s) => placed.FirstOrDefault(o => o && o.data.castleSlot == s);

        // Puts slot s's castle at p (moves it when it already stands somewhere).
        void PlaceCastle(Vector3 p) {
            var item = catalog.items.First(i => i.castle);
            var existing = Castle(slot);
            var owner = existing ? existing.data.occupant : occupant;
            if (!Placement(p, item, 0, 1, existing, slot, owner, out var reason)) {
                Toast(reason, true);
                return;
            }
            Remember();
            if (existing) Remove(existing);
            Spawn(new MapObjectData { instanceId = Guid.NewGuid().ToString("N"), assetId = item.id, position = p, castleSlot = slot, occupant = owner });
            Toast(T("ed.n.castle", slot + 1, T(owner == CastleOccupant.Player ? "ed.player" : "ed.bot")));
            Refresh();
        }

        public void SetOccupant(int s, CastleOccupant who) {
            var castle = Castle(s);
            if (!castle) {
                slot = s;
                occupant = who;
                Refresh();
                return;
            }
            if (castle.data.occupant == who) return;
            if (who == CastleOccupant.Player && placed.Any(o => o != castle && o.data.castleSlot >= 0 && o.data.occupant == CastleOccupant.Player)) {
                Toast(T("ed.r.oneplayer"), true);
                return;
            }
            Remember();
            var data = castle.data;
            Remove(castle);
            data.occupant = who;
            Spawn(data); // the visual changes with the owner
            Refresh();
        }

        public void RemoveCastle(int s) {
            var castle = Castle(s);
            if (!castle) return;
            Remember();
            Remove(castle);
            Refresh();
        }

        public void DeleteSelection() {
            if (!selection) return;
            Remember();
            Remove(selection);
            Toast(T("ed.n.deleted"));
            Refresh();
        }

        public void DuplicateSelection() {
            if (!selection) return;
            if (selection.data.castleSlot >= 0) {
                Toast(T("ed.r.castlecopy"), true);
                return;
            }
            Remember();
            var data = JsonUtility.FromJson<MapObjectData>(JsonUtility.ToJson(selection.data));
            data.instanceId = Guid.NewGuid().ToString("N");
            data.position = selection.transform.position;
            data.yaw = selection.transform.eulerAngles.y;
            selection = Spawn(data);
            StartMove();
            Refresh();
        }

        public void StartMove() {
            if (!selection) return;
            moving = true;
            moveOrigin = selection.transform.position;
            Toast(T("ed.n.move"));
        }

        public void RotateSelection(float degrees) {
            if (!selection) return;
            Remember();
            selection.transform.rotation = Quaternion.Euler(0, selection.transform.eulerAngles.y + degrees, 0);
            selection.attachment.Snap();
            MarkMinimap();
            Refresh();
        }

        public void ScaleSelection(float value) {
            if (!selection || selection.data.castleSlot >= 0) return;
            selection.transform.localScale = Vector3.one * Mathf.Clamp(value, .2f, 3);
            selection.attachment.Snap();
            dirty = true;
        }

        public void SetWater(float level, bool record) {
            if (record) Remember();
            document.waterLevel = Mathf.Clamp(level, 0, 120);
            UpdateWater();
            dirty = true;
        }

        void Erase(Vector3 p) {
            foreach (var o in placed.ToArray()) {
                if (!o || o.data.castleSlot >= 0) continue;
                if (natureOnlyErase && catalog.Find(o.data.assetId).building) continue;
                var d = o.transform.position - p;
                if (d.x * d.x + d.z * d.z <= eraseRadius * eraseRadius) {
                    Remove(o);
                    Changed();
                }
            }
        }

        // ---------- save, test, exit ----------

        public bool Save() {
            try {
                EndChange();
                MapStorage.Save(Capture(), catalog);
                dirty = false;
                Toast(T("ed.n.saved", document.title));
                Refresh();
                return true;
            } catch (Exception e) {
                Toast(T("ed.n.savefail", e.Message), true);
                return false;
            }
        }

        // World Editor's "Test map": save, then play it; the menu reopens the editor on this map afterwards.
        public void TestMap() {
            EndChange();
            if (!placed.Any(o => o.data.castleSlot >= 0 && o.data.occupant == CastleOccupant.Player)) {
                Toast(T("ed.r.noplayer"), true);
                tool = EditorTool.Players;
                Refresh();
                return;
            }
            if (!Save()) return;
            ReturnTo = document.id;
            SaveSystem.CustomMap = document.id;
            SaveSystem.Pending = null;
            Time.timeScale = 1;
            SceneManager.LoadScene(SaveSystem.CustomMapScene);
        }

        public void Exit() => SceneManager.LoadScene(MainMenu.MenuScene);

        // ---------- frame ----------

        void Update() {
            if (!terrain || root == null) return;
            bool dialog = modal != null;
            var mouse = (Vector2)Input.mousePosition;
            var panelPoint = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(mouse.x, Screen.height - mouse.y));
            var picked = root.panel.Pick(panelPoint);
            pointerOverUI = dialog || picked != null && picked != root && picked != overlay;
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            // a click on the map ends typing in a text field, so the keys drive the editor again
            if (typing && !pointerOverUI && (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2))) {
                root.focusController?.focusedElement?.Blur();
                typing = false;
            }
            if (!dialog && !typing) Keys(ctrl, shift);
            MoveCamera(mouse, ctrl);
            var ray = view.ScreenPointToRay(mouse);
            var collider = terrain.GetComponent<TerrainCollider>();
            RaycastHit info = default;
            hasHit = !pointerOverUI && collider.Raycast(ray, out info, 5000);
            if (hasHit) hit = info.point;
            if (Input.GetMouseButtonUp(0)) Release();
            if (!hasHit && stroke && tool <= EditorTool.Paint) EndChange();
            if (hasHit && !dialog) Pointer(ctrl, shift);
            Preview();
            UpdateStatus();
            TickMinimap();
            TickThumbnails();
            overlay.MarkDirtyRepaint();
        }

        void Keys(bool ctrl, bool shift) {
            if (tool == EditorTool.Paths) {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) ApplyPath();
                if (Input.GetKeyDown(KeyCode.Backspace)) UndoPathPoint();
                if (Input.GetKeyDown(KeyCode.Escape) && pathPoints.Count > 0) {
                    ClearPath();
                    return;
                }
            }
            if (Input.GetKeyDown(KeyCode.Escape)) {
                if (moving && selection) {
                    selection.transform.position = moveOrigin;
                    selection.attachment.Snap();
                    moving = false;
                    Toast(T("ed.n.movecancel"));
                } else if (selection) {
                    selection = null;
                    Refresh();
                } else SetTool(EditorTool.Select);
            }
            if (ctrl) {
                if (Input.GetKeyDown(KeyCode.Z)) History(false);
                if (Input.GetKeyDown(KeyCode.Y)) History(true);
                if (Input.GetKeyDown(KeyCode.S)) Save();
                if (Input.GetKeyDown(KeyCode.N)) ShowNew();
                if (Input.GetKeyDown(KeyCode.O)) ShowLibrary();
                if (Input.GetKeyDown(KeyCode.D)) DuplicateSelection();
                return;
            }
            if (Input.GetKeyDown(KeyCode.F5)) TestMap();
            for (int i = 0; i < 9; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) SetTool((EditorTool)i);
            float grow = Input.GetKeyDown(KeyCode.RightBracket) ? 1.25f : Input.GetKeyDown(KeyCode.LeftBracket) ? .8f : 1;
            if (grow != 1) {
                if (tool == EditorTool.Objects || tool == EditorTool.Units) scale = Mathf.Clamp(scale * grow, .2f, 3);
                else if (tool == EditorTool.Erase) eraseRadius = Mathf.Clamp(eraseRadius * grow, 1, 60);
                else brush.radius = Mathf.Clamp(brush.radius * grow, .5f, 60);
                Refresh();
            }
            float turn = Input.GetKeyDown(KeyCode.Q) ? -15 : Input.GetKeyDown(KeyCode.E) ? 15 : 0;
            if (turn != 0) {
                if (tool == EditorTool.Select) RotateSelection(turn);
                else {
                    yaw = Mathf.Repeat(yaw + turn, 360);
                    Refresh();
                }
            }
            if (Input.GetKeyDown(KeyCode.R) && (tool == EditorTool.Objects || tool == EditorTool.Units)) {
                randomYaw = !randomYaw;
                Refresh();
            }
            if (Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace) && tool != EditorTool.Paths) DeleteSelection();
            if (Input.GetKeyDown(KeyCode.G)) StartMove();
            if (Input.GetKeyDown(KeyCode.F)) FocusOn(selection ? selection.transform.position : Castle(slot) ? Castle(slot).transform.position : focus);
            if (Input.GetKeyDown(KeyCode.Home)) Frame();
        }

        public void FocusOn(Vector3 p) {
            focus = p;
            distance = Mathf.Min(distance, 90);
        }

        void MoveCamera(Vector2 mouse, bool ctrl) {
            Vector3 right = Quaternion.Euler(0, azimuth, 0) * Vector3.right, forward = Quaternion.Euler(0, azimuth, 0) * Vector3.forward;
            if (modal == null && !typing && !ctrl) {
                float dx = (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
                float dz = (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1 : 0) - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1 : 0);
                focus += (right * dx + forward * dz) * distance * .6f * Time.unscaledDeltaTime;
            }
            if (!pointerOverUI) {
                distance = Mathf.Clamp(distance - Input.mouseScrollDelta.y * distance * .1f, 12, 1100);
                var delta = mouse - lastMouse;
                if (Input.GetMouseButton(2)) focus -= (right * delta.x + forward * delta.y) * distance * .0016f;
                if (Input.GetMouseButton(1)) {
                    azimuth += delta.x * .25f;
                    elevation = Mathf.Clamp(elevation - delta.y * .15f, 22, 85);
                }
            }
            lastMouse = mouse;
            focus.x = Mathf.Clamp(focus.x, 0, document.size.x);
            focus.z = Mathf.Clamp(focus.z, 0, document.size.z);
            focus.y = terrain.SampleHeight(focus);
            view.transform.rotation = Quaternion.Euler(elevation, azimuth, 0);
            view.transform.position = focus - view.transform.forward * distance;
        }

        RuntimeMapObject Pick() {
            var ray = view.ScreenPointToRay(Input.mousePosition);
            RuntimeMapObject best = null;
            float bestDistance = float.MaxValue;
            foreach (var h in Physics.RaycastAll(ray, 5000)) {
                var o = h.collider.GetComponentInParent<RuntimeMapObject>();
                if (o && h.distance < bestDistance) {
                    best = o;
                    bestDistance = h.distance;
                }
            }
            return best;
        }

        void Pointer(bool ctrl, bool shift) {
            bool down = Input.GetMouseButtonDown(0), held = Input.GetMouseButton(0);
            hover = tool == EditorTool.Select && !moving ? Pick() : null;
            if (moving && selection) {
                selection.transform.position = hit;
                selection.attachment.Snap();
                if (down) CommitMove();
                return;
            }
            switch (tool) {
                case EditorTool.Terrain:
                case EditorTool.Paint:
                    if (down && ctrl && tool == EditorTool.Terrain) {
                        brush.targetHeight = hit.y;
                        brush.sculpt = SculptMode.Flatten;
                        Toast(T("ed.n.picked", hit.y.ToString("0.0")));
                        Refresh();
                        return;
                    }
                    if (down) BeginChange();
                    if (stroke && held) {
                        float dt = Mathf.Min(.05f, Time.unscaledDeltaTime);
                        int n = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(previousHit, hit) / Mathf.Max(.5f, brush.radius * .2f)), 1, 24);
                        for (int i = 1; i <= n; i++) {
                            var p = Vector3.Lerp(previousHit, hit, i / (float)n);
                            if (tool == EditorTool.Terrain) brush.Sculpt(terrain, p, dt / n, lowerMode != shift);
                            else Paint(p, dt / n, smoothPaint || shift);
                        }
                        if (tool == EditorTool.Terrain) FollowTerrain();
                        previousHit = hit;
                        Changed();
                    }
                    break;
                case EditorTool.Objects:
                case EditorTool.Units:
                    if (down) {
                        BeginChange();
                        StampSquad(hit);
                        previousHit = hit;
                    } else if (stroke && held && scatter && SelectedItem != null && !SelectedItem.building && Vector3.Distance(previousHit, hit) > spacing) {
                        StampObject(hit + UnityEngine.Random.insideUnitSphere.WithY(0) * spacing * .35f);
                        previousHit = hit;
                    }
                    break;
                case EditorTool.Players:
                    if (down) PlaceCastle(hit);
                    break;
                case EditorTool.Paths:
                    if (down) PathClick(hit);
                    break;
                case EditorTool.Water:
                    if (down) {
                        SetWater(hit.y, true);
                        Toast(T("ed.n.water", hit.y.ToString("0.0")));
                        Refresh();
                    }
                    break;
                case EditorTool.Select:
                    if (down) {
                        selection = hover;
                        dragging = selection;
                        dragFrom = hit;
                        if (selection) moveOrigin = selection.transform.position;
                        Refresh();
                    } else if (dragging && held && selection && Vector3.Distance(dragFrom, hit) > .6f) {
                        // drag to move; validated on release
                        selection.transform.position = moveOrigin + (hit - dragFrom);
                        selection.attachment.Snap();
                    }
                    break;
                case EditorTool.Erase:
                    if (down) BeginChange();
                    if (stroke && held) Erase(hit);
                    break;
            }
        }

        void Release() {
            if (dragging && selection && (selection.transform.position - moveOrigin).sqrMagnitude > .01f) CommitMove();
            dragging = false;
            EndChange();
        }

        void CommitMove() {
            var o = selection;
            var target = o.transform.position;
            o.transform.position = moveOrigin;
            var item = catalog.Find(o.data.assetId);
            if (!Placement(target, item, o.transform.eulerAngles.y, o.transform.localScale.x, o, o.data.castleSlot, o.data.occupant, out var reason)) {
                o.attachment.Snap();
                moving = dragging = false;
                Toast(reason, true);
                return;
            }
            Remember();
            o.transform.position = target;
            o.attachment.Snap();
            moving = dragging = false;
            MarkMinimap();
            Toast(T("ed.n.moved"));
            Refresh();
        }

        // One layer (World Editor style) or the five-layer mix.
        void Paint(Vector3 p, float dt, bool smooth) {
            if (!mixPaint) {
                var layers = terrain.terrainData.terrainLayers;
                brush.layers[0] = layers[Mathf.Clamp(paintLayer, 0, layers.Length - 1)];
                var weights = brush.weights;
                brush.weights = new[] { 1f, 0, 0, 0, 0 };
                brush.Paint(terrain, p, dt, smooth);
                brush.weights = weights;
                return;
            }
            brush.Paint(terrain, p, dt, smooth);
        }

        void Preview() {
            bool brushTool = tool == EditorTool.Terrain || tool == EditorTool.Paint || tool == EditorTool.Erase;
            bool objectTool = (tool == EditorTool.Objects || tool == EditorTool.Units) && SelectedItem != null || tool == EditorTool.Players;
            ring.enabled = hasHit && (brushTool || objectTool) && !moving;
            if (!ring.enabled) {
                if (ghost) ghost.SetActive(false);
                return;
            }
            var item = tool == EditorTool.Players ? catalog.items.First(i => i.castle) : SelectedItem;
            bool valid = true;
            if (tool == EditorTool.Objects || tool == EditorTool.Units) valid = CanPlace(hit, out _);
            if (tool == EditorTool.Players) valid = Placement(hit, item, 0, 1, Castle(slot), slot, Castle(slot) ? Castle(slot).data.occupant : occupant, out _);
            var color = !valid ? new Color(1, .3f, .2f) : tool == EditorTool.Erase ? new Color(1, .45f, .3f) : tool == EditorTool.Paint ? new Color(.55f, .9f, .6f) : new Color(.95f, .8f, .45f);
            ringMaterial.SetColor("_BaseColor", color);
            ring.widthMultiplier = (.1f + .03f * Mathf.Sin(Time.unscaledTime * 5)) * Mathf.Max(1, distance / 120);
            float radius = tool == EditorTool.Erase ? eraseRadius : objectTool ? Mathf.Max(.6f, Mathf.Max(item.footprint.x, item.footprint.y) * (tool == EditorTool.Players ? 1 : scale) * .5f) : brush.radius;
            bool square = brushTool && tool != EditorTool.Erase && brush.shape == BrushShape.Square;
            for (int i = 0; i < 97; i++) {
                float a = i * Mathf.PI * 2 / 96;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                if (square) d /= Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.z));
                var p = hit + Quaternion.Euler(0, square ? brush.rotation : 0, 0) * d * radius;
                p.y = terrain.SampleHeight(p) + .15f;
                ring.SetPosition(i, p);
            }
            if (!objectTool) {
                if (ghost) ghost.SetActive(false);
                return;
            }
            int key = tool == EditorTool.Players ? -2 - (int)(Castle(slot) ? Castle(slot).data.occupant : occupant) : Array.IndexOf(catalog.items, item);
            if (ghostItem != key || !ghost) {
                if (ghost) Destroy(ghost);
                var prefab = tool == EditorTool.Players ? VisualFor(new MapObjectData { assetId = item.id, castleSlot = slot, occupant = Castle(slot) ? Castle(slot).data.occupant : occupant }) : item.prefab;
                ghost = Instantiate(prefab, transform);
                ghost.name = "Placement preview";
                SetLayer(ghost, HelperLayer);
                foreach (var c in ghost.GetComponentsInChildren<Collider>()) c.enabled = false;
                foreach (var r in ghost.GetComponentsInChildren<Renderer>()) {
                    r.sharedMaterials = Enumerable.Repeat(ghostMaterial, r.sharedMaterials.Length).ToArray();
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                ghostItem = key;
            }
            ghost.SetActive(true);
            ghostMaterial.SetColor("_BaseColor", new Color(color.r, color.g, color.b, .8f));
            float ghostYaw = tool == EditorTool.Players ? 0 : yaw;
            var at = hit;
            at.y = TerrainAttachment.Support(terrain, at, Quaternion.Euler(0, ghostYaw, 0), item.footprint * scale, item.building);
            ghost.transform.SetPositionAndRotation(at, Quaternion.Euler(0, ghostYaw, 0));
            ghost.transform.localScale = Vector3.one * (tool == EditorTool.Players ? 1 : scale);
        }

        static void SetLayer(GameObject go, int layer) {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        public void SetTool(EditorTool next) {
            EndChange();
            if (moving && selection) {
                selection.transform.position = moveOrigin;
                selection.attachment.Snap();
            }
            moving = dragging = false;
            if (next != tool) pathPoints.Clear();
            tool = next;
            if (tool != EditorTool.Select) selection = null;
            Refresh();
        }

        void OnApplicationFocus(bool has) {
            if (!has) EndChange();
        }

        void OnDestroy() {
            if (terrain) Destroy(terrain.terrainData);
            foreach (var m in new[] { ringMaterial, ghostMaterial, waterMaterial })
                if (m) Destroy(m);
            ReleaseMinimap();
        }
    }

    static class VectorExtensions {
        public static Vector3 WithY(this Vector3 v, float y) => new Vector3(v.x, y, v.z);
    }
}
