using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace KingOrDeath.Mapping {
    // Selection: click, Shift+click to add or remove, drag a box over empty ground, Ctrl+A for everything. The group
    // moves (drag or G), turns round its centre (Q/E), copies (Ctrl+D, or Ctrl+C then Ctrl+V at the cursor) and goes
    // (Del) as one undo step each. Starting castles move and turn but are never copied.
    public sealed partial class RuntimeMapEditor {
        readonly List<RuntimeMapObject> selected = new List<RuntimeMapObject>();
        readonly Dictionary<RuntimeMapObject, Vector3> origins = new Dictionary<RuntimeMapObject, Vector3>();
        readonly HashSet<RuntimeMapObject> moveSet = new HashSet<RuntimeMapObject>();
        static readonly List<MapObjectData> clipboard = new List<MapObjectData>();
        Vector3 moveAnchor;
        bool boxing;
        Vector2 boxFrom;

        // the last one picked: the panel's card
        RuntimeMapObject selection => selected.Count > 0 ? selected[selected.Count - 1] : null;
        public IReadOnlyList<RuntimeMapObject> Selected => selected;
        public bool Boxing => boxing;
        public Vector2 BoxFrom => boxFrom;

        void Choose(RuntimeMapObject o, bool add) {
            if (!add) selected.Clear();
            if (!o) return;
            if (add && selected.Contains(o)) selected.Remove(o);
            else if (!selected.Contains(o)) selected.Add(o);
        }

        public void ClearSelection() {
            CancelMove();
            selected.Clear();
            Refresh();
        }

        public void SelectAll() {
            SetTool(EditorTool.Select);
            selected.Clear();
            selected.AddRange(placed.Where(o => o));
            Toast(T("ed.n.selected", selected.Count));
            Refresh();
        }

        // Everything of the same kind as the selection (all pines, all raiders...).
        public void SelectSame() {
            var kinds = new HashSet<string>(selected.Select(o => o.data.assetId));
            selected.Clear();
            selected.AddRange(placed.Where(o => o && kinds.Contains(o.data.assetId)));
            Toast(T("ed.n.selected", selected.Count));
            Refresh();
        }

        Vector3 SelectionCentre() {
            if (selected.Count == 0) return focus;
            var sum = Vector3.zero;
            foreach (var o in selected) sum += o.transform.position;
            return sum / selected.Count;
        }

        // Box select: every object whose centre falls in the screen rectangle.
        void FinishBox(Vector2 to, bool add) {
            boxing = false;
            var rect = Rect.MinMaxRect(Mathf.Min(boxFrom.x, to.x), Mathf.Min(boxFrom.y, to.y), Mathf.Max(boxFrom.x, to.x), Mathf.Max(boxFrom.y, to.y));
            if (rect.width < 4 && rect.height < 4) return;
            if (!add) selected.Clear();
            foreach (var o in placed) {
                if (!o || selected.Contains(o)) continue;
                var s = view.WorldToScreenPoint(o.transform.position);
                if (s.z > 0 && rect.Contains(new Vector2(s.x, s.y))) selected.Add(o);
            }
            if (selected.Count > 0) Toast(T("ed.n.selected", selected.Count));
            Refresh();
        }

        void BeginMove(Vector3 anchor) {
            origins.Clear();
            foreach (var o in selected) origins[o] = o.transform.position;
            moveAnchor = anchor;
        }

        public void StartMove() {
            if (selected.Count == 0) return;
            BeginMove(hasHit ? hit : SelectionCentre());
            moving = true;
            Toast(T("ed.n.move"));
        }

        void FollowMove(Vector3 to) {
            var delta = to - moveAnchor;
            delta.y = 0;
            foreach (var kv in origins) {
                if (!kv.Key) continue;
                kv.Key.transform.position = kv.Value + delta;
                kv.Key.attachment.Snap();
            }
        }

        void CancelMove() {
            foreach (var kv in origins)
                if (kv.Key) {
                    kv.Key.transform.position = kv.Value;
                    kv.Key.attachment.Snap();
                }
            origins.Clear();
            moving = dragging = false;
        }

        bool Moved => origins.Any(kv => kv.Key && (kv.Key.transform.position - kv.Value).sqrMagnitude > .01f);

        // Each moved object must fit among the objects that stay; the group keeps its own spacing.
        void CommitMove() {
            var targets = origins.Where(kv => kv.Key).ToDictionary(kv => kv.Key, kv => kv.Key.transform.position);
            foreach (var kv in origins)
                if (kv.Key) kv.Key.transform.position = kv.Value;
            moveSet.Clear();
            moveSet.UnionWith(targets.Keys);
            string reason = null;
            foreach (var kv in targets) {
                var o = kv.Key;
                if (!Placement(kv.Value, catalog.Find(o.data.assetId), o.transform.eulerAngles.y, o.transform.localScale.x, o, o.data.castleSlot, o.data.occupant, out var why)) {
                    reason = why;
                    break;
                }
            }
            moveSet.Clear();
            if (reason != null) {
                foreach (var o in targets.Keys) o.attachment.Snap();
                origins.Clear();
                moving = dragging = false;
                Toast(reason, true);
                return;
            }
            Remember();
            foreach (var kv in targets) {
                kv.Key.transform.position = kv.Value;
                kv.Key.attachment.Snap();
            }
            origins.Clear();
            moving = dragging = false;
            MarkMinimap();
            Toast(T("ed.n.moved"));
            Refresh();
        }

        public void RotateSelection(float degrees) {
            if (selected.Count == 0) return;
            var centre = SelectionCentre();
            var turn = Quaternion.Euler(0, degrees, 0);
            // a turning group must stay on the map
            foreach (var o in selected) {
                var p = centre + turn * (o.transform.position - centre);
                if (selected.Count > 1 && (p.x < 0 || p.z < 0 || p.x > document.size.x || p.z > document.size.z)) {
                    Toast(T("ed.r.edge"), true);
                    return;
                }
            }
            Remember();
            foreach (var o in selected) {
                if (selected.Count > 1) o.transform.position = centre + turn * (o.transform.position - centre);
                o.transform.rotation = Quaternion.Euler(0, o.transform.eulerAngles.y + degrees, 0);
                o.attachment.Snap();
            }
            MarkMinimap();
            Refresh();
        }

        public void ScaleSelection(float value) {
            foreach (var o in selected) {
                if (o.data.castleSlot >= 0) continue;
                o.transform.localScale = Vector3.one * Mathf.Clamp(value, .2f, 3);
                o.attachment.Snap();
            }
            dirty = true;
        }

        public void DeleteSelection() {
            if (selected.Count == 0) return;
            Remember();
            int n = selected.Count;
            foreach (var o in selected.ToArray()) Remove(o);
            selected.Clear();
            Toast(T("ed.n.deletedn", n));
            Refresh();
        }

        // Copies of the selection (castles left out) at offset, selected afterwards.
        List<RuntimeMapObject> Clone(IEnumerable<MapObjectData> source, Vector3 offset) {
            var made = new List<RuntimeMapObject>();
            foreach (var d in source) {
                if (d.castleSlot >= 0) continue;
                var copy = JsonUtility.FromJson<MapObjectData>(JsonUtility.ToJson(d));
                copy.instanceId = Guid.NewGuid().ToString("N");
                copy.position += offset;
                if (copy.position.x < 0 || copy.position.z < 0 || copy.position.x > document.size.x || copy.position.z > document.size.z) continue;
                made.Add(Spawn(copy));
            }
            return made;
        }

        static MapObjectData Snapshot(RuntimeMapObject o) {
            var d = JsonUtility.FromJson<MapObjectData>(JsonUtility.ToJson(o.data));
            d.position = o.transform.position;
            d.yaw = o.transform.eulerAngles.y;
            d.scale = o.transform.localScale.x;
            return d;
        }

        public void DuplicateSelection() {
            var source = selected.Where(o => o.data.castleSlot < 0).Select(Snapshot).ToList();
            if (source.Count == 0) {
                Toast(T("ed.r.castlecopy"), true);
                return;
            }
            Remember();
            selected.Clear();
            selected.AddRange(Clone(source, Vector3.zero));
            StartMove();
            Refresh();
        }

        public void CopySelection() {
            var source = selected.Where(o => o.data.castleSlot < 0).ToList();
            if (source.Count == 0) return;
            var centre = SelectionCentre();
            clipboard.Clear();
            foreach (var o in source) {
                var d = Snapshot(o);
                d.position -= centre;
                clipboard.Add(d);
            }
            Toast(T("ed.n.copied", clipboard.Count));
        }

        public void Paste() {
            if (clipboard.Count == 0 || !hasHit) return;
            Remember();
            SetTool(EditorTool.Select);
            selected.Clear();
            selected.AddRange(Clone(clipboard, new Vector3(hit.x, 0, hit.z)));
            Toast(T("ed.n.pasted", selected.Count));
            Refresh();
        }
    }
}
