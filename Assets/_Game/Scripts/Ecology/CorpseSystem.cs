using System.Collections.Generic;
using UnityEngine;

namespace KingOrDeath
{
    public class CorpseSystem : MonoBehaviour
    {
        public static CorpseSystem I;
        public readonly List<Corpse> remains = new List<Corpse>();

        void Awake()
        {
            I = this;
        }

        // The fallen unit's own model goes into its remains and falls there.
        public Corpse Create(Unit unit)
        {
            var corpse = Create(unit.kind, unit.faction, unit.transform.position, unit.transform.eulerAngles.y, ModelOf(unit.transform));
            corpse.name = "Remains — " + unit.title;
            GameSession.I.Mark("remains");
            return corpse;
        }

        // Without a model (a loaded save) the body is a fresh copy of the unit's model, already lying still.
        public Corpse Create(UnitKind kind, Faction faction, Vector3 position, float yaw = 0, Transform model = null)
        {
            var go = new GameObject("Remains");
            go.transform.SetPositionAndRotation(Level.Ground(position), Quaternion.Euler(0, yaw, 0));
            go.AddComponent<BoxCollider>();
            var corpse = go.AddComponent<Corpse>();
            corpse.kind = kind;
            corpse.faction = faction;
            corpse.diedAt = Time.time;
            bool seen = model;
            if (!seen)
                model = Copy(kind, faction);
            model.SetParent(go.transform, false);
            corpse.Fall(model, !seen);
            remains.Add(corpse);
            return corpse;
        }

        // A kit unit keeps its model in the "Model" child; a procedural one (the tutorial) hangs its parts off itself.
        static Transform ModelOf(Transform unit)
        {
            var model = unit.Find("Model");
            if (model)
                return model;
            model = new GameObject("Model").transform;
            model.SetParent(unit, false);
            foreach (var r in unit.GetComponentsInChildren<Renderer>())
                if (r.transform.parent == unit)
                    r.transform.SetParent(model, false);
            return model;
        }

        static Transform Copy(UnitKind kind, Faction faction)
        {
            var entry = Level.I && UnitCatalog.I ? UnitCatalog.I.Find(kind, faction) : null;
            var kit = entry != null && entry.prefab ? entry.prefab.transform.Find("Model") : null;
            if (kit)
                return Instantiate(kit.gameObject).transform;
            var made = ModelFactory.UnitModel(kind, faction, Vector3.zero, "Body");
            var model = ModelOf(made.transform);
            model.SetParent(null, false);
            DestroyImmediate(made); // only its hit box is left, and edit-mode tests build bodies too
            return model;
        }
    }
}
