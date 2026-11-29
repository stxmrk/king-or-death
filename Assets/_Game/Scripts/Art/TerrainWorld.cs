using UnityEngine;
using StrategyEnv;
namespace KingOrDeath {
    [DefaultExecutionOrder(-1000)]
    public class TerrainWorld:MonoBehaviour {
        public TerrainQuery query;
        public Vector3 home=new Vector3(204.8f,0,256);
        public float maxBuildSlope=7, maxBuildRelief=.45f;
        public Transform bridge;public Vector2 bridgeSize;
        static TerrainWorld current;
        public static TerrainWorld Current {get {if(!current)current=FindAnyObjectByType<TerrainWorld>();return current;}}
        void Awake(){current=this;query.Init();}
        void OnDestroy(){if(current==this)current=null;}
        public static Rect Bounds=>Current?new Rect(Current.query.Origin.x,Current.query.Origin.z,Current.query.Size.x,Current.query.Size.z):new Rect(-64,-48,128,96);
        public static float Height(Vector3 p)=>Current?Current.query.Height(p.x,p.z):0;
        public static bool OnBridge(Vector3 p){var map=Current;if(!map||!map.bridge)return false;var local=map.bridge.InverseTransformPoint(p);return Mathf.Abs(local.x)<=map.bridgeSize.x*.5f&&Mathf.Abs(local.z)<=map.bridgeSize.y*.5f;}
        public static Vector3 Ground(Vector3 p){p.y=OnBridge(p)?Current.bridge.position.y+.15f:Height(p);return p;}
        public static bool Wet(Vector3 p)=>Current&&Current.query.IsWater(p.x,p.z);
        public static bool CanWalk(Vector3 p)=>!Current||OnBridge(p)||(!Wet(p)&&Current.query.Slope(p.x,p.z)<35);
        public static bool Raycast(Ray ray,out Vector3 p){
            if(Current){var collider=Current.query.terrain.GetComponent<TerrainCollider>();if(collider.Raycast(ray,out var hit,3000)){p=hit.point;return true;}p=default;return false;}
            if(new Plane(Vector3.up,Vector3.zero).Raycast(ray,out float t)){p=ray.GetPoint(t);return true;}p=default;return false;
        }
        // Dense footprint sampling, independent of navigation cells. Never edits terrain heights.
        public static bool BuildSurface(Vector3 p,Vector2 footprint,float yaw,out float baseHeight,out string reason){
            baseHeight=Height(p);reason="";var map=Current;if(!map)return true;
            var turn=Quaternion.Euler(0,yaw,0);float low=float.PositiveInfinity,high=float.NegativeInfinity;
            int nx=Mathf.CeilToInt(footprint.x/.75f),nz=Mathf.CeilToInt(footprint.y/.75f);
            for(int x=0;x<=nx;x++)for(int z=0;z<=nz;z++){
                var sample=p+turn*new Vector3(Mathf.Lerp(-footprint.x*.5f,footprint.x*.5f,(float)x/nx),0,Mathf.Lerp(-footprint.y*.5f,footprint.y*.5f,(float)z/nz));
                if(!Bounds.Contains(new Vector2(sample.x,sample.z))){reason="За пределами карты";return false;}
                if(Wet(sample)){reason="Нельзя строить в воде";return false;}
                if(map.query.Slope(sample.x,sample.z)>map.maxBuildSlope){reason="Слишком крутой склон (максимум 7°)";return false;}
                float h=Height(sample);low=Mathf.Min(low,h);high=Mathf.Max(high,h);
            }
            if(high-low>map.maxBuildRelief){reason=$"Неровное основание: перепад {high-low:F2} м (максимум {map.maxBuildRelief:F2} м)";return false;}
            baseHeight=(low+high)*.5f;return true;
        }
    }
}
