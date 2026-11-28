using UnityEngine;

namespace KingOrDeath
{
    // A capturable post: soldiers standing in the circle round the flag take its store (and the building it sits
    // in) for their side. The flag cloth is tinted with the owner's colour.
    public class Outpost : MonoBehaviour
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        public ResourceStore store;
        public float progress;
        public Faction challenger = Faction.Neutral;
        public bool contested;
        public Renderer flag;
        float next;

        void Update()
        {
            if (Time.time < next)
                return;
            next = Time.time + .2f;
            Tick(.2f);
        }

        void Start() => ShowOwner();

        public void ShowOwner()
        {
            var building = store.GetComponent<Building>();
            if (building)
                building.owner = store.owner;
            if (!flag)
                return;
            var block = new MaterialPropertyBlock();
            // brighter than the palette: the tint multiplies a pale cloth texture
            block.SetColor(BaseColor, store.owner == Faction.Player ? new Color(.25f, .78f, .8f)
                : store.owner == Faction.Enemy ? new Color(.9f, .24f, .18f)
                : new Color(.9f, .86f, .74f));
            flag.SetPropertyBlock(block);
        }

        public void Tick(float dt)
        {
            bool player = false,
                enemy = false;
            foreach (var u in Unit.All)
                if (
                    u.Soldier
                    && Vector3.Distance(u.transform.position, transform.position) < 7
                )
                {
                    player |= u.faction == Faction.Player;
                    enemy |= u.faction == Faction.Enemy;
                }
            contested = player && enemy;
            if (contested)
                return;
            var side =
                player ? Faction.Player
                : enemy ? Faction.Enemy
                : Faction.Neutral;
            if (side == Faction.Neutral || side == store.owner)
            {
                progress = Mathf.Max(0, progress - dt * .1f);
                return;
            }
            if (challenger != side)
            {
                progress = 0;
                challenger = side;
            }
            progress += dt / GameSession.I.config.captureSeconds;
            if (progress >= 1)
            {
                store.owner = side;
                progress = 0;
                ShowOwner();
                GameSession.I.Notify(
                    Loc.F("n.captured", Loc.Name(store.title), Loc.T("faction." + side)),
                    side != Faction.Player,
                    transform.position
                );
                if (side == Faction.Player)
                    GameSession.I.Mark("capture");
                GameSession.I.Announce(
                    side == Faction.Player ? "ann.captured" : "ann.lost",
                    Loc.Name(store.title),
                    side == Faction.Player ? "unit_store" : "unit_ashen"
                );
            }
        }
    }
}
