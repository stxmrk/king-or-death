using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace KingOrDeath
{
    // Opt-in integration runner executes the production components in the actual player.
    public class RuntimeVerification : MonoBehaviour
    {
        // True in a -verify player run: outcome checks and autosaves stay off so the scripted scenario is not interrupted.
        public static readonly bool Active = Array.IndexOf(Environment.GetCommandLineArgs(), "-verify") >= 0;
        List<string> results = new List<string>();
        string output;
        bool failed;

        IEnumerator Start()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-verify");
            if (index < 0)
                yield break;
            output = index + 1 < args.Length ? args[index + 1] : Application.persistentDataPath;
            Directory.CreateDirectory(output);
            yield return new WaitForSeconds(2);
            ScreenCapture.CaptureScreenshot(Path.Combine(output, "TheFirstFrontier.png"));
            yield return new WaitForSeconds(1);
            Time.timeScale = 8;
            StartCoroutine(Watchdog());
            yield return Run();
            Time.timeScale = 1;
            File.WriteAllLines(Path.Combine(output, "RuntimeVerification.txt"), results);
            Debug.Log("VERIFICATION " + (failed ? "FAILED" : "PASSED"));
            Application.Quit(failed ? 1 : 0);
        }

        IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(180);
            results.Add("FAIL: Verification watchdog expired");
            File.WriteAllLines(Path.Combine(output, "RuntimeVerification.txt"), results);
            Application.Quit(2);
        }

        void Check(bool ok, string name)
        {
            results.Add((ok ? "PASS: " : "FAIL: ") + name);
            Debug.Log(results[results.Count - 1]);
            failed |= !ok;
        }

        IEnumerator Until(Func<bool> condition, float seconds)
        {
            float end = Time.time + seconds;
            while (!condition() && Time.time < end)
                yield return null;
        }

        // Nearest walkable ground to p: fixtures stand where units can, wherever the map's trees and walls are.
        static Vector3 Open(Vector3 p)
        {
            for (float r = 0; r < 30; r++)
                for (int a = 0; a < (r == 0 ? 1 : 16); a++)
                {
                    var q = p + Quaternion.Euler(0, a * 22.5f, 0) * Vector3.forward * r;
                    if (NavGrid.I.Walkable(q))
                        return Level.Ground(q);
                }
            return Level.Ground(p);
        }

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        // A site for def near the keep that placement accepts, found by walking round it.
        static bool Site(BuildingDef def, out Vector3 site, out string why)
        {
            why = "";
            for (int i = 0; i < 120; i++)
            {
                site = GameSession.I.keep.transform.position + Quaternion.Euler(0, i * 37, 0) * Vector3.forward * (12 + i % 10 * 3);
                if (TerritorySystem.Valid(site, def, out _, out why))
                    return true;
            }
            site = default;
            return false;
        }

        static int Army()
        {
            int n = 0;
            foreach (var u in Unit.All)
                n += u && u.faction == Faction.Player && u.Soldier ? 1 : 0;
            return n;
        }

        // The checks run on the first level (The First Frontier) and find their places from the scene: the keep,
        // the two posts, the bridge and the den, so hand edits of the map keep them valid.
        IEnumerator Run()
        {
            var g = GameSession.I;
            var level = Level.I;
            var pineward = g.posts[0];
            var eastwatch = g.posts[1];
            var keep = g.keep.transform.position;
            var soldiers = new List<Unit>();
            var workers = new List<WorkerAgent>();
            TradeRoute route = null;
            foreach (var u in Unit.All)
            {
                if (u.faction == Faction.Player && u.Soldier)
                    soldiers.Add(u);
                if (u.faction == Faction.Player && u.kind == UnitKind.Worker)
                    workers.Add(u.GetComponent<WorkerAgent>());
                if (u.kind == UnitKind.Wagon)
                    route = u.GetComponent<TradeRoute>();
            }
            Check(
                level && soldiers.Count >= 8 && workers.Count >= 4 && route && eastwatch.store.owner == Faction.Enemy,
                "Level opens with the vanguard, workers, caravan and an Ashen-held post"
            );
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue),
                max = new Vector2(float.MinValue, float.MinValue);
            foreach (var w in workers)
            {
                var p = UnityEngine.Camera.main.WorldToScreenPoint(w.transform.position);
                var xy = new Vector2(p.x, Screen.height - p.y);
                min = Vector2.Min(min, xy);
                max = Vector2.Max(max, xy);
            }
            SelectionController.I.BeginSelection(min - Vector2.one * 10);
            SelectionController.I.EndSelection(max + Vector2.one * 10, false);
            Check(SelectionController.I.selected.Count == workers.Count, "Drag rectangle selects all the workers");
            SelectionController.I.Clear();

            // The river is crossed only by the bridge, whose deck carries walkers above the water.
            var bridge = Bridge.All[0];
            var west = Open(bridge.transform.TransformPoint(new Vector3(0, 0, -bridge.half.y - 14)) + Vector3.forward * 18);
            var east = Open(bridge.transform.TransformPoint(new Vector3(0, 0, bridge.half.y + 14)) + Vector3.back * 18);
            var path = NavGrid.I.Path(west, east);
            bool dry = path != null,
                crossed = false;
            if (path != null)
                foreach (var p in path)
                {
                    crossed |= bridge.Covers(p);
                    dry &= !level.Water(p);
                }
            Check(dry && crossed, "A* crosses the river only by the bridge");
            var walker = WorldBuilder.SpawnUnit(UnitKind.Swordsman, Faction.Player, west, "Bridge walker");
            walker.Move(east);
            bool onDeck = false;
            float end = Time.time + 40;
            while (Time.time < end && Flat(walker.transform.position, east) > 2)
            {
                var at = walker.transform.position;
                float bed = level.terrain.SampleHeight(at) + level.terrain.transform.position.y;
                onDeck |= bridge.Covers(at) && bed < level.waterLevel && at.y > level.waterLevel + .5f;
                yield return null;
            }
            Check(onDeck && Flat(walker.transform.position, east) <= 2, "A soldier walks over the bridge deck, above the water");
            walker.gameObject.SetActive(false);
            Destroy(walker.gameObject);

            foreach (var u in soldiers)
                u.Move(pineward.transform.position + new Vector3(UnityEngine.Random.Range(-3f, 3f), 0, UnityEngine.Random.Range(-3f, 3f)));
            yield return Until(() => pineward.store.owner == Faction.Player, 60);
            Check(pineward.store.owner == Faction.Player, "Soldiers walk to the flag and capture Pineward");
            yield return Until(() => g.milestones.Contains("fr_pineward"), 3);
            Check(
                g.milestones.Contains("fr_pineward") && pineward.store.GetComponent<Building>().owner == Faction.Player,
                "Story: taking Pineward completes the first objective and the post's store changes hands"
            );
            var contest = WorldBuilder.SpawnUnit(UnitKind.Swordsman, Faction.Enemy, pineward.transform.position, "Contesting fixture");
            pineward.progress = .3f;
            pineward.Tick(.5f);
            Check(pineward.contested && Mathf.Abs(pineward.progress - .3f) < .001f, "Opposing soldiers freeze contested capture progress");
            contest.gameObject.SetActive(false);
            Destroy(contest.gameObject);
            pineward.progress = 0;
            yield return null;

            Check(
                !TerritorySystem.Valid(g.den, out _, out var outside) && outside == Loc.T("pl.outside"),
                "Building rejected outside territory"
            );
            BuildingDef Def(string id) => Array.Find(level.buildings, d => d && d.id == id);
            var houseDef = Def("house");
            bool canBuild = Site(houseDef, out var site, out var why);
            Check(canBuild, "Valid house site inside the keep's territory: " + why);
            int room = Building.Housing(Faction.Player);
            float radius = g.keep.radius;
            Building house = null;
            if (canBuild && g.keep.Spend(houseDef.wood, houseDef.stone, houseDef.food))
            {
                house = BuildingPlacement.Found(houseDef, site);
                workers[2].Build(house);
                workers[3].Build(house);
            }
            yield return Until(() => house && house.Finished, 60);
            Check(
                house && house.Finished && Building.Housing(Faction.Player) == room + houseDef.housing && g.keep.radius == radius,
                "Workers raise a house: room for five more, territory unchanged"
            );

            // Pinewood timber goes to Pineward's own store; the caravan hauls it home.
            var tree = Forest.I.Stand(pineward.store.Dock, 40);
            int keepWood = g.keep.wood;
            workers[0].Gather(tree);
            workers[1].Gather(tree);
            yield return Until(() => pineward.store.wood >= 16, 80);
            Check(
                tree && pineward.store.wood >= 16,
                "Workers fell a Pinewood tree and deposit at Pineward"
                    + (tree ? " (" + pineward.store.wood + " wood, tree " + Flat(tree.transform.position, pineward.store.Dock).ToString("0") + " m from the store, workers " + workers[0].state + ", " + workers[1].state + ")" : " (no tree)")
            );
            Check(g.keep.wood == keepWood, "A post keeps its own stock: the harvest does not reach the town");
            route.SetRoute(pineward.store, g.keep);
            yield return Until(() => route.Delivered > 0, 120);
            Check(route.Delivered > 0 && g.keep.wood > keepWood, "Caravan hauls the post's timber to the keep");
            yield return Until(() => g.milestones.Contains("fr_caravan"), 3);
            Check(
                g.milestones.Contains("fr_timber") && g.milestones.Contains("fr_caravan"),
                "Story: the timber and caravan objectives follow in order"
            );
            route.Toggle();
            foreach (var w in workers)
                w.Cancel();
            int reservedWood = pineward.store.wood;
            pineward.store.wood = 0;
            route.SetRoute(pineward.store, g.keep);
            yield return Until(() => route.state == "ts.Waiting" && route.resource == ResourceKind.Wood, 60);
            Check(
                route.state == "ts.Waiting" && route.resource == ResourceKind.Wood && route.cargo == 0,
                "Empty source makes caravan wait without creating cargo"
            );
            pineward.store.wood = reservedWood + 8;
            yield return Until(() => route.cargo > 0, 5);
            Check(route.cargo > 0, "Caravan resumes loading when source receives stock");
            var guard = WorldBuilder.SpawnUnit(UnitKind.Swordsman, Faction.Player, Open(route.transform.position + new Vector3(-14, 0, 0)), "Verification escort");
            guard.GetComponent<EscortOrder>().wagon = route.GetComponent<Unit>();
            yield return Until(() => Flat(guard.transform.position, route.transform.position) < 6, 15);
            Check(Flat(guard.transform.position, route.transform.position) < 6, "Escort order makes a swordsman follow the caravan");
            guard.gameObject.SetActive(false);
            Destroy(guard.gameObject);
            route.Toggle();

            // Barracks train soldiers from the town stock.
            var barracksDef = Def("barracks");
            Building barracks = null;
            if (Site(barracksDef, out var yard, out _))
            {
                barracks = BuildingPlacement.Found(barracksDef, yard);
                barracks.progress = 1;
                barracks.health = barracksDef.health;
                barracks.Refresh();
            }
            int army = Army();
            string refused = barracks ? barracks.Train(UnitKind.Swordsman) : "no site";
            yield return Until(() => Army() > army, 40);
            Check(refused == null && Army() > army, "Barracks train a swordsman from the town stock" + (refused == null ? "" : " (" + refused + ")"));

            // Actual melee between two units near the den, followed by ecological tick and physical cleanup.
            var arena = Open(g.den + (keep - g.den).normalized * 30);
            var ally = WorldBuilder.SpawnUnit(UnitKind.Swordsman, Faction.Player, arena, "Verification defender");
            var enemy = WorldBuilder.SpawnUnit(UnitKind.Swordsman, Faction.Enemy, Open(arena + Vector3.right * 2), "Verification raider");
            enemy.health = 10;
            ally.GetComponent<CombatAgent>().Attack(enemy);
            int corpsesBefore = CorpseSystem.I.remains.Count;
            yield return Until(() => CorpseSystem.I.remains.Count > corpsesBefore, 10);
            Check(CorpseSystem.I.remains.Count > corpsesBefore, "Melee damage kills unit and leaves persistent corpse");
            var second = WorldBuilder.SpawnUnit(UnitKind.Swordsman, Faction.Enemy, Open(arena + Vector3.forward), "Second raider");
            second.Damage(999);
            yield return new WaitForSeconds(g.config.scentDelay + g.config.ecologyInterval + 2);
            Check(GetComponent<EcologySystem>().wolvesHunting, "Aged remains attract existing wolves from den");
            bool moved = false;
            foreach (var u in Unit.All)
                if (u.kind == UnitKind.Wolf && Flat(u.transform.position, g.den) > 9)
                    moved = true;
            yield return new WaitForSeconds(5);
            foreach (var u in Unit.All)
                if (u.kind == UnitKind.Wolf && Flat(u.transform.position, g.den) > 9)
                    moved = true;
            Check(moved, "Wolves travel physically away from forest den");
            var cleanTarget = CorpseSystem.I.remains[CorpseSystem.I.remains.Count - 1];
            var cleaner = WorldBuilder.SpawnUnit(UnitKind.Worker, Faction.Player, Open(cleanTarget.transform.position + Vector3.left * 2), "Verification cleaner");
            cleaner.health = 10000;
            cleaner.GetComponent<WorkerAgent>().Clean(cleanTarget, CorpseAction.Bury);
            yield return Until(() => cleanTarget.state == RemainsState.Buried, 15);
            Check(cleanTarget.state == RemainsState.Buried && cleanTarget.Influence == 0, "Worker reaches body and buries it, removing scent");
            var worker = cleaner.GetComponent<WorkerAgent>();
            foreach (var action in new[] { CorpseAction.Burn, CorpseAction.Hide })
            {
                var victim = WorldBuilder.SpawnUnit(UnitKind.Swordsman, Faction.Enemy, Open(cleaner.transform.position + Vector3.forward * 4), "Verification body");
                var body = CorpseSystem.I.Create(victim);
                Destroy(victim.gameObject);
                worker.Clean(body, action);
                var expected = action == CorpseAction.Burn ? RemainsState.Burned : RemainsState.Hidden;
                yield return Until(() => body.state == expected, 15);
                Check(
                    body.state == expected && body.Influence == (action == CorpseAction.Burn ? 0 : .25f),
                    "Worker " + action.ToString().ToLower() + "s body with matching scent"
                );
            }
            var carryVictim = WorldBuilder.SpawnUnit(UnitKind.Swordsman, Faction.Enemy, Open(cleaner.transform.position + Vector3.back * 4), "Carried body");
            var carried = CorpseSystem.I.Create(carryVictim);
            Destroy(carryVictim.gameObject);
            worker.Clean(carried, CorpseAction.Carry);
            yield return Until(() => carried.state == RemainsState.Carried, 15);
            var dropAt = Open(cleaner.transform.position + new Vector3(-8, 0, 0));
            cleaner.Motor.Go(dropAt);
            yield return Until(() => Flat(cleaner.transform.position, dropAt) < 2, 15);
            worker.DropBody();
            Check(
                carried.state == RemainsState.Exposed && !carried.claimed && Flat(carried.transform.position, dropAt) < 4,
                "Worker carries body to a new place and drops it"
            );
            Check(g.milestones.Contains("cleanup"), "Tending the fallen marks the cleanup milestone the story waits for");
            cleaner.gameObject.SetActive(false);
            Destroy(cleaner.gameObject);
            int oldWood = pineward.store.wood;
            pineward.store.wood = 0;
            Check(!pineward.store.Spend(1, 0) && pineward.store.wood == 0, "Insufficient local stock rejects spending without underflow");
            pineward.store.wood = oldWood;

            // The Ashen take back an unguarded post, and the caravan stops.
            foreach (var s in soldiers)
                if (s)
                    s.Move(Open(keep + Vector3.back * 26));
            yield return new WaitForSeconds(14);
            var captor = WorldBuilder.SpawnUnit(UnitKind.Swordsman, Faction.Enemy, pineward.transform.position, "Recapture fixture");
            captor.health = 10000;
            captor.GetComponent<CombatAgent>().enabled = false; // Hold this test soldier on the flag instead of chasing nearby workers.
            route.SetRoute(pineward.store, g.keep);
            yield return Until(() => pineward.store.owner == Faction.Enemy, 25);
            Check(pineward.store.owner == Faction.Enemy, "Enemy physically recaptures a player-owned post");
            yield return new WaitForSeconds(.5f);
            Check(route.paused, "Loss of post suspends caravan route");
            captor.gameObject.SetActive(false);
            Destroy(captor.gameObject);
            pineward.store.owner = Faction.Player;
            pineward.ShowOwner();
            route.cargo = 20;
            route.carriedResource = ResourceKind.Wood;
            var wreck = route.transform.position;
            route.GetComponent<Unit>().Damage(999);
            yield return null;
            bool salvage = false;
            foreach (var n in FindObjectsByType<ResourceNode>())
                if (n.name == "Salvage" && n.remaining == 10 && Flat(n.transform.position, wreck) < 1)
                    salvage = true;
            Check(salvage, "Destroyed caravan drops half of its cargo as recoverable resource");

            // Enclose a walkable target with dynamic obstacles: no route must cross them.
            var barriers = new List<GameObject>();
            var center = Open(keep + new Vector3(12, 0, -44));
            for (int i = 0; i < 4; i++)
            {
                var b = new GameObject("Test blockade");
                b.transform.position = center + (i < 2 ? new Vector3(i == 0 ? -6 : 6, 0, 0) : new Vector3(0, 0, i == 2 ? -6 : 6));
                var footprint = b.AddComponent<Building>();
                footprint.footprint = i < 2 ? new Vector2(2, 16) : new Vector2(16, 2);
                barriers.Add(b);
            }
            NavGrid.I.Rebuild();
            var outsideRing = Open(center + new Vector3(-14, 0, 0));
            Check(NavGrid.I.Path(outsideRing, center) == null, "Fully blocked route returns no path");
            foreach (var b in barriers)
                Destroy(b);
            yield return null;
            NavGrid.I.Rebuild();
            Check(NavGrid.I.Path(outsideRing, center) != null, "Route recovers after removing blockade");

            // Attack move: a soldier marching past an enemy turns to fight it, then walks on to its goal.
            var start = Open(keep + new Vector3(-30, 0, -46));
            var marcher = WorldBuilder.SpawnUnit(UnitKind.Swordsman, Faction.Player, start, "Attack-move fixture");
            marcher.health = 10000;
            var straggler = WorldBuilder.SpawnUnit(UnitKind.Swordsman, Faction.Enemy, Open(start + new Vector3(10, 0, 3)), "Straggler");
            straggler.health = 20;
            straggler.GetComponent<CombatAgent>().enabled = false;
            var marchGoal = Open(start + new Vector3(20, 0, 0));
            marcher.Move(marchGoal, true);
            yield return Until(() => !straggler, 20);
            bool fought = !straggler;
            // arrived, not just close: a Shift order given during the last steps queues behind them
            yield return Until(() => marcher.Motor.Arrived && Flat(marcher.transform.position, marchGoal) < 1.5f, 20);
            Check(fought && Flat(marcher.transform.position, marchGoal) < 1.5f, "Attack move fights an enemy met on the way, then reaches its goal");
            var firstPoint = Open(marchGoal + new Vector3(0, 0, -6));
            var secondPoint = Open(firstPoint + new Vector3(-6, 0, 0));
            marcher.Queue(firstPoint, false);
            marcher.Queue(secondPoint, false);
            int queuedCount = marcher.waypoints.Count;
            bool queued = queuedCount == 1;
            yield return Until(() => Flat(marcher.transform.position, secondPoint) < 1.5f, 20);
            Check(
                queued && marcher.waypoints.Count == 0 && Flat(marcher.transform.position, secondPoint) < 1.5f,
                "Shift queue walks its points in order" + (queued ? "" : " (queued " + queuedCount + ")")
            );

            // Orders that point at other things survive the snapshot through stable ids.
            var near = Open(keep + new Vector3(20, 0, -58));
            var hunter = WorldBuilder.SpawnUnit(UnitKind.Swordsman, Faction.Player, near, "Order fixture");
            var quarry = WorldBuilder.SpawnUnit(UnitKind.Swordsman, Faction.Enemy, Open(near + new Vector3(12, 0, 0)), "Order quarry");
            quarry.GetComponent<CombatAgent>().enabled = false;
            hunter.GetComponent<CombatAgent>().Attack(quarry);
            hunter.waypoints.Add(new Waypoint { at = Open(near + new Vector3(-4, 0, 4)), attack = true });
            var bearer = WorldBuilder.SpawnUnit(UnitKind.Worker, Faction.Player, Open(near + new Vector3(4, 0, -4)), "Bearer fixture");
            var load = CorpseSystem.I.Create(UnitKind.Swordsman, Faction.Enemy, bearer.transform.position);
            bearer.GetComponent<WorkerAgent>().Clean(load, CorpseAction.Carry);
            load.Apply(CorpseAction.Carry);
            SelectionController.I.Clear();
            SelectionController.I.Select(hunter);
            SelectionController.I.Select(bearer);
            SelectionController.I.Assign(7);
            int hunterId = hunter.id,
                quarryId = quarry.id,
                bearerId = bearer.id,
                loadId = load.id;

            // Snapshot survives JSON, and applying it restores stocks, ownership, units and remains in place.
            var snapshot = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(SaveSystem.Capture()));
            int units = snapshot.units.Count,
                remains = snapshot.corpses.Count,
                keepWood2 = g.keep.wood;
            g.keep.wood += 500;
            pineward.store.owner = Faction.Enemy;
            WorldBuilder.SpawnUnit(UnitKind.Wolf, Faction.Wildlife, Open(keep + new Vector3(0, 0, -40)), "Stray wolf");
            SaveSystem.Apply(snapshot);
            yield return null;
            Check(
                g.keep.wood == keepWood2
                    && pineward.store.owner == Faction.Player
                    && Unit.All.Count == units
                    && CorpseSystem.I.remains.Count == remains,
                "Save snapshot restores stocks, ownership, units and remains"
            );
            var hunterBack = Unit.Find(hunterId);
            var bearerBack = Unit.Find(bearerId);
            var fight = hunterBack ? hunterBack.GetComponent<CombatAgent>() : null;
            var job = bearerBack ? bearerBack.GetComponent<WorkerAgent>() : null;
            var group = SelectionController.I.groups[7];
            Check(
                fight && fight.target && fight.target.id == quarryId && fight.commanded
                    && hunterBack.waypoints.Count == 1 && hunterBack.waypoints[0].attack
                    && job && job.corpse && job.corpse.id == loadId && job.corpse.state == RemainsState.Carried
                    && group != null && group.Count == 2 && group.Contains(hunterBack) && group.Contains(bearerBack),
                "Save keeps unit ids: attack target, Shift queue, carried body and control group come back"
            );
        }
    }
}
