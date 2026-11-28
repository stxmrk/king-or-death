using System.Collections.Generic;
using UnityEngine;

namespace KingOrDeath
{
    // A deck units walk on over water: a lane in the bridge's own frame (X across, Z along) and the deck height
    // along it, measured from the model by Editor/LevelForge.cs. Level.Height takes the deck where it is above the
    // ground and NavGrid opens the lane, so a bridge placed over a river is a crossing.
    public class Bridge : MonoBehaviour
    {
        public static readonly List<Bridge> All = new List<Bridge>();

        [Tooltip("Half the walkable width (x) and half the length (y), metres.")]
        public Vector2 half = new Vector2(2, 8);

        [Tooltip("Deck height above the bridge's origin, evenly spaced from the -Z end to the +Z end.")]
        public float[] deck = { 0, 0 };

        // the grid may have been built before this bridge woke up (or outlive it): open or close the lane now
        void OnEnable()
        {
            All.Add(this);
            if (NavGrid.I)
                NavGrid.I.Rebuild();
        }

        void OnDisable()
        {
            All.Remove(this);
            if (NavGrid.I)
                NavGrid.I.Rebuild();
        }

        public bool Covers(Vector3 p)
        {
            var l = transform.InverseTransformPoint(p);
            return Mathf.Abs(l.x) <= half.x && Mathf.Abs(l.z) <= half.y;
        }

        public static bool On(Vector3 p) => All.Exists(b => b.Covers(p));

        // World height of the deck at p, when p is on the lane.
        public bool Deck(Vector3 p, out float height)
        {
            height = 0;
            var l = transform.InverseTransformPoint(p);
            if (Mathf.Abs(l.x) > half.x || Mathf.Abs(l.z) > half.y || deck.Length < 2)
                return false;
            float t = (l.z / half.y * .5f + .5f) * (deck.Length - 1);
            int i = Mathf.Min((int)t, deck.Length - 2);
            height = transform.position.y + Mathf.Lerp(deck[i], deck[i + 1], t - i);
            return true;
        }
    }
}
