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

        IEnumerator Run()
        {
            var g = GameSession.I;
            var post = g.posts[0];
            var soldiers = new List<Unit>();
            var workers = new List<WorkerAgent>();
            TradeRoute route = null;
            foreach (var u in Unit.All)
            {
                if (u.faction == Faction.Player && u.kind == UnitKind.Swordsman)
                    soldiers.Add(u);
                if (u.faction == Faction.Player && u.kind == UnitKind.Worker)
                    workers.Add(u.GetComponent<WorkerAgent>());
                if (u.kind == UnitKind.Wagon)
                    route = u.GetComponent<TradeRoute>();
            }
            Check(
                soldiers.Count == 8 && workers.Count == 4 && route,
                "Scene contains initial army, workers and wagon"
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
            Check(
                SelectionController.I.selected.Count == 4,
                "Drag rectangle selects all four workers"
            );
            SelectionController.I.Clear();
            var path = NavGrid.I.Path(new Vector3(-1, 0, 20), new Vector3(20, 0, 20));
            bool bridge = path != null;
            bool crossed = false;
            if (path != null)
                foreach (var p in path)
                {
                    bridge &= !NavGrid.River(p);
                    if (p.x > 5 && p.x < 13 && Mathf.Abs(p.z + 5) <= 4)
                        crossed = true;
                }
            Check(bridge && crossed, "A* crosses river exclusively through bridge");
            foreach (var u in soldiers)
                u.Move(
                    post.transform.position + new Vector3(UnityEngine.Random.Range(-3f, 3f), 0, -2)
                );
            yield return Until(() => post.store.owner == Faction.Player, 50);
            Check(
                post.store.owner == Faction.Player,
                "Soldiers walk to flag and capture neutral post"
            );
            var contest = WorldBuilder.SpawnUnit(
                UnitKind.Swordsman,
                Faction.Enemy,
                post.transform.position,
                "Contesting fixture"
            );
            post.progress = .3f;
            post.Tick(.5f);
            Check(
                post.contested && Mathf.Abs(post.progress - .3f) < .001f,
                "Opposing soldiers freeze contested capture progress"
            );
            contest.gameObject.SetActive(false);
            Destroy(contest.gameObject);
            post.progress = 0;
            yield return null;
            Check(
                !TerritorySystem.Valid(new Vector3(55, 0, -35), out _, out _),
                "Building rejected outside territory"
            );
            var buildPoint = new Vector3(-36, 0, -34);
            bool canBuild = TerritorySystem.Valid(buildPoint, out var local, out var why);
            Check(canBuild, "Valid placement inside keep territory: " + why);
            float radius = g.keep.radius;
            if (canBuild && local.Spend(50, 20))
            {
                ModelFactory.House("Verification house", buildPoint).AddComponent<Building>();
                NavGrid.I.Rebuild();
            }
            Check(g.keep.radius == radius, "Ordinary house does not extend territory");
            ResourceNode tree = null;
            float nearest = float.MaxValue;
            foreach (var n in FindObjectsByType<ResourceNode>())
            {
                float d = Vector3.Distance(n.transform.position, post.store.Dock);
                if (n.resource == ResourceKind.Wood && d < nearest)
                {
                    nearest = d;
                    tree = n;
                }
            }
            int keepBefore = g.keep.wood;
            workers[0].Gather(tree);
            workers[1].Gather(tree);
            yield return Until(() => post.store.wood >= 16, 65);
            Check(post.store.wood >= 16, "Workers harvest and physically deposit at post");
            Check(g.keep.wood == keepBefore, "Harvest does not teleport into main keep");
            route.SetRoute(post.store, g.keep);
            yield return Until(() => route.Delivered > 0, 100);
            Check(
                route.Delivered > 0 && g.keep.wood > keepBefore,
                "Caravan loads, travels and unloads at keep"
            );
            route.Toggle();
            foreach (var w in workers)
                w.Cancel();
            int reservedWood = post.store.wood;
            post.store.wood = 0;
            route.SetRoute(post.store, g.keep);
            yield return Until(() => route.state == "ts.Waiting" && route.resource == ResourceKind.Wood, 60);
            Check(
                route.state == "ts.Waiting" && route.resource == ResourceKind.Wood && route.cargo == 0,
                "Empty source makes caravan wait without creating cargo"
            );
            post.store.wood = reservedWood + 8;
            yield return Until(() => route.cargo > 0, 5);
            Check(route.cargo > 0, "Caravan resumes loading when source receives stock");
            var guard = WorldBuilder.SpawnUnit(
                UnitKind.Swordsman,
                Faction.Player,
                route.transform.position + new Vector3(-14, 0, 0),
                "Verification escort"
            );
            guard.GetComponent<EscortOrder>().wagon = route.GetComponent<Unit>();
            yield return Until(
                () => Vector3.Distance(guard.transform.position, route.transform.position) < 6,
                15
            );
            Check(
                Vector3.Distance(guard.transform.position, route.transform.position) < 6,
                "Escort order makes a swordsman follow the caravan"
            );
            guard.gameObject.SetActive(false);
            Destroy(guard.gameObject);
            route.Toggle();
            // Actual melee between two units, followed by ecological tick and physical cleanup.
            var ally = WorldBuilder.SpawnUnit(
                UnitKind.Swordsman,
                Faction.Player,
                new Vector3(25, 0, 21),
                "Verification defender"
            );
            var enemy = WorldBuilder.SpawnUnit(
                UnitKind.Swordsman,
                Faction.Enemy,
                new Vector3(27, 0, 21),
                "Verification raider"
            );
            enemy.health = 10;
            ally.GetComponent<CombatAgent>().Attack(enemy);
            int corpsesBefore = CorpseSystem.I.remains.Count;
            yield return Until(() => CorpseSystem.I.remains.Count > corpsesBefore, 10);
            Check(
                CorpseSystem.I.remains.Count > corpsesBefore,
                "Melee damage kills unit and leaves persistent corpse"
            );
            var second = WorldBuilder.SpawnUnit(
                UnitKind.Swordsman,
                Faction.Enemy,
                new Vector3(25, 0, 22),
                "Second raider"
            );
            second.Damage(999);
            yield return new WaitForSeconds(g.config.scentDelay + g.config.ecologyInterval + 2);
            Check(
                GetComponent<EcologySystem>().wolvesHunting,
                "Aged remains attract existing wolves from den"
            );
            bool moved = false;
            foreach (var u in Unit.All)
                if (u.kind == UnitKind.Wolf && Vector3.Distance(u.transform.position, g.den) > 9)
                    moved = true;
            yield return new WaitForSeconds(5);
            foreach (var u in Unit.All)
                if (u.kind == UnitKind.Wolf && Vector3.Distance(u.transform.position, g.den) > 9)
                    moved = true;
            Check(moved, "Wolves travel physically away from forest den");
            var cleanTarget = CorpseSystem.I.remains[CorpseSystem.I.remains.Count - 1];
            var cleaner = WorldBuilder.SpawnUnit(
                UnitKind.Worker,
                Faction.Player,
                cleanTarget.transform.position + Vector3.left * 2,
                "Verification cleaner"
            );
            cleaner.health = 10000;
            cleaner.GetComponent<WorkerAgent>().Clean(cleanTarget, CorpseAction.Bury);
            yield return Until(() => cleanTarget.state == RemainsState.Buried, 15);
            Check(
                cleanTarget.state == RemainsState.Buried && cleanTarget.Influence == 0,
                "Worker reaches body and buries it, removing scent"
            );
            var worker = cleaner.GetComponent<WorkerAgent>();
            foreach (var action in new[] { CorpseAction.Burn, CorpseAction.Hide })
            {
                var victim = WorldBuilder.SpawnUnit(
                    UnitKind.Swordsman,
                    Faction.Enemy,
                    cleaner.transform.position + Vector3.forward * 4,
                    "Verification body"
                );
                var body = CorpseSystem.I.Create(victim);
                Destroy(victim.gameObject);
                worker.Clean(body, action);
                var expected =
                    action == CorpseAction.Burn ? RemainsState.Burned : RemainsState.Hidden;
                yield return Until(() => body.state == expected, 15);
                Check(
                    body.state == expected
                        && body.Influence == (action == CorpseAction.Burn ? 0 : .25f),
                    "Worker " + action.ToString().ToLower() + "s body with matching scent"
                );
            }
            var carryVictim = WorldBuilder.SpawnUnit(
                UnitKind.Swordsman,
                Faction.Enemy,
                cleaner.transform.position + Vector3.back * 4,
                "Carried body"
            );
            var carried = CorpseSystem.I.Create(carryVictim);
            Destroy(carryVictim.gameObject);
            worker.Clean(carried, CorpseAction.Carry);
            yield return Until(() => carried.state == RemainsState.Carried, 15);
            var dropAt = cleaner.transform.position + new Vector3(-8, 0, 0);
            cleaner.Motor.Go(dropAt);
            yield return Until(
                () => Vector3.Distance(cleaner.transform.position, dropAt) < 2,
                15
            );
            worker.DropBody();
            Check(
                carried.state == RemainsState.Exposed
                    && !carried.claimed
                    && Vector3.Distance(carried.transform.position, dropAt) < 4,
                "Worker carries body to a new place and drops it"
            );
            Destroy(cleaner.gameObject);
            int oldWood = post.store.wood;
            post.store.wood = 0;
            Check(
                !post.store.Spend(1, 0) && post.store.wood == 0,
                "Insufficient local stock rejects spending without underflow"
            );
            post.store.wood = oldWood;
            foreach (var s in soldiers)
                if (s)
                    s.Move(new Vector3(-25, 0, -4));
            yield return new WaitForSeconds(14);
            var captor = WorldBuilder.SpawnUnit(
                UnitKind.Swordsman,
                Faction.Enemy,
                post.transform.position,
                "Recapture fixture"
            );
            captor.health = 10000;
            captor.GetComponent<CombatAgent>().enabled = false; // Hold this test soldier on the flag instead of chasing nearby workers.
            route.SetRoute(post.store, g.keep);
            yield return Until(() => post.store.owner == Faction.Enemy, 25);
            Check(
                post.store.owner == Faction.Enemy,
                "Enemy physically recaptures a player-owned post"
            );
            yield return new WaitForSeconds(.5f);
            Check(route.paused, "Loss of post suspends caravan route");
            captor.gameObject.SetActive(false);
            Destroy(captor.gameObject);
            post.store.owner = Faction.Player;
            route.cargo = 20;
            route.carriedResource = ResourceKind.Wood;
            var wreck = route.transform.position;
            route.GetComponent<Unit>().Damage(999);
            yield return null;
            bool salvage = false;
            foreach (var n in FindObjectsByType<ResourceNode>())
                if (
                    n.name == "Salvage"
                    && n.remaining == 10
                    && Vector3.Distance(n.transform.position, wreck) < 1
                )
                    salvage = true;
            Check(salvage, "Destroyed caravan drops half of its cargo as recoverable resource");
            // Enclose a walkable target with dynamic obstacles: no route must cross them.
            var barriers = new List<GameObject>();
            Vector3 center = new Vector3(48, 0, -20);
            for (int i = 0; i < 4; i++)
            {
                var b = new GameObject("Test blockade");
                b.transform.position =
                    center
                    + (
                        i < 2
                            ? new Vector3(i == 0 ? -6 : 6, 0, 0)
                            : new Vector3(0, 0, i == 2 ? -6 : 6)
                    );
                var footprint = b.AddComponent<Building>();
                footprint.footprint = i < 2 ? new Vector2(2, 16) : new Vector2(16, 2);
                barriers.Add(b);
            }
            NavGrid.I.Rebuild();
            Check(
                NavGrid.I.Path(new Vector3(35, 0, -20), center) == null,
                "Fully blocked route returns no path"
            );
            foreach (var b in barriers)
                Destroy(b);
            yield return null;
            NavGrid.I.Rebuild();
            Check(
                NavGrid.I.Path(new Vector3(35, 0, -20), center) != null,
                "Route recovers after removing blockade"
            );

            // Attack move: a soldier marching past an enemy turns to fight it, then walks on to its goal.
            var marcher = WorldBuilder.SpawnUnit(UnitKind.Swordsman, Faction.Player, new Vector3(30, 0, -30), "Attack-move fixture");
            marcher.health = 10000;
            var straggler = WorldBuilder.SpawnUnit(UnitKind.Swordsman, Faction.Enemy, new Vector3(40, 0, -27), "Straggler");
            straggler.health = 20;
            straggler.GetComponent<CombatAgent>().enabled = false;
            var marchGoal = new Vector3(50, 0, -30);
            marcher.Move(marchGoal, true);
            yield return Until(() => !straggler, 20);
            bool fought = !straggler;
            // arrived, not just close: a Shift order given during the last steps queues behind them
            yield return Until(() => marcher.Motor.Arrived && Vector3.Distance(marcher.transform.position, marchGoal) < 1.5f, 20);
            Check(
                fought && Vector3.Distance(marcher.transform.position, marchGoal) < 1.5f,
                "Attack move fights an enemy met on the way, then reaches its goal"
            );
            var firstPoint = marchGoal + new Vector3(0, 0, -6);
            var secondPoint = firstPoint + new Vector3(-6, 0, 0);
            marcher.Queue(firstPoint, false);
            marcher.Queue(secondPoint, false);
            int queuedCount = marcher.waypoints.Count;
            bool queued = queuedCount == 1;
            yield return Until(() => Vector3.Distance(marcher.transform.position, secondPoint) < 1.5f, 20);
            Check(
                queued && marcher.waypoints.Count == 0 && Vector3.Distance(marcher.transform.position, secondPoint) < 1.5f,
                "Shift queue walks its points in order"
                    + (queued ? "" : " (queued " + queuedCount + ")")
            );

            // Orders that point at other things survive the snapshot through stable ids.
            var hunter = WorldBuilder.SpawnUnit(UnitKind.Swordsman, Faction.Player, new Vector3(30, 0, -40), "Order fixture");
            var quarry = WorldBuilder.SpawnUnit(UnitKind.Swordsman, Faction.Enemy, new Vector3(42, 0, -40), "Order quarry");
            quarry.GetComponent<CombatAgent>().enabled = false;
            hunter.GetComponent<CombatAgent>().Attack(quarry);
            hunter.waypoints.Add(new Waypoint { at = new Vector3(26, 0, -36), attack = true });
            var bearer = WorldBuilder.SpawnUnit(UnitKind.Worker, Faction.Player, new Vector3(34, 0, -44), "Bearer fixture");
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
                keepWood = g.keep.wood;
            g.keep.wood += 500;
            post.store.owner = Faction.Enemy;
            WorldBuilder.SpawnUnit(UnitKind.Wolf, Faction.Wildlife, new Vector3(0, 0, 30), "Stray wolf");
            SaveSystem.Apply(snapshot);
            yield return null;
            Check(
                g.keep.wood == keepWood
                    && post.store.owner == Faction.Player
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
