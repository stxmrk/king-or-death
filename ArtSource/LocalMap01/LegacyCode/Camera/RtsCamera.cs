using UnityEngine;
namespace KingOrDeath {
    public class RtsCamera:MonoBehaviour {
        public Vector3 focus=new Vector3(204.8f,0,256);
        public float zoom=42,yaw=35,pitch=45;
        public void ApplyPose(){
            focus=TerrainWorld.Ground(focus);
            transform.rotation=Quaternion.Euler(pitch,yaw,0);
            transform.position=focus-transform.forward*(zoom*2.5f);
            var camera=GetComponent<Camera>();camera.orthographic=false;camera.fieldOfView=45;camera.farClipPlane=1800;camera.nearClipPlane=.3f;
        }
        void LateUpdate(){
            if(PauseMenu.IsOpen)return;
            float x=Input.GetAxisRaw("Horizontal"),z=Input.GetAxisRaw("Vertical");
            if(Input.GetKey(KeyCode.Q))yaw-=45*Time.unscaledDeltaTime;
            if(Input.GetKey(KeyCode.E))yaw+=45*Time.unscaledDeltaTime;
            if(Input.GetMouseButton(2)){x=-Input.GetAxis("Mouse X")*3;z=-Input.GetAxis("Mouse Y")*3;}
            else if(GameSettings.EdgeScroll&&Application.isFocused&&!RuntimeVerification.Active){var m=Input.mousePosition;if(m.x>=0&&m.y>=0&&m.x<=Screen.width&&m.y<=Screen.height){if(m.x<6)x=-1;else if(m.x>Screen.width-6)x=1;if(m.y<6)z=-1;else if(m.y>Screen.height-6)z=1;}}
            focus+=Quaternion.Euler(0,yaw,0)*new Vector3(x,0,z)*Time.unscaledDeltaTime*zoom*.7f*Mathf.Max(.25f,GameSettings.CameraSpeed);
            var b=TerrainWorld.Bounds;focus.x=Mathf.Clamp(focus.x,b.xMin+4,b.xMax-4);focus.z=Mathf.Clamp(focus.z,b.yMin+4,b.yMax-4);
            if(!Hud.OverUI())zoom=Mathf.Clamp(zoom-Input.mouseScrollDelta.y*3,12,TerrainWorld.Current?170:62);
            if(Input.GetKeyDown(KeyCode.Home)){focus=TerrainWorld.Current?TerrainWorld.Current.home:new Vector3(-22,0,0);yaw=35;zoom=42;}
            if(Input.GetKeyDown(KeyCode.F1)){focus=new Vector3(b.center.x,0,b.center.y);yaw=35;zoom=TerrainWorld.Current?150:43;}
            ApplyPose();
        }
    }
}
