using System;
using UnityEngine;
using UnityEngine.Events;

namespace KingOrDeath
{
    // A level's campaign, edited in the inspector: briefing, then objectives that unlock one after another. Each
    // beat has a goal checked every second; when it is met the beat's milestone is marked (so saves keep it), an
    // optional headline plays and onComplete fires (start enemy waves, reveal something...). All beats done is
    // victory. Loc keys: obj.<key> and obj.<key>.hint for each beat.
    public class Story : MonoBehaviour
    {
        public enum Goal
        {
            Build, // finished buildings of id `target`, at least `count`
            Population, // people in the town
            Stock, // resource named `target` in the town stock
            Army, // soldiers
            Destroy, // `building` razed
            Waves, // enemy waves beaten (WarCamp)
            Milestone, // a milestone set by other systems
            Capture, // the outpost `post` is ours
        }

        [Serializable]
        public class Beat
        {
            public string key = "sf_houses";
            public Goal goal;
            public string target = "house";
            public int count = 1;
            public Building building;
            public Outpost post;

            [Tooltip("Headline (Loc key) when the beat is done; empty for none.")]
            public string announce;
            public UnityEvent onComplete = new UnityEvent();
        }

        [Header("Briefing")]
        public string titleKey = "scn.stoneford";

        [Tooltip("Caption over the HUD objectives.")]
        public string hudTitleKey = "hud.scenario.stoneford";
        public string chapterKey = "brief.chapter2";
        public string briefingKey = "brief.stoneford";

        [Tooltip("Briefing art: a USS class with a background image (Shell.uss).")]
        public string art = "briefing-art--stoneford";
        public string[] goalKeys = { "brief.sf.goal.1", "brief.sf.goal.2", "brief.sf.goal.3" };

        [Tooltip("HUD threats line under the Ashen host while no raid is on (Loc key).")]
        public string hostKey = "hud.host.bridge";

        [Tooltip("First event log line of a fresh match (Loc key).")]
        public string startKey = "n.start";

        [Tooltip("Narrator line under Resources/Audio, without the _en/_ru suffix; empty for none.")]
        public string voice;

        public Beat[] beats = new Beat[0];
        float next;

        public string[] Keys => Array.ConvertAll(beats, b => b.key);

        bool Done(Beat b)
        {
            var g = GameSession.I;
            switch (b.goal)
            {
                case Goal.Build:
                    int built = 0;
                    foreach (var x in Building.All)
                        built += x.def && x.def.id == b.target && x.owner == Faction.Player && x.Finished ? 1 : 0;
                    return built >= b.count;
                case Goal.Population:
                    return Building.Population(Faction.Player) >= b.count;
                case Goal.Stock:
                    var store = ResourceStore.Main(Faction.Player);
                    return store && Enum.TryParse<ResourceKind>(b.target, true, out var kind) && store.Amount(kind) >= b.count;
                case Goal.Army:
                    int army = 0;
                    foreach (var u in Unit.All)
                        army += u && u.faction == Faction.Player && u.Soldier ? 1 : 0;
                    return army >= b.count;
                case Goal.Destroy:
                    return !b.building || !b.building.Alive;
                case Goal.Capture:
                    return b.post && b.post.store.owner == Faction.Player;
                case Goal.Waves:
                    var camp = FindAnyObjectByType<WarCamp>();
                    return camp && camp.wavesBeaten >= b.count;
                default:
                    return g.milestones.Contains(b.target);
            }
        }

        void Update()
        {
            var g = GameSession.I;
            if (!g || Time.time < next || g.outcome != Outcome.Playing)
                return;
            next = Time.time + 1;
            foreach (var b in beats)
            {
                if (g.milestones.Contains(b.key))
                    continue;
                // beats unlock in order: only the first open one is checked
                if (!Done(b))
                    return;
                g.Mark(b.key);
                g.Notify(Loc.F("n.objective", Loc.T("obj." + b.key)), false);
                if (!string.IsNullOrEmpty(b.announce))
                    g.Announce(b.announce, Loc.T(b.announce + ".sub"), "unit_store");
                else
                    UiAudio.Play("sting_capture", .7f);
                b.onComplete.Invoke();
                return;
            }
        }
    }
}
