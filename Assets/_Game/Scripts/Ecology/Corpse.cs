using UnityEngine;

namespace KingOrDeath
{
    public enum RemainsState
    {
        Exposed,
        Carried,
        Hidden,
        Buried,
        Burned,
        Decayed,
    }

    public enum CorpseAction
    {
        Bury,
        Burn,
        Hide,
        Carry,
        Leave,
    }

    public class Corpse : MonoBehaviour
    {
        static int nextId = 1;

        // Stable across save/load, like Unit.id, so a cleanup job keeps its body.
        [System.NonSerialized]
        public int id;
        public UnitKind kind;
        public Faction faction;
        public float diedAt;
        public RemainsState state;
        public bool claimed;
        public float Influence =>
            state == RemainsState.Exposed ? 1
            : state == RemainsState.Hidden ? .25f
            : 0;

        void Awake() => id = nextId++;

        public void Restore(int saved)
        {
            if (saved <= 0)
                return;
            id = saved;
            nextId = Mathf.Max(nextId, saved + 1);
        }

        public void Apply(CorpseAction action, bool notify = true)
        {
            claimed = false;
            if (action == CorpseAction.Carry)
            {
                state = RemainsState.Carried;
                claimed = true;
                return;
            }
            state =
                action == CorpseAction.Bury ? RemainsState.Buried
                : action == CorpseAction.Burn ? RemainsState.Burned
                : action == CorpseAction.Hide ? RemainsState.Hidden
                : RemainsState.Exposed;
            if (state == RemainsState.Buried || state == RemainsState.Burned)
            {
                foreach (var r in GetComponentsInChildren<Renderer>())
                    r.enabled = false;
                var marker = ModelFactory.Part(
                    state == RemainsState.Buried ? "Grave marker" : "Ashes",
                    PrimitiveType.Cube,
                    transform,
                    Vector3.zero,
                    state == RemainsState.Buried
                        ? new Vector3(.2f, .8f, .15f)
                        : new Vector3(1.4f, .06f, .6f),
                    ModelFactory.Material(
                        state == RemainsState.Buried
                            ? ModelFactory.Wood
                            : new Color(.12f, .12f, .12f)
                    )
                );
                marker.transform.position = transform.position + Vector3.up * .2f;
            }
            if (state == RemainsState.Hidden)
                foreach (var r in GetComponentsInChildren<Renderer>())
                    r.sharedMaterial = ModelFactory.Material(new Color(.2f, .28f, .14f));
            if (notify)
                GameSession.I.Notify(
                    Loc.F("n.remains", Loc.T("remains." + state), Influence.ToString("0.00")),
                    false,
                    transform.position
                );
        }
    }
}
