using System.Collections.Generic;
using UnityEngine;

namespace StrategyEnv
{
    /// <summary>
    /// Постановка зданий: «призрак» следует за курсором, подсвечивается зелёным/красным,
    /// ЛКМ — поставить, R — повернуть, Q/E — свободный поворот (только без привязки), G — привязка к сетке вкл/выкл, Esc/ПКМ — отмена.
    /// </summary>
    public class BuildingPlacer : MonoBehaviour
    {
        public Camera cam;
        public TerrainQuery terrain;
        public BuildGrid grid;
        public MapBounds bounds;
        public BuildingDefinition[] catalog;
        public string groundLayerUnderBuilding = "dirt_dry";
        public Transform buildingsRoot;

        BuildingDefinition current;
        GameObject ghost;
        Renderer[] ghostRenderers;
        LineRenderer outline;
        MaterialPropertyBlock mpb;
        float yaw;
        bool snap = true;
        Vector2 ghostCenter;
        PlacementResult lastResult;
        bool hasHit;
        readonly List<Vector2Int> cells = new List<Vector2Int>(256);

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");

        void Awake()
        {
            mpb = new MaterialPropertyBlock();
            if (cam == null) cam = Camera.main;
        }

        public void StartPlacing(BuildingDefinition def)
        {
            Cancel();
            if (def == null || def.prefab == null) return;
            current = def;
            snap = def.snapToGrid;
            yaw = 0f;
            ghost = Instantiate(def.prefab);
            ghost.name = "Ghost_" + def.name;
            foreach (var col in ghost.GetComponentsInChildren<Collider>()) Destroy(col);
            ghostRenderers = ghost.GetComponentsInChildren<Renderer>();
            foreach (var r in ghostRenderers) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var go = new GameObject("Outline");
            go.transform.SetParent(ghost.transform, false);
            outline = go.AddComponent<LineRenderer>();
            outline.loop = true;
            outline.positionCount = 4;
            outline.widthMultiplier = 0.18f;
            outline.useWorldSpace = true;
            outline.material = new Material(Shader.Find("Sprites/Default"));
        }

        public void Cancel()
        {
            if (ghost != null) Destroy(ghost);
            ghost = null; current = null; outline = null;
        }

        void Update()
        {
            if (current == null || ghost == null || terrain == null || grid == null) return;
            if (InputCompat.CancelDown || InputCompat.RightClickDown) { Cancel(); return; }
            if (InputCompat.ToggleSnapDown) snap = !snap;

            if (InputCompat.RotateStepDown) yaw += snap ? 90f : current.rotationStep;
            if (!snap)
            {
                if (InputCompat.RotateLeft) yaw -= 90f * Time.deltaTime;
                if (InputCompat.RotateRight) yaw += 90f * Time.deltaTime;
            }
            else
            {
                yaw = Mathf.Round(yaw / 90f) * 90f;
            }
            yaw = Mathf.Repeat(yaw, 360f);

            Ray ray = cam.ScreenPointToRay(InputCompat.MousePosition);
            var tc = terrain.terrain.GetComponent<TerrainCollider>();
            RaycastHit hit;
            hasHit = tc != null && tc.Raycast(ray, out hit, 3000f);
            if (!hasHit) { ghost.SetActive(false); return; }
            hit = default(RaycastHit);
            tc.Raycast(ray, out hit, 3000f);
            ghost.SetActive(true);

            Vector2 p = new Vector2(hit.point.x, hit.point.z);
            if (snap)
            {
                bool swap = Mathf.Abs(Mathf.Sin(yaw * Mathf.Deg2Rad)) > 0.5f;
                Vector2 fp = swap ? new Vector2(current.footprint.y, current.footprint.x) : current.footprint;
                p = grid.SnapCenter(p, fp);
            }
            ghostCenter = p;

            lastResult = PlacementValidator.Validate(current, ghostCenter, yaw, terrain, grid, bounds);
            float y = lastResult.height > 0f ? lastResult.height : terrain.Height(p.x, p.y);
            ghost.transform.SetPositionAndRotation(new Vector3(p.x, y, p.y), Quaternion.Euler(0f, yaw, 0f));

            Color tint = lastResult.valid ? new Color(0.65f, 1f, 0.65f, 1f) : new Color(1f, 0.4f, 0.4f, 1f);
            mpb.SetColor(BaseColorId, tint);
            mpb.SetColor(ColorId, tint);
            foreach (var r in ghostRenderers) if (r != outline) r.SetPropertyBlock(mpb);
            UpdateOutline(lastResult.valid, y);

            if (InputCompat.LeftClickDown && lastResult.valid) Place();
        }

