using UnityEngine;

namespace KingOrDeath
{
    // Melee or ranged fighter. Picks enemies up within awareness (player units only when standing or on an attack
    // move), chases them, and strikes or shoots in range. Buildings are targets too: ordered ones, and for attack
    // moves and enemy waves the nearest hostile building once no enemy unit is near.
    public class CombatAgent : MonoBehaviour
    {
        public float damage = 14,
            range = 2.2f,
            interval = 1,
            awareness = 8;

        [Tooltip("Shoots arrows (Projectile) instead of striking; use with a long range.")]
        public bool ranged;
        public Unit target;
        public Building building;
        public Vector3 rally;
        public bool hunting;

        // Attack move (Unit.Move with attack): fight anything met while walking, then walk on to the goal.
        public bool aggressive;
        public Vector3 goal;
        Unit unit;
        UnitAnimator look;
        float nextHit,
            nextThink;

        // An ordered target is chased anywhere; one picked up on its own is dropped when it gets away.
        public bool commanded;

        void Awake()
        {
            unit = GetComponent<Unit>();
            look = GetComponent<UnitAnimator>();
        }

        public void Attack(Unit victim)
        {
            target = victim;
            building = null;
            commanded = true;
            aggressive = false;
        }

        public void Attack(Building b)
        {
            target = null;
            building = b;
            commanded = true;
            aggressive = false;
        }

        public void ClearTarget()
        {
            target = null;
            building = null;
            commanded = false;
        }

        bool Hostile(Building b) =>
            b && b.def && b.Alive && b.owner != unit.faction && b.owner != Faction.Neutral
            && unit.faction != Faction.Wildlife && unit.faction != Faction.Neutral;

        // Distance from this unit to a building's wall.
        float Gap(Building b)
        {
            var d = b.transform.position - transform.position;
            d.y = 0;
            return Mathf.Max(0, d.magnitude - b.Reach);
        }

        void Update()
        {
            if (Time.time >= nextThink)
            {
                nextThink = Time.time + .35f;
                Think();
            }
            if (target)
            {
                if (Vector3.Distance(transform.position, target.transform.position) <= range)
                    Strike(target.transform.position, target, null);
            }
            else if (building && Hostile(building) && Gap(building) <= range)
                Strike(building.transform.position, null, building);
        }

        void Think()
        {
            bool allowed = unit.kind != UnitKind.Wolf || hunting;
            bool looking = allowed && (unit.Motor.Arrived || aggressive || unit.faction != Faction.Player);
            if (!target && looking && (!building || !commanded))
            {
                float nearest = awareness;
                foreach (var other in Unit.All)
                {
                    if (!unit.IsHostile(other))
                        continue;
                    float d = Vector3.Distance(transform.position, other.transform.position);
                    if (d < nearest)
                    {
                        nearest = d;
                        target = other;
                    }
                }
                if (target)
                    building = null;
            }
            // nothing alive to fight: an attack move or a raiding party turns on buildings; on walls and gates only
            // while they bar the way (through a breach it walks on)
            if (!target && !building && allowed && (aggressive || unit.faction == Faction.Enemy))
                building = NearestHostile(awareness * 1.5f, unit.Motor.Short);
            if (building && !Hostile(building))
                building = null;
            if (target)
            {
                float d = Vector3.Distance(transform.position, target.transform.position);
                if (!commanded && d > awareness * 2)
                    target = null;
                else if (d > range && unit.Motor.Arrived && unit.Motor.Short)
                {
                    // the quarry is out of reach, behind a wall: break the nearest one in the way, or let it go
                    target = null;
                    building = NearestHostile(awareness * 2);
                    if (!building)
                        commanded = false;
                }
                // re-path only when the quarry has moved, so the chase does not restart every think
                else if (d > range && (unit.Motor.Arrived || (unit.Motor.destination - target.transform.position).sqrMagnitude > 1))
                    unit.Motor.Go(target.transform.position);
            }
            else if (building)
            {
                var edge = building.Edge(transform.position);
                if (Gap(building) > range && (unit.Motor.Arrived || (unit.Motor.destination - edge).sqrMagnitude > 4))
                    unit.Motor.Go(edge);
            }
            else if (aggressive && unit.Motor.destination != goal)
                unit.Motor.Go(goal); // the fight is over: back on the attack move
            else if (unit.faction == Faction.Enemy && rally != Vector3.zero && unit.Motor.Arrived)
                unit.Motor.Go(rally);
        }

        Building NearestHostile(float within, bool walls = true)
        {
            Building best = null;
            foreach (var b in Building.All)
                if (Hostile(b) && (walls || !b.def.line && !b.def.gate) && Gap(b) < within)
                {
                    within = Gap(b);
                    best = b;
                }
            return best;
        }

        void Strike(Vector3 at, Unit victim, Building wall)
        {
            unit.Motor.Stop();
            transform.LookAt(new Vector3(at.x, transform.position.y, at.z));
            if (Time.time < nextHit)
                return;
            nextHit = Time.time + interval;
            if (look)
                look.Attack();
            if (ranged)
                Projectile.Shoot(transform.position + Vector3.up * 1.4f, victim, wall, damage, unit);
            else if (victim)
                victim.Damage(damage, unit);
            else
                wall.Damage(damage);
            GameSession.I.Mark("battle");
        }
    }
}
