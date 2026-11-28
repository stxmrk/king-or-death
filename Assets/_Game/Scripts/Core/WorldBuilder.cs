using UnityEngine;

namespace KingOrDeath
{
    public static class WorldBuilder
    {
        public static Unit SpawnUnit(UnitKind kind, Faction faction, Vector3 p, string name)
        {
            // level maps spawn the catalog's prefabs; without a level (edit-mode tests) a procedural model
            var entry = Level.I && UnitCatalog.I ? UnitCatalog.I.Find(kind, faction) : null;
            if (entry != null && entry.prefab)
            {
                var made = Object.Instantiate(entry.prefab, Level.Ground(p), Quaternion.identity);
                made.name = name;
                var unit = made.GetComponent<Unit>();
                unit.title = name;
                return unit;
            }
            var go = ModelFactory.UnitModel(kind, faction, p, name);
            var u = go.AddComponent<Unit>();
            u.kind = kind;
            u.faction = faction;
            u.title = name;
            u.maxHealth = u.health =
                kind == UnitKind.Wagon ? 240
                : kind == UnitKind.Wolf ? 65
                : kind == UnitKind.Worker ? 65
                : 120;
            var motor = go.AddComponent<UnitMotor>();
            var cfg = GameSession.I ? GameSession.I.config : null;
            motor.speed =
                kind == UnitKind.Wagon ? (cfg ? cfg.wagonSpeed : 3.4f)
                : kind == UnitKind.Wolf ? (cfg ? cfg.wolfSpeed : 6)
                : kind == UnitKind.Worker ? (cfg ? cfg.workerSpeed : 4)
                : (cfg ? cfg.soldierSpeed : 5);
            if (kind == UnitKind.Worker)
                go.AddComponent<WorkerAgent>();
            else if (kind == UnitKind.Wagon)
                go.AddComponent<TradeRoute>();
            else
            {
                var c = go.AddComponent<CombatAgent>();
                if (kind == UnitKind.Wolf)
                {
                    c.damage = 11;
                    c.interval = .8f;
                    c.awareness = 11;
                }
                else
                    go.AddComponent<EscortOrder>();
            }
            return u;
        }
    }
}
