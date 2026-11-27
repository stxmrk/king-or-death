using UnityEngine;

namespace KingOrDeath
{
    public class ResourceNode : MonoBehaviour
    {
        public ResourceKind resource = ResourceKind.Wood;
        public int remaining = 800;

        [Tooltip("Radius of the deposit: workers gather from this far out plus 2 m.")]
        public float reach = 1;

        // A stand-in for a terrain tree (Forest): it fells the tree and disappears when empty.
        public bool tree;

        public int Harvest(int requested)
        {
            int n = Mathf.Min(remaining, requested);
            remaining -= n;
            if (remaining <= 0 && tree)
            {
                if (Forest.I)
                    Forest.I.Fell(transform.position);
                Destroy(gameObject);
            }
            return n;
        }

        // Another source of the same resource near p (a tree, a deposit), for a worker whose source ran out.
        public static ResourceNode Near(Vector3 p, ResourceKind kind, float radius, ResourceNode except = null)
        {
            ResourceNode best = null;
            float d = radius;
            foreach (var n in FindObjectsByType<ResourceNode>())
            {
                if (n == except || n.resource != kind || n.remaining <= 0)
                    continue;
                float dist = Vector3.Distance(n.transform.position, p);
                if (dist < d)
                {
                    d = dist;
                    best = n;
                }
            }
            if (kind == ResourceKind.Wood && Forest.I && Forest.I.Nearest(p, d, out _))
            {
                var stand = Forest.I.Stand(p, d);
                if (stand && stand != except)
                    return stand;
            }
            return best;
        }
    }
}
