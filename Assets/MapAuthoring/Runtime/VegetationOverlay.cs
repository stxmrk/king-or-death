using UnityEngine;
using UnityEngine.SceneManagement;
namespace KingOrDeath.Mapping {
    public sealed class VegetationOverlay:MonoBehaviour {
        readonly Vector4[] push=new Vector4[8];readonly float[] distances=new float[8];Camera view;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register(){Shader.SetGlobalFloat("_KODWindPreview",0);SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;}
        static void Loaded(Scene scene,LoadSceneMode mode){
            if(scene.name=="MainMenu")return;var catalog=Resources.Load<VegetationCatalog>("VegetationOverlay");if(!catalog)return;
            var root=new GameObject("Animated vegetation");SceneManager.MoveGameObjectToScene(root,scene);
            foreach(var entry in catalog.placements)if(entry.scene==scene.name&&entry.prefab){var go=Instantiate(entry.prefab,entry.position,Quaternion.Euler(0,entry.yaw,0),root.transform);go.transform.localScale=Vector3.one*entry.scale;}
            root.AddComponent<VegetationOverlay>();
        }
        void LateUpdate(){
            if(!view)view=Camera.main;var center=view?view.transform.position:Vector3.zero;int count=0;
            foreach(var unit in Unit.All){if(!unit||!unit.isActiveAndEnabled||unit.health<=0)continue;float d=(unit.transform.position-center).sqrMagnitude;int slot;
                if(count<8)slot=count++;else {slot=0;for(int j=1;j<8;j++)if(distances[j]>distances[slot])slot=j;if(d>=distances[slot])continue;}
                var p=unit.transform.position;push[slot]=new Vector4(p.x,p.y,p.z,unit.kind==UnitKind.Wolf?1.3f:1.6f);distances[slot]=d;
            }
            Shader.SetGlobalVectorArray("_VegPush",push);Shader.SetGlobalFloat("_VegPushCount",count);
        }
        void OnDisable(){Shader.SetGlobalFloat("_VegPushCount",0);}
    }
}