        void UpdateOutline(bool valid, float y)
        {
            if (outline == null) return;
            float rad = yaw * Mathf.Deg2Rad, c = Mathf.Cos(rad), s = Mathf.Sin(rad);
            float hx = current.footprint.x * 0.5f, hz = current.footprint.y * 0.5f;
            Vector2[] k = { new Vector2(-hx, -hz), new Vector2(hx, -hz), new Vector2(hx, hz), new Vector2(-hx, hz) };
            for (int i = 0; i < 4; i++)
            {
                float wx = ghostCenter.x + k[i].x * c + k[i].y * s;
                float wz = ghostCenter.y - k[i].x * s + k[i].y * c;
                outline.SetPosition(i, new Vector3(wx, terrain.Height(wx, wz) + 0.35f, wz));
            }
            Color col = valid ? new Color(0.3f, 1f, 0.3f, 0.95f) : new Color(1f, 0.25f, 0.2f, 0.95f);
            outline.startColor = col; outline.endColor = col;
        }

        void Place()
        {
            // 1) земляные работы
            if (current.flattenTerrain)
                TerrainFlattener.Apply(terrain.terrain, ghostCenter, current.footprint, yaw, lastResult.height,
                                       current.flattenPadding, groundLayerUnderBuilding, current.clearGrassDetails);

            // 2) здание
            Vector3 pos = new Vector3(ghostCenter.x, lastResult.height, ghostCenter.y);
            GameObject b = Instantiate(current.prefab, pos, Quaternion.Euler(0f, yaw, 0f), buildingsRoot);
            b.name = current.displayName;
            var pb = b.GetComponent<PlacedBuilding>();
            if (pb == null) pb = b.AddComponent<PlacedBuilding>();
            pb.definition = current;
            pb.center = ghostCenter;
            pb.yaw = yaw;
            PlacementValidator.CollectCells(grid, current, ghostCenter, yaw, pb.cells);
            grid.SetOccupied(pb.cells, true);

            // непрерывная постановка: Shift держит режим, иначе выходим
            if (!InputCompat.ShiftHeld) Cancel();
        }

        void OnGUI()
        {
            if (catalog != null)
            {
                GUILayout.BeginArea(new Rect(10, 10, 260, 400));
                GUILayout.Label("Строительство");
                foreach (var d in catalog)
                    if (d != null && GUILayout.Button(d.displayName, GUILayout.Height(28))) StartPlacing(d);
                GUILayout.EndArea();
            }
            if (current != null)
            {
                GUI.color = lastResult.valid ? Color.green : new Color(1f, 0.5f, 0.45f);
                GUI.Label(new Rect(10, Screen.height - 70, 900, 24), lastResult.reason);
                GUI.color = Color.white;
                GUI.Label(new Rect(10, Screen.height - 46, 900, 24),
                          "ЛКМ — поставить   R — повернуть   G — привязка: " + (snap ? "К СЕТКЕ" : "СВОБОДНО") +
                          (snap ? "" : "   Q/E — поворот") + "   Shift — ставить несколько   Esc/ПКМ — отмена");
            }
        }
    }
}
