using UnityEngine;

namespace KingOrDeath
{
    public class BuildingPlacement : MonoBehaviour
    {
        public const string HouseName = "Frontier house";

        public bool active;
        public string reason;
        GameObject ghost;
        float yaw;
        LineRenderer[] rings;

        public void Begin()
        {
            Cancel();
            active = true;
            yaw=0;
            ghost = ModelFactory.House("Placement preview", Vector3.zero);
            foreach (var c in ghost.GetComponentsInChildren<Collider>())
                Destroy(c);
            var stores = FindObjectsByType<ResourceStore>();
            rings = new LineRenderer[stores.Length];
            for (int i = 0; i < stores.Length; i++)
                if (stores[i].owner == Faction.Player)
                    rings[i] = ModelFactory.Ring(
                        "Build radius",
                        stores[i].transform.position,
                        stores[i].radius,
                        new Color(.6f, .8f, .55f)
                    );
            foreach(var ring in rings)if(ring)for(int i=0;i<ring.positionCount;i++){
                var p=ring.transform.TransformPoint(ring.GetPosition(i));p.y=TerrainWorld.Height(p)+.15f;
                ring.SetPosition(i,ring.transform.InverseTransformPoint(p));
            }
        }

        public void Cancel()
        {
            active = false;
            if (ghost)
                Destroy(ghost);
            if (rings != null)
                foreach (var r in rings)
                    if (r)
                        Destroy(r.gameObject);
        }

        public static void CreateHouse(Vector3 p,float yaw=0){ var go=ModelFactory.House(HouseName,p);go.transform.rotation=Quaternion.Euler(0,yaw,0);go.AddComponent<Building>(); }

        void Update()
        {
            if (!active || PauseMenu.IsOpen)
                return;
            // Esc is routed through PauseMenu so one press never both cancels and opens the menu.
            if (Input.GetMouseButtonDown(1))
            {
                Cancel();
                return;
            }
            if (Hud.OverUI())
                return;
            if (!SelectionController.GroundPoint(out var p))
                return;
            if(Input.GetKey(KeyCode.R))yaw+=(Input.GetKey(KeyCode.LeftShift)?-1:1)*60*Time.unscaledDeltaTime;
            ghost.transform.rotation=Quaternion.Euler(0,yaw,0);
            ghost.transform.position = p;
            bool valid = TerritorySystem.Valid(p,yaw,out var store,out reason,out float height);
            p.y=height;ghost.transform.position=p;
            var previewMaterial=ModelFactory.Material(valid ? new Color(.25f,.8f,.4f) : new Color(.9f,.2f,.15f));
            foreach(var renderer in ghost.GetComponentsInChildren<Renderer>()){
                var materials=renderer.sharedMaterials;
                for(int i=0;i<materials.Length;i++)materials[i]=previewMaterial;
                renderer.sharedMaterials=materials;
            }
            if (Input.GetMouseButtonDown(0) && valid && store.Spend(50, 20))
            {
                CreateHouse(p,yaw);
                UiAudio.Play("sting_build");
                NavGrid.I.Rebuild();
                GameSession.I.Mark("build");
                GameSession.I.stats.built++;
                GameSession.I.Notify(Loc.F("n.built", Loc.Name(store.title)), false, p);
                Cancel();
            }
        }
    }
}
