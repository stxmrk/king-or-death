using UnityEngine;

namespace KingOrDeath.Mapping {
    // An authored root follows the ground; children retain their model/pivot offsets.
    // Bridges and water are deliberately not terrain attachments.
    public sealed class TerrainAttachment : MonoBehaviour {
        public Terrain terrain;
        public Vector2 footprint;
        public float offset;
        public bool foundation;

        public static float Support(Terrain ground, Vector3 p, Quaternion rotation, Vector2 size, bool highest) {
            if (!ground || !ground.terrainData) return p.y;
            if (!highest) return ground.SampleHeight(p) + ground.transform.position.y;
            float h = float.MinValue;
            int nx = Mathf.Clamp(Mathf.CeilToInt(size.x), 2, 64), nz = Mathf.Clamp(Mathf.CeilToInt(size.y), 2, 64);
            for (int z = 0; z <= nz; z++) for (int x = 0; x <= nx; x++) {
                var q = p + rotation * new Vector3((x / (float)nx - .5f) * size.x, 0, (z / (float)nz - .5f) * size.y);
                h = Mathf.Max(h, ground.SampleHeight(q) + ground.transform.position.y);
            }
            return h;
        }
        public Vector3 GroundedPosition() {
            var p = transform.position;
            p.y = Support(terrain, p, transform.rotation, new Vector2(footprint.x * Mathf.Abs(transform.lossyScale.x), footprint.y * Mathf.Abs(transform.lossyScale.z)), foundation) + offset;
            return p;
        }
        public void Snap() { if (terrain) transform.position = GroundedPosition(); }
    }
}
