using System;
using System.Collections.Generic;
using UnityEngine;

namespace KingOrDeath
{
    // One queued ground order (Shift+RMB); attack orders fight whatever they meet on the way.
    [Serializable]
    public struct Waypoint
    {
        public Vector3 at;
        public bool attack;
    }

    public class Unit : MonoBehaviour
    {
        public static readonly List<Unit> All = new List<Unit>();
        static int nextId = 1;

        // Stable while the match runs and across save/load, so orders that point at a unit survive a load.
        [NonSerialized]
        public int id;
        public UnitKind kind;
        public Faction faction;
        public string title;
        public float maxHealth = 100,
            health = 100;
        public bool selected;

        [NonSerialized]
        public readonly List<Waypoint> waypoints = new List<Waypoint>();
        public UnitMotor Motor => GetComponent<UnitMotor>();

        // Fighting troops: the army hotkey, the army counter and flag capture count these.
        public bool Soldier => kind == UnitKind.Swordsman || kind == UnitKind.Archer;

        // Raised before damage is applied; the HUD shows floating numbers.
        public static event Action<Unit, float> Damaged;

        public bool IsHostile(Unit other) =>
            other
            && faction != other.faction
            && faction != Faction.Neutral
            && other.faction != Faction.Neutral;

        public static Unit Find(int id) => id > 0 ? All.Find(u => u && u.id == id) : null;

        // Gives a loaded unit its saved id; later units are numbered after it.
        public void Restore(int saved)
        {
            if (saved <= 0)
                return;
            id = saved;
            nextId = Mathf.Max(nextId, saved + 1);
        }

        void Awake() => id = nextId++;

        void OnEnable()
        {
            if (!All.Contains(this))
                All.Add(this);
        }

        void OnDisable()
        {
            All.Remove(this);
        }

        public void Damage(float value, Unit attacker = null)
        {
            // a second blow in the frame it fell (it is destroyed at the end of the frame) must not make a second body
            if (health <= 0)
                return;
            Damaged?.Invoke(this, value);
            health = Mathf.Max(0, health - value);
            if (health > 0)
            {
                // a fighter with nothing to do answers whoever hit it, even an archer beyond its sight
                var fighter = GetComponent<CombatAgent>();
                if (attacker && fighter && fighter.enabled && !fighter.target && !fighter.building && IsHostile(attacker)
                    && (Motor.Arrived || faction != Faction.Player))
                    fighter.target = attacker;
                return;
            }
            if (kind == UnitKind.Wagon)
            {
                GetComponent<TradeRoute>().DropCargo();
                GameSession.I.Announce("ann.wagon", Loc.T("ann.wagon.sub"), "unit_wagon");
            }
            else
                CorpseSystem.I.Create(this);
            if (faction == Faction.Player)
            {
                GameSession.I.stats.unitsLost++;
                GameSession.I.Notify(Loc.F("n.fallen", Loc.Name(title)), true, transform.position);
            }
            else
                GameSession.I.stats.enemiesSlain++;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        // Replaces every current order; an attack move engages enemies met on the way and then walks on.
        public void Move(Vector3 p, bool attack = false)
        {
            waypoints.Clear();
            var fighter = GetComponent<CombatAgent>();
            if (fighter)
            {
                fighter.ClearTarget();
                fighter.aggressive = attack;
                fighter.goal = p;
            }
            var worker = GetComponent<WorkerAgent>();
            if (worker)
                worker.Cancel();
            var trade = GetComponent<TradeRoute>();
            if (trade)
                trade.paused = true;
            Motor.Go(p);
            GameSession.I.Mark("orders");
        }

        // Shift+RMB: runs after the current walk or fight. Endless jobs (gathering, a route) are replaced instead.
        public void Queue(Vector3 p, bool attack)
        {
            var worker = GetComponent<WorkerAgent>();
            var trade = GetComponent<TradeRoute>();
            bool job = worker && (worker.node || worker.corpse) || trade && !trade.paused;
            if (job || waypoints.Count == 0 && OrderDone())
                Move(p, attack);
            else
                waypoints.Add(new Waypoint { at = p, attack = attack });
        }

        public void Halt()
        {
            waypoints.Clear();
            var fighter = GetComponent<CombatAgent>();
            if (fighter)
            {
                fighter.ClearTarget();
                fighter.aggressive = false;
            }
            var escort = GetComponent<EscortOrder>();
            if (escort)
                escort.wagon = null;
            var worker = GetComponent<WorkerAgent>();
            if (worker)
                worker.Cancel();
            var trade = GetComponent<TradeRoute>();
            if (trade)
                trade.paused = true;
            Motor.Stop();
        }

        // The walk has ended and no fight holds the unit; an attack move is done only once it walked to its goal.
        bool OrderDone()
        {
            if (!Motor.Arrived || Motor.blocked)
                return false;
            var fighter = GetComponent<CombatAgent>();
            return !fighter || !fighter.target && (!fighter.aggressive || Motor.destination == fighter.goal);
        }

        void Update()
        {
            if (waypoints.Count == 0 || !OrderDone())
                return;
            var next = waypoints[0];
            waypoints.RemoveAt(0);
            var fighter = GetComponent<CombatAgent>();
            if (fighter)
            {
                fighter.aggressive = next.attack;
                fighter.goal = next.at;
            }
            Motor.Go(next.at);
        }
    }
}
