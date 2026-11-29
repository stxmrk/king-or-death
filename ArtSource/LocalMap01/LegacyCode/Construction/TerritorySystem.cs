using UnityEngine;
namespace KingOrDeath {
    public class TerritorySystem:MonoBehaviour {
        public static ResourceStore At(Vector3 position,float margin=0){
            ResourceStore best=null;float distance=float.MaxValue;
            foreach(var store in FindObjectsByType<ResourceStore>()){
                float d=Vector2.Distance(new Vector2(position.x,position.z),new Vector2(store.transform.position.x,store.transform.position.z));
                if(store.owner==Faction.Player&&d+margin<=store.radius&&d<distance){best=store;distance=d;}
            }return best;
        }
        public static bool Valid(Vector3 p,out ResourceStore store,out string reason)=>Valid(p,0,out store,out reason,out _);
        public static bool Valid(Vector3 p,float yaw,out ResourceStore store,out string reason,out float baseHeight){
            var size=new Vector2(7.4f,9);store=At(p,size.magnitude*.5f);baseHeight=TerrainWorld.Height(p);reason=Loc.T("pl.outside");if(!store)return false;
            if(!TerrainWorld.BuildSurface(p,size,yaw,out baseHeight,out reason))return false;
            // An oriented physics footprint prevents overlap, without square-cell occupancy.
            var center=new Vector3(p.x,baseHeight+2.7f,p.z);
            foreach(var hit in Physics.OverlapBox(center,new Vector3(3.7f,2.65f,4.5f),Quaternion.Euler(0,yaw,0),~0,QueryTriggerInteraction.Ignore)){
                if(hit is TerrainCollider || hit.GetComponentInParent<Unit>())continue;
                if(hit.GetComponentInParent<Building>()||hit.GetComponentInParent<ResourceNode>()||hit.GetComponentInParent<ResourceStore>()||hit.GetComponentInParent<LandscapeObstacle>()) {reason="Место занято объектом";return false;}
            }
            reason=Loc.F("pl.cost",Loc.Name(store.title));if(store.wood<50||store.stone<20)return false;
            reason=Loc.F("pl.from",Loc.Name(store.title));return true;
        }
    }
}
