using System.Linq;
using UnityEngine;

namespace KingOrDeath
{
    // The map of a level scene, edited in the inspector: playable bounds, the terrain under them, water and slope
    // limits, economy rules and the build menu. Scenes without a Level (edit-mode tests) are a flat 128 x 96 m map
    // with a river from NavGrid.River and ground at y = 0.
    [DefaultExecutionOrder(-100)]
    public class Level : MonoBehaviour
    {
        public static Level I { get; private set; }
        public static readonly Rect Legacy = new Rect(-64, -48, 128, 96);

        [Tooltip("Playable area in world X/Z. Navigation, camera and minimap cover exactly this.")]
        public Rect bounds = new Rect(-128, -128, 256, 256);
        public Terrain terrain;

        [Tooltip("Terrain below this height is water.")]
        public float waterLevel;

        [Tooltip("Water shallower than this can be waded (fords).")]
        public float fordDepth = .6f;

        [Tooltip("Steeper ground blocks movement and building, in degrees.")]
        public float maxSlope = 34;

        [Tooltip("Every store of a faction pays into its main store, like a town stockpile.")]
        public bool sharedStock = true;

        [Tooltip("What the build menu offers, in order.")]
        public BuildingDef[] buildings;

        [Tooltip("Camera start and the Home key.")]
        public Vector3 cameraHome;

        void Awake()
        {
            I = this;
            if (!terrain)
                terrain = Terrain.activeTerrain;
            // walls and gates join every level's build menu without editing its scene
            var forts = Resources.LoadAll<BuildingDef>("Fortifications");
            if (buildings != null && buildings.Length > 0)
                buildings = buildings.Concat(forts.Where(f => !buildings.Contains(f)).OrderBy(f => f.gate)).ToArray();
        }

        void OnDestroy()
        {
            if (I == this)
                I = null;
        }

        public static Rect Bounds => I ? I.bounds : Legacy;

        // Ground height under a point: the terrain's (0 without a level), or a bridge deck above it.
        public static float Height(Vector3 p)
        {
            float h = I && I.terrain ? I.terrain.SampleHeight(p) + I.terrain.transform.position.y : 0;
            foreach (var b in Bridge.All)
                if (b.Deck(p, out var deck) && deck > h)
                    h = deck;
            return h;
        }

        public static Vector3 Ground(Vector3 p) => new Vector3(p.x, Height(p), p.z);

        public bool Water(Vector3 p) => terrain && Height(p) < waterLevel - fordDepth;

        public bool Steep(Vector3 p)
        {
            if (!terrain)
                return false;
            var local = p - terrain.transform.position;
            var size = terrain.terrainData.size;
            return terrain.terrainData.GetSteepness(local.x / size.x, local.z / size.z) > maxSlope;
        }

        // Clicked ground point under the cursor: the terrain where there is one, else the y = 0 plane.
        public static bool Pick(Ray ray, out Vector3 point)
        {
            if (I && I.terrain && I.terrain.GetComponent<TerrainCollider>().Raycast(ray, out var hit, 5000))
            {
                point = hit.point;
                return true;
            }
            if (new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float enter))
            {
                point = ray.GetPoint(enter);
                return true;
            }
            point = default;
            return false;
        }
    }
}
