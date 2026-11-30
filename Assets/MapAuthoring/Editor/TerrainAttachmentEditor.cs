using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KingOrDeath.Mapping.Editor {
    [InitializeOnLoad]
    public static class TerrainAttachmentEditor {
        static bool applying;
        static TerrainAttachmentEditor() {
            TerrainCallbacks.heightmapChanged += Changed;
            Undo.undoRedoPerformed += RefreshAfterUndo;
        }
        public static TerrainAttachment[] Prepare(Terrain terrain, bool record = true) {
            if (!MapFiles.Editable(terrain)) return new TerrainAttachment[0];
            var roots = new HashSet<GameObject>();
            foreach (var root in terrain.gameObject.scene.GetRootGameObjects()) {
                foreach (var building in root.GetComponentsInChildren<Building>(true)) roots.Add(building.gameObject);
                foreach (var placed in root.GetComponentsInChildren<MapPlacedObject>(true)) roots.Add(placed.gameObject);
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true)) {
                    var go = PrefabUtility.GetOutermostPrefabInstanceRoot(renderer.gameObject);
                    if (go) roots.Add(go);
                }
            }
            foreach (var go in roots.ToArray()) {
                if (go.GetComponentInParent<Bridge>() || go.GetComponentInChildren<Bridge>() || go.GetComponentInParent<Terrain>() || go.name.ToLowerInvariant().Contains("water") || go.name.ToLowerInvariant().Contains("bridge")) continue;
                if (roots.Any(parent => parent != go && go.transform.IsChildOf(parent.transform))) continue;
                if (go.GetComponent<TerrainAttachment>()) continue;
                var a = record ? Undo.AddComponent<TerrainAttachment>(go) : go.AddComponent<TerrainAttachment>();
                a.terrain = terrain;
                var building = go.GetComponent<Building>();
                a.foundation = building;
                a.footprint = building ? building.footprint : Vector2.zero;
                float baseline = TerrainAttachment.Support(terrain, go.transform.position, go.transform.rotation, Vector2.zero, false);
                // Existing buried buildings are repaired, not bound with their erroneous underground offset.
                a.offset = building ? 0 : Mathf.Clamp(go.transform.position.y - baseline, -.3f, .5f);
                EditorUtility.SetDirty(a);
            }
            var all = terrain.gameObject.scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<TerrainAttachment>(true)).Where(a => a.terrain == terrain).ToArray();
            return all;
        }
        public static void Snap(Terrain terrain, bool record = true) {
            if (applying || !MapFiles.Editable(terrain)) return;
            applying = true;
            try {
                foreach (var a in Prepare(terrain, record)) {
                    var next = a.GroundedPosition();
                    if ((next - a.transform.position).sqrMagnitude < .000001f) continue;
                    if (record) Undo.RecordObject(a.transform, "Follow terrain");
                    a.transform.position = next;
                    EditorUtility.SetDirty(a.transform);
                }
                EditorSceneManager.MarkSceneDirty(terrain.gameObject.scene);
            } finally { applying = false; }
        }
        static void Changed(Terrain terrain, RectInt area, bool synced) {
            if (Application.isPlaying || Undo.isProcessing || applying || !MapFiles.Editable(terrain)) return;
            // Built-in GPU terrain tools may notify before CPU heights are ready.
            if (!synced) { applying=true;try {terrain.terrainData.SyncHeightmap();}finally{applying=false;} }
            Snap(terrain);
        }
        static void RefreshAfterUndo() {
            // Terrain and root transforms participate in the same Undo group. Do not create a second operation.
            SceneView.RepaintAll();
        }
        [MenuItem("KING OR DEATH/Map Studio/Attach objects to current terrain")]
        public static void RepairCurrent() {
            var terrain = Object.FindAnyObjectByType<Terrain>();
            Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Attach map objects to terrain"); Snap(terrain); Undo.CollapseUndoOperations(group);
        }
    }
}
