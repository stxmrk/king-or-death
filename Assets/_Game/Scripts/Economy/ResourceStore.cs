using UnityEngine;

namespace KingOrDeath
{
    public class ResourceStore : MonoBehaviour
    {
        public string title;
        public Faction owner = Faction.Player;
        public int wood,
            stone,
            food;
        public float radius;
        public float dockingDistance = 5;

        [Tooltip("An outpost's store keeps its own stock even where the town shares one: goods reach the town by caravan.")]
        public bool remote;

        [Tooltip("Takes only the accepted resource (a lumber camp, a quarry).")]
        public bool onlyOne;
        public ResourceKind accepts;
        public Vector3 Dock => Level.Ground(transform.position + Vector3.back * dockingDistance);

        public bool Accepts(ResourceKind k) => !onlyOne || k == accepts;

        // The faction's town stock: the keep for the player, otherwise its first working store.
        public static ResourceStore Main(Faction f)
        {
            var g = GameSession.I;
            if (g && g.keep && g.keep.owner == f && g.keep.isActiveAndEnabled)
                return g.keep;
            foreach (var s in FindObjectsByType<ResourceStore>())
                if (s.owner == f && s.isActiveAndEnabled && !s.onlyOne && !s.remote)
                    return s;
            return null;
        }

        // Where goods put here really go: on levels with a shared stock, the town stock; else this store.
        public ResourceStore Pool
        {
            get
            {
                if (!Level.I || !Level.I.sharedStock || remote)
                    return this;
                var main = Main(owner);
                return main ? main : this;
            }
        }

        public int Amount(ResourceKind k)
        {
            var pool = Pool;
            if (pool != this)
                return pool.Amount(k);
            return k == ResourceKind.Wood ? wood
                : k == ResourceKind.Stone ? stone
                : food;
        }

        public void Add(ResourceKind k, int amount)
        {
            var pool = Pool;
            if (pool != this)
            {
                pool.Add(k, amount);
                return;
            }
            amount = Mathf.Max(0, amount);
            if (k == ResourceKind.Wood)
                wood += amount;
            else if (k == ResourceKind.Stone)
                stone += amount;
            else
                food += amount;
        }

        public int Take(ResourceKind k, int desired)
        {
            var pool = Pool;
            if (pool != this)
                return pool.Take(k, desired);
            int n = Mathf.Min(Amount(k), Mathf.Max(0, desired));
            if (k == ResourceKind.Wood)
                wood -= n;
            else if (k == ResourceKind.Stone)
                stone -= n;
            else
                food -= n;
            return n;
        }

        public bool Spend(int w, int s, int f = 0)
        {
            var pool = Pool;
            if (pool != this)
                return pool.Spend(w, s, f);
            if (wood < w || stone < s || food < f)
                return false;
            wood -= w;
            stone -= s;
            food -= f;
            return true;
        }

        // Closest working store of the faction that takes this resource (any resource when none is given).
        public static ResourceStore NearestOwned(Vector3 p, Faction f, ResourceKind? resource = null)
        {
            ResourceStore best = null;
            float d = float.MaxValue;
            foreach (var s in FindObjectsByType<ResourceStore>())
            {
                float n = Vector3.Distance(p, s.Dock);
                if (s.owner == f && s.isActiveAndEnabled && (resource == null || s.Accepts(resource.Value)) && n < d)
                {
                    d = n;
                    best = s;
                }
            }
            return best;
        }
    }
}
