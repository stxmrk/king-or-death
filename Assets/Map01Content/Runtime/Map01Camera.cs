using UnityEngine;
namespace Map01Presentation {
    // A scene-local viewer. It never replaces or changes the game's camera, UI or simulation.
    [RequireComponent(typeof(Camera))]
    public sealed class Map01Camera:MonoBehaviour {
        public Terrain terrain;
        public Vector3 home=new Vector3(239.93402f,9.0461235f,250.28433f);
        public Vector3 focus=new Vector3(239.93402f,9.0461235f,250.28433f);
        public float distance=95,yaw=35,pitch=43;
        public void ApplyPose(){
            if(terrain)focus.y=terrain.SampleHeight(focus)+terrain.transform.position.y;
            transform.rotation=Quaternion.Euler(pitch,yaw,0);transform.position=focus-transform.forward*distance;
            var camera=GetComponent<Camera>();camera.orthographic=false;camera.fieldOfView=45;camera.nearClipPlane=.3f;camera.farClipPlane=1800;
        }
        void LateUpdate(){
            float x=Input.GetAxisRaw("Horizontal"),z=Input.GetAxisRaw("Vertical");
            if(Input.GetMouseButton(2)){x=-Input.GetAxis("Mouse X")*3;z=-Input.GetAxis("Mouse Y")*3;}
            if(Input.GetKey(KeyCode.Q))yaw-=45*Time.unscaledDeltaTime;
            if(Input.GetKey(KeyCode.E))yaw+=45*Time.unscaledDeltaTime;
            focus+=Quaternion.Euler(0,yaw,0)*new Vector3(x,0,z)*Time.unscaledDeltaTime*distance*.28f;
            distance=Mathf.Clamp(distance-Input.mouseScrollDelta.y*7.5f,30,425);
            if(Input.GetKeyDown(KeyCode.Home)){focus=home;distance=95;yaw=35;pitch=43;}
            if(Input.GetKeyDown(KeyCode.F1)){focus=new Vector3(256,0,256);distance=390;pitch=55;}
            focus.x=Mathf.Clamp(focus.x,4,508);focus.z=Mathf.Clamp(focus.z,4,508);ApplyPose();
        }
    }
}
