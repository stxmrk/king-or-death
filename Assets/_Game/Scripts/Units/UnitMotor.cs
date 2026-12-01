using System.Collections.Generic;
using UnityEngine;

namespace KingOrDeath
{
    public class UnitMotor : MonoBehaviour
    {
        public float speed = 5;
        public float radius = .6f;
        static readonly List<UnitMotor> All = new List<UnitMotor>();
        public bool Arrived => path == null || index >= path.Count;
        public bool blocked;
        public Vector3 destination;

        // The last path stops short of the destination (behind a wall or water): it was the nearest reachable spot.
        public bool Short { get; private set; }
        Unit unit;
        Faction Side => unit ? unit.faction : Faction.Neutral;
        List<Vector3> path;
        int index,
            revision;
        float retry;

        public bool Go(Vector3 point)
        {
            destination = point;
            path = Smooth(NavGrid.I.Path(transform.position, point, Side, true));
            var end = path != null ? path[path.Count - 1] - point : Vector3.zero;
            end.y = 0;
            Short = end.magnitude > NavGrid.Cell * 1.5f;
            // the first point is the centre of the cell the unit stands in; walking back to it on every re-path
            // makes chasers stall, so start at the next one when it is in plain sight
            index = path != null && path.Count > 1 && NavGrid.I.Clear(transform.position, path[1], Side) ? 1 : 0;
            revision = NavGrid.I.revision;
            blocked = path == null;
            retry = Time.time + 2;
            return !blocked;
        }

        // Drops grid points the unit can walk past in a straight line (looking up to 12 cells ahead), so it does
        // not zigzag across open ground.
        List<Vector3> Smooth(List<Vector3> raw)
        {
            if (raw == null || raw.Count < 3)
                return raw;
            var result = new List<Vector3> { raw[0] };
            int i = 0;
            while (i < raw.Count - 1)
            {
                int far = i + 1;
                for (int j = Mathf.Min(raw.Count - 1, i + 12); j > i + 1; j--)
                    if (NavGrid.I.Clear(raw[i], raw[j], Side))
                    {
                        far = j;
                        break;
                    }
                result.Add(raw[far]);
                i = far;
            }
            return result;
        }

        public void Stop()
        {
            path = null;
            blocked = false;
        }

        void Awake()
        {
            unit = GetComponent<Unit>();
            if (unit && unit.kind == UnitKind.Wagon)
                radius = 1.4f;
        }

        void OnEnable() => All.Add(this);

        void OnDisable() => All.Remove(this);

        // Soft separation so units stop stacking; only ever moves onto walkable cells.
        // shortcut: O(n^2) over all motors, fine for ~300 units; switch to a spatial hash beyond that.
        void Separate()
        {
            var push = Vector3.zero;
            int me = All.IndexOf(this);
            for (int i = 0; i < All.Count; i++)
            {
                var other = All[i];
                if (i == me)
                    continue;
                var d = transform.position - other.transform.position;
                d.y = 0;
                float min = radius + other.radius,
                    sq = d.sqrMagnitude;
                if (sq >= min * min)
                    continue;
                float dist = Mathf.Sqrt(sq);
                var dir =
                    dist > 1e-4f
                        ? d / dist
                        // Exact overlap: split by list order so the pair moves apart, not together.
                        : (me < i ? Vector3.right : Vector3.left);
                push += dir * (min - dist);
            }
            if (push == Vector3.zero)
                return;
            var next =
                transform.position
                + Vector3.ClampMagnitude(push * .5f, speed * .5f * Time.deltaTime);
            if (NavGrid.I.Walkable(next, Side))
                transform.position = Level.Ground(next);
        }

        void Update()
        {
            Separate();
            if (blocked)
            {
                if (Time.time >= retry)
                    Go(destination);
                return;
            }
            if (Arrived)
                return;
            if (revision != NavGrid.I.revision)
            {
                Go(destination);
                return;
            }
            var delta = path[index] - transform.position;
            delta.y = 0;
            if (delta.magnitude < .15f)
            {
                index++;
                return;
            }
            var next = transform.position + delta.normalized * Mathf.Min(speed * Time.deltaTime, delta.magnitude);
            next.y = Level.Height(next);
            transform.position = next;
            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                Quaternion.LookRotation(delta),
                Time.deltaTime * 10
            );
        }
    }
}
