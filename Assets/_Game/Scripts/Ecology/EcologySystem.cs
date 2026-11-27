using UnityEngine;

namespace KingOrDeath
{
    public interface IEcologyProcess
    {
        void TickEcology(float elapsed);
    }

    public class EcologySystem : MonoBehaviour, IEcologyProcess
    {
        public static EcologySystem I { get; private set; }
        public float scent;
        public bool wolvesHunting;

        // Scent-weighted middle of the smelling remains: where a hunting pack heads.
        public Vector3 center;
        float next;

        void Awake() => I = this;

        void Update()
        {
            if (Time.time < next)
                return;
            next = Time.time + GameSession.I.config.ecologyInterval;
            TickEcology(GameSession.I.config.ecologyInterval);
        }

        // What one body adds to the den's scent: nothing while fresh or out of range, less the farther it lies.
        public static float Weight(Corpse corpse)
        {
            var cfg = GameSession.I.config;
            if (!corpse || Time.time - corpse.diedAt < cfg.scentDelay)
                return 0;
            float distance = Vector3.Distance(corpse.transform.position, GameSession.I.den);
            return distance > cfg.scentRadius ? 0 : corpse.Influence * (1 - distance / cfg.scentRadius * .4f);
        }

        public void TickEcology(float elapsed)
        {
            var cfg = GameSession.I.config;
            Vector3 sum = Vector3.zero;
            scent = 0;
            foreach (var corpse in CorpseSystem.I.remains)
            {
                float weight = Weight(corpse);
                if (weight <= 0)
                    continue;
                scent += weight;
                sum += corpse.transform.position * weight;
            }
            center = scent > 0 ? sum / scent : GameSession.I.den;
            bool hunt = scent >= cfg.remainsThreshold * .65f;
            if (hunt && !wolvesHunting)
            {
                GameSession.I.Notify(Loc.T("n.wolves"), true, GameSession.I.den);
                GameSession.I.Mark("wolves");
                GameSession.I.Announce("ann.wolves", Loc.T("ann.wolves.sub"), "unit_wolf");
            }
            if (!hunt && wolvesHunting)
                GameSession.I.Notify(Loc.T("n.wolves.gone"), false, GameSession.I.den);
            wolvesHunting = hunt;
            foreach (var u in Unit.All)
                if (u.kind == UnitKind.Wolf)
                {
                    var fighter = u.GetComponent<CombatAgent>();
                    fighter.hunting = hunt;
                    if (!hunt)
                        fighter.ClearTarget();
                    if (!fighter.target)
                    {
                        var goal = hunt ? center : GameSession.I.den;
                        if (Vector3.Distance(u.transform.position, goal) > 4)
                            u.Motor.Go(goal);
                    }
                }
        }
    }
}
