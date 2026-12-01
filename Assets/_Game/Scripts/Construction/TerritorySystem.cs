using UnityEngine;

namespace KingOrDeath
{
    public class TerritorySystem : MonoBehaviour
    {
        public static ResourceStore At(Vector3 position, float margin = 0, Faction owner = Faction.Player)
        {
            ResourceStore best = null;
            float d = float.MaxValue;
            foreach (var s in FindObjectsByType<ResourceStore>())
            {
                float dist = Vector3.Distance(s.transform.position, position);
                if (s.owner == owner && s.isActiveAndEnabled && dist + margin <= s.radius && dist < d)
                {
                    best = s;
                    d = dist;
                }
            }
            return best;
        }

        public static bool Valid(Vector3 p, out ResourceStore store, out string reason) => Valid(p, null, out store, out reason);

        // Can def go at p: inside the owner's territory, on dry, even, open ground clear of buildings and deposits, and
        // affordable. Without a def it is the tutorial's 6 x 6 house for 50 wood and 20 stone.
        public static bool Valid(Vector3 p, BuildingDef def, out ResourceStore store, out string reason, Faction owner = Faction.Player)
        {
            var size = def ? def.footprint : new Vector2(6, 6);
            store = At(p, 4, owner);
            reason = Loc.T("pl.outside");
            if (!store)
                return false;
            reason = Loc.T("pl.blocked");
            if (!Level.I && (Mathf.Abs(p.z + 5) < 5 || Mathf.Abs(p.x) > 59 || Mathf.Abs(p.z) > 43))
                return false; // the tutorial's road and map edge
            float low = float.MaxValue,
                high = float.MinValue;
            for (float x = -size.x / 2; x <= size.x / 2 + .01f; x += 2)
            for (float z = -size.y / 2; z <= size.y / 2 + .01f; z += 2)
            {
                var q = p + new Vector3(x, 0, z);
                if (!NavGrid.I.Walkable(q) || Bridge.On(q))
                    return false;
                float h = Level.Height(q);
                low = Mathf.Min(low, h);
                high = Mathf.Max(high, h);
            }
            if (high - low > 2.5f)
                return false; // too uneven to set a building on
            foreach (var b in FindObjectsByType<Building>())
            {
                // fortifications stand flush against each other; anything else keeps a metre of room
                float gap = def && def.fortification && b.def && b.def.fortification ? -.01f : 1;
                if (
                    Mathf.Abs(p.x - b.transform.position.x) < (b.footprint.x + size.x) / 2 + gap
                    && Mathf.Abs(p.z - b.transform.position.z) < (b.footprint.y + size.y) / 2 + gap
                )
                    return false;
            }
            foreach (var n in FindObjectsByType<ResourceNode>())
                if (!n.tree && Vector3.Distance(p, n.transform.position) < Mathf.Max(size.x, size.y) / 2 + n.reach)
                    return false;
            int wood = def ? def.wood : 50,
                stone = def ? def.stone : 20,
                food = def ? def.food : 0;
            reason = Loc.F("pl.cost", Loc.Name(store.title));
            if (store.Amount(ResourceKind.Wood) < wood || store.Amount(ResourceKind.Stone) < stone || store.Amount(ResourceKind.Food) < food)
                return false;
            reason = Level.I && Level.I.sharedStock && !store.remote ? Loc.T("pl.town") : Loc.F("pl.from", Loc.Name(store.title));
            return true;
        }
    }
}
