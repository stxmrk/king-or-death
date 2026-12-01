using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KingOrDeath.Tests
{
    // Pure-logic checks. AddComponent in edit mode skips Awake/OnEnable, so setup calls what Awake would.
    public class SimulationTests
    {
        NavGrid grid;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            grid = new GameObject("Nav").AddComponent<NavGrid>();
            NavGrid.I = grid;
            grid.Rebuild();
        }

        static ResourceStore Store(Vector3 p, float radius, int wood = 100, int stone = 50)
        {
            var s = new GameObject("Store").AddComponent<ResourceStore>();
            s.transform.position = p;
            s.title = "Keep";
            s.radius = radius;
            s.wood = wood;
            s.stone = stone;
            return s;
        }

        [Test]
        public void PathAcrossRiverUsesBridgeAndNeverCutsCorners()
        {
            var path = grid.Path(new Vector3(-20, 0, 20), new Vector3(30, 0, 20));
            Assert.IsNotNull(path);
            Assert.IsTrue(path.Exists(p => p.x > 5 && p.x < 13 && Mathf.Abs(p.z + 5) <= 4));
            for (int i = 0; i < path.Count; i++)
            {
                Assert.IsFalse(NavGrid.River(path[i]), "path enters river at " + path[i]);
                if (i == 0)
                    continue;
                var a = NavGrid.CellAt(path[i - 1]);
                var d = NavGrid.CellAt(path[i]) - a;
                Assert.LessOrEqual(Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y)), 1);
                if (d.x != 0 && d.y != 0)
                {
                    Assert.IsTrue(grid.Walkable(a + new Vector2Int(d.x, 0)));
                    Assert.IsTrue(grid.Walkable(a + new Vector2Int(0, d.y)));
                }
            }
        }

        [Test]
        public void BlockedBridgeLeavesNoPath()
        {
            grid.Block(new Vector3(9, 0, -5), new Vector2(10, 10));
            Assert.IsNull(grid.Path(new Vector3(-20, 0, 20), new Vector3(30, 0, 20)));
        }

        // A gate opens a wall to its owner only; others find no way, or with a partial path stop at the wall.
        [Test]
        public void GateLetsOnlyItsOwnerThrough()
        {
            float wall = NavGrid.Center(NavGrid.CellAt(new Vector3(-31, 0, 0))).x;
            grid.Block(new Vector3(wall, 0, 0), new Vector2(1.9f, 200));
            grid.Block(NavGrid.Center(NavGrid.CellAt(new Vector3(wall, 0, 1))), new Vector2(1.9f, 1.9f), 0, Faction.Player);
            Vector3 from = new Vector3(-50, 0, 1),
                to = new Vector3(-10, 0, 1);
            Assert.IsNotNull(grid.Path(from, to, Faction.Player));
            Assert.IsNull(grid.Path(from, to, Faction.Enemy));
            var stop = grid.Path(from, to, Faction.Enemy, true);
            Assert.IsNotNull(stop);
            Assert.Less(stop[stop.Count - 1].x, wall);
            // a one-cell piece blocks exactly one cell
            Assert.IsTrue(grid.Walkable(new Vector3(wall - NavGrid.Cell, 0, 30)));
            Assert.IsTrue(grid.Walkable(new Vector3(wall + NavGrid.Cell, 0, 30)));
        }

        // A path to a blocked cell (a tree trunk) ends on the open neighbour nearest the target, not a far corner.
        [Test]
        public void PathToBlockedCellEndsBesideIt()
        {
            var target = NavGrid.Center(NavGrid.CellAt(new Vector3(-30, 0, 30)));
            grid.Block(target, new Vector2(.5f, .5f));
            var path = grid.Path(new Vector3(-50, 0, 30), target + new Vector3(.8f, 0, .9f));
            Assert.IsNotNull(path);
            var last = path[path.Count - 1];
            Assert.LessOrEqual(new Vector2(last.x - target.x, last.z - target.z).magnitude, NavGrid.Cell + .01f);
        }

        [TestCase(1)]
        [TestCase(5)]
        [TestCase(8)]
        [TestCase(30)]
        public void FormationIsCentredAndDistinct(int count)
        {
            var sum = Vector3.zero;
            var seen = new System.Collections.Generic.HashSet<Vector3>();
            for (int i = 0; i < count; i++)
            {
                var o = SelectionController.FormationOffset(i, count);
                sum += o;
                Assert.IsTrue(seen.Add(o), "duplicate slot " + o);
                Assert.LessOrEqual(o.magnitude, Mathf.Sqrt(count) * 1.8f);
            }
            // Partial last row skews the mean slightly, never by more than half a row.
            Assert.LessOrEqual((sum / count).magnitude, .9f);
        }

        [Test]
        public void StoreTakeClampsAndSpendIsAtomic()
        {
            var s = Store(Vector3.zero, 10, wood: 30, stone: 5);
            Assert.AreEqual(30, s.Take(ResourceKind.Wood, 100));
            Assert.AreEqual(0, s.Take(ResourceKind.Stone, -4));
            s.Add(ResourceKind.Stone, -10);
            Assert.AreEqual(5, s.stone);
            s.wood = 60;
            Assert.IsFalse(s.Spend(50, 20));
            Assert.AreEqual(60, s.wood, "failed spend must not deduct");
            Assert.IsTrue(s.Spend(50, 5));
            Assert.AreEqual((10, 0), (s.wood, s.stone));
        }

        [Test]
        public void PlacementValidInsideOwnTerritory()
        {
            var keep = Store(new Vector3(-30, 0, 20), 24);
            Assert.IsTrue(TerritorySystem.Valid(new Vector3(-30, 0, 26), out var store, out _));
            Assert.AreSame(keep, store);
        }

        [Test]
        public void PlacementRejectsOutsideEnemyRoadBuildingsAndPoverty()
        {
            var keep = Store(new Vector3(-30, 0, 20), 30);
            Assert.IsFalse(TerritorySystem.Valid(new Vector3(30, 0, 30), out _, out var r));
            Assert.AreEqual(Loc.T("pl.outside"), r);

            Assert.IsFalse(TerritorySystem.Valid(new Vector3(-30, 0, -1), out _, out r));
            Assert.AreEqual(Loc.T("pl.blocked"), r);

            var b = new GameObject("House").AddComponent<Building>();
            b.transform.position = new Vector3(-30, 0, 30);
            Assert.IsFalse(TerritorySystem.Valid(new Vector3(-30, 0, 26), out _, out r));
            Assert.AreEqual(Loc.T("pl.blocked"), r);
            Object.DestroyImmediate(b.gameObject);

            keep.wood = 49;
            Assert.IsFalse(TerritorySystem.Valid(new Vector3(-30, 0, 26), out _, out r));
            StringAssert.StartsWith(Loc.T("pl.cost").Split(new[] { "{0}" }, System.StringSplitOptions.None)[0], r);

            keep.wood = 100;
            keep.owner = Faction.Enemy;
            Assert.IsFalse(TerritorySystem.Valid(new Vector3(-30, 0, 26), out _, out r));
            Assert.AreEqual(Loc.T("pl.outside"), r);
        }

        // JsonUtility drops what it cannot serialize without an error, so check every new order field survives.
        [Test]
        public void SaveJsonKeepsOrdersAndGroups()
        {
            var data = new SaveData();
            var unit = new UnitState { id = 7, target = 9, commanded = true, aggressive = true, goal = new Vector3(1, 0, 2), moving = true, moveTo = new Vector3(3, 0, 4), corpse = 5, cleanup = CorpseAction.Carry };
            unit.waypoints.Add(new Waypoint { at = new Vector3(5, 0, 6), attack = true });
            data.units.Add(unit);
            data.corpses.Add(new CorpseState { id = 5, state = RemainsState.Carried });
            data.groups.Add(new GroupState { slot = 4, units = { 7, 8 } });

            var back = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
            var u = back.units[0];
            Assert.AreEqual((7, 9, true, true, 5, CorpseAction.Carry), (u.id, u.target, u.commanded, u.aggressive, u.corpse, u.cleanup));
            Assert.AreEqual(new Vector3(3, 0, 4), u.moveTo);
            Assert.AreEqual(1, u.waypoints.Count);
            Assert.IsTrue(u.waypoints[0].attack);
            Assert.AreEqual(RemainsState.Carried, back.corpses[0].state);
            Assert.AreEqual(4, back.groups[0].slot);
            CollectionAssert.AreEqual(new[] { 7, 8 }, back.groups[0].units);
        }

        // Edit mode skips Unity messages; the level tests call them by hand and undo the statics they set.
        static void Call(object target, string message) =>
            target.GetType().GetMethod(message, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(target, null);

        static Level MakeLevel()
        {
            var level = new GameObject("Level").AddComponent<Level>();
            level.bounds = new Rect(-128, -128, 256, 256);
            Call(level, "Awake");
            return level;
        }

        [Test]
        public void LevelGridCoversItsBoundsAndSeesStraightLines()
        {
            var level = MakeLevel();
            try
            {
                grid.Rebuild();
                Assert.AreEqual((128, 128), (NavGrid.Width, NavGrid.Height));
                var path = grid.Path(new Vector3(-120, 0, -120), new Vector3(120, 0, 120));
                Assert.IsNotNull(path);
                Assert.Less(path.Count, 130, "diagonal path should be about one cell per step");
                Assert.IsTrue(grid.Clear(new Vector3(-60, 0, 0), new Vector3(60, 0, 0)));
                var wall = new GameObject("Wall").AddComponent<Building>();
                wall.footprint = new Vector2(4, 40);
                grid.Rebuild();
                Assert.IsFalse(grid.Clear(new Vector3(-60, 0, 0), new Vector3(60, 0, 0)), "a wall breaks the straight line");
                Assert.IsNotNull(grid.Path(new Vector3(-60, 0, 0), new Vector3(60, 0, 0)), "but a path goes round it");
            }
            finally
            {
                Call(level, "OnDestroy");
                grid.Rebuild();
            }
        }

        [Test]
        public void HousingCountsOnlyFinishedBuildingsOfTheFaction()
        {
            var level = MakeLevel();
            var def = ScriptableObject.CreateInstance<BuildingDef>();
            def.housing = 5;
            var made = new System.Collections.Generic.List<Building>();
            Building Make(float progress, Faction owner)
            {
                var b = new GameObject("House").AddComponent<Building>();
                b.def = def;
                b.progress = progress;
                b.owner = owner;
                Call(b, "OnEnable");
                made.Add(b);
                return b;
            }
            try
            {
                Make(1, Faction.Player);
                Make(1, Faction.Player);
                Make(.4f, Faction.Player);
                Make(1, Faction.Enemy);
                Assert.AreEqual(10, Building.Housing(Faction.Player));
                Assert.AreEqual(5, Building.Housing(Faction.Enemy));
                made[0].queue.Add(UnitKind.Worker);
                Assert.AreEqual(1, Building.Population(Faction.Player), "units in training take room");
            }
            finally
            {
                foreach (var b in made)
                    Call(b, "OnDisable");
                Call(level, "OnDestroy");
                Object.DestroyImmediate(def);
            }
            Assert.AreEqual(int.MaxValue, Building.Housing(Faction.Player), "the tutorial has no housing limit");
        }

        [Test]
        public void IdleFighterAnswersWhoeverHitsIt()
        {
            Unit Make(Faction f)
            {
                var go = new GameObject(f.ToString());
                var u = go.AddComponent<Unit>();
                u.faction = f;
                u.health = u.maxHealth = 100;
                go.AddComponent<UnitMotor>();
                go.AddComponent<CombatAgent>();
                return u;
            }
            var guard = Make(Faction.Player);
            var archer = Make(Faction.Enemy);
            guard.Damage(5, archer);
            Assert.AreEqual(archer, guard.GetComponent<CombatAgent>().target, "out of sight but hitting us");
            var busy = Make(Faction.Player);
            var foe = Make(Faction.Enemy);
            busy.GetComponent<CombatAgent>().target = foe;
            busy.Damage(5, archer);
            Assert.AreEqual(foe, busy.GetComponent<CombatAgent>().target, "a fighter in a fight keeps its foe");
        }

        // A loaded body (no fall seen) is built from the unit's model already lying; here the tutorial's procedural one.
        [Test]
        public void RemainsLieFlatOnTheGround()
        {
            var system = new GameObject("Remains").AddComponent<CorpseSystem>();
            var body = system.Create(UnitKind.Swordsman, Faction.Enemy, new Vector3(3, 0, 4), 30);
            var box = body.GetComponent<BoxCollider>();
            float length = Mathf.Max(box.size.x, box.size.z);
            Assert.Greater(length, 1.9f, "as long as the unit was tall (about 2 m)");
            Assert.Greater(length, box.size.y * 1.4f, "lying, not standing");
            Assert.AreEqual(0, box.center.y - box.size.y / 2, .05f, "resting on the ground");
            Assert.AreEqual(30, body.transform.eulerAngles.y, .01f);
            CollectionAssert.AreEqual(new[] { body }, system.remains);
        }

        [Test]
        public void RouteEndPickerSwapsAndWaitsForBothEnds()
        {
            var keep = Store(Vector3.zero, 10);
            var post = Store(new Vector3(20, 0, 0), 10);
            var wagon = new GameObject("Wagon");
            var unit = wagon.AddComponent<Unit>();
            unit.faction = Faction.Player;
            wagon.AddComponent<UnitMotor>();
            var route = wagon.AddComponent<TradeRoute>();
            typeof(TradeRoute).GetMethod("Awake", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(route, null);

            Assert.IsTrue(route.SetEnd(post, true));
            Assert.AreEqual((post, (ResourceStore)null, true), (route.source, route.destination, route.paused));
            Assert.IsTrue(route.SetEnd(keep, false));
            Assert.AreEqual((post, keep, false), (route.source, route.destination, route.paused));
            // picking the destination as the source turns the route around
            Assert.IsTrue(route.SetEnd(keep, true));
            Assert.AreEqual((keep, post), (route.source, route.destination));
        }
    }
}
