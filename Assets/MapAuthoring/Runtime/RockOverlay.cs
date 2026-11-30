using UnityEngine;
using UnityEngine.SceneManagement;
namespace KingOrDeath.Mapping {
    // An additive scenery layer: source scenes and their game systems remain untouched.
    [DefaultExecutionOrder(-90)]
    public sealed class RockOverlay:MonoBehaviour {
        RockObstacle[] obstacles;int appliedRevision=-1;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;}
        static void Loaded(Scene scene,LoadSceneMode mode){
            if(scene.name=="MainMenu")return;
            var catalog=Resources.Load<RockOverlayCatalog>("RockForgeOverlay");
            var root=new GameObject("Rock Forge scenery");SceneManager.MoveGameObjectToScene(root,scene);
            if(catalog)foreach(var entry in catalog.placements){
                if(entry.scene!=scene.name||!entry.prefab)continue;
                var rock=Instantiate(entry.prefab,entry.position,Quaternion.Euler(0,entry.yaw,0),root.transform);
                rock.name=entry.prefab.name+"_"+Mathf.RoundToInt(entry.position.x*10)+"_"+Mathf.RoundToInt(entry.position.z*10);
                rock.transform.localScale=Vector3.one*entry.scale;
            }
            root.AddComponent<RockOverlay>();
        }
        void Start(){obstacles=FindObjectsByType<RockObstacle>();Apply();}
        void Update(){if(NavGrid.I&&appliedRevision!=NavGrid.I.revision)Apply();}
        void Apply(){
            var nav=NavGrid.I;if(!nav||obstacles==null)return;
            foreach(var rock in obstacles)if(rock&&rock.isActiveAndEnabled){
                var scale=rock.transform.lossyScale;nav.Block(rock.transform.position,Vector2.Scale(rock.footprint,new Vector2(scale.x,scale.z)),rock.transform.eulerAngles.y);
            }
            // Paths see a new revision when scenery is re-applied after construction or loading.
            nav.revision++;appliedRevision=nav.revision;
        }
    }
}
