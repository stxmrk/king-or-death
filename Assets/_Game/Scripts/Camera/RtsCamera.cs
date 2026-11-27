using UnityEngine;

namespace KingOrDeath
{
    public class RtsCamera : MonoBehaviour
    {
        public Vector3 focus = new Vector3(-4, 0, 2);
        public float zoom = 34,
            yaw = 0,
            pitch = 55;

        void LateUpdate()
        {
            if (PauseMenu.IsOpen)
                return;
            float x = Input.GetAxisRaw("Horizontal"),
                z = Input.GetAxisRaw("Vertical");
            if (Input.GetKey(KeyCode.Q))
                yaw -= 45 * Time.unscaledDeltaTime;
            if (Input.GetKey(KeyCode.E))
                yaw += 45 * Time.unscaledDeltaTime;
            if (Input.GetMouseButton(2))
            {
                x = -Input.GetAxis("Mouse X") * 3;
                z = -Input.GetAxis("Mouse Y") * 3;
            }
            else if (GameSettings.EdgeScroll && Application.isFocused && !RuntimeVerification.Active)
            {
                // push the camera when the pointer rests on a window edge (only while it is inside the window)
                var m = Input.mousePosition;
                if (m.x >= 0 && m.y >= 0 && m.x <= Screen.width && m.y <= Screen.height)
                {
                    if (m.x < 6)
                        x = -1;
                    else if (m.x > Screen.width - 6)
                        x = 1;
                    if (m.y < 6)
                        z = -1;
                    else if (m.y > Screen.height - 6)
                        z = 1;
                }
            }
            var rot = Quaternion.Euler(0, yaw, 0);
            focus += rot * new Vector3(x, 0, z) * Time.unscaledDeltaTime * zoom * .7f * Mathf.Max(.25f, GameSettings.CameraSpeed);
            var b = Level.Bounds;
            // keep most of the view on the map: the farther out, the farther from the edge
            float margin = Level.I ? Mathf.Min(zoom * 1.2f, Mathf.Min(b.width, b.height) / 2 - 2) : 9;
            focus.x = Mathf.Clamp(focus.x, b.xMin + margin, b.xMax - margin);
            focus.z = Mathf.Clamp(focus.z, b.yMin + margin, b.yMax - margin);
            // ride the ground so hills stay framed
            focus.y = Mathf.Lerp(focus.y, Level.Height(focus), Mathf.Clamp01(Time.unscaledDeltaTime * 6));
            if (!Hud.OverUI())
                zoom = Mathf.Clamp(zoom - Input.mouseScrollDelta.y * 2, 15, 62);
            if (Input.GetKeyDown(KeyCode.Home))
            {
                focus = Level.I ? Level.I.cameraHome : new Vector3(-22, 0, 0);
                yaw = 0;
                zoom = 38;
            }
            if (Input.GetKeyDown(KeyCode.F1))
            {
                focus = Level.I ? new Vector3(b.center.x, 0, b.center.y) : new Vector3(-6, 0, 4);
                yaw = 0;
                zoom = Level.I ? 62 : 43;
            }
            transform.rotation = Quaternion.Euler(pitch, yaw, 0);
            transform.position = focus - transform.forward * 85;
            GetComponent<UnityEngine.Camera>().orthographicSize = zoom;
        }
    }
}
