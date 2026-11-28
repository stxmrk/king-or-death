using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace KingOrDeath.Editor
{
    // Turns the generated models (tools/model_gen.py -> Art/Models/<name>.fbx + .jpg) into the level kit:
    // materials, prefabs for buildings, units and nature, BuildingDef assets, the unit catalog and terrain layers.
    // Re-running updates the same assets in place, so scenes keep their prefab links. Building defs and catalog
    // costs are written only when created; after that they are the designer's (edit the assets).
    public static class LevelForge
    {
        const string Models = "Assets/_Game/Art/Models",
            Kit = "Assets/_Game/Prefabs/Kit",
            Defs = "Assets/_Game/ScriptableObjects/Buildings",
            Terrain = "Assets/_Game/Art/Terrain";

        // Model facing: degrees to turn the generated model so its front looks along +Z (set from the kit preview).
        public static readonly Dictionary<string, float> Yaw = new Dictionary<string, float>
        {
            ["worker"] = 0, ["swordsman"] = 0, ["archer"] = 0, ["ashen_raider"] = 0, ["wolf"] = 0, ["wagon"] = 90,
        };

        [MenuItem("KING OR DEATH/Forge level kit (prefabs, defs, catalog)")]
        public static void Forge()
        {
            controllers.Clear();
            foreach (var d in new[] { Kit, Kit + "/Buildings", Kit + "/Units", Kit + "/Nature", Defs, Models + "/Materials", "Assets/_Game/Resources" })
                Directory.CreateDirectory(d);
            AssetDatabase.Refresh();

            // buildings: id, model, footprint, cost w/s/f, seconds, health, housing, territory, hotkey, extras
            var keep = BuildingKit("keep", "keep", new Vector2(14, 14), 0, 0, 0, 60, 2500, 15, 42, KeyCode.None, d => d.trains = new[] { UnitKind.Worker });
            var house = BuildingKit("house", "house", new Vector2(6, 6), 40, 0, 0, 15, 400, 5, 0, KeyCode.Z);
            var farm = BuildingKit("farm", "farm", new Vector2(7, 7), 50, 0, 0, 20, 400, 0, 0, KeyCode.X, d =>
            {
                d.produceAmount = 8;
                d.produces = ResourceKind.Food;
                d.produceSeconds = 20;
            });
            var store = BuildingKit("storehouse", "storehouse", new Vector2(8, 8), 60, 20, 0, 25, 600, 0, 24, KeyCode.C);
            var lumber = BuildingKit("lumbermill", "lumbermill", new Vector2(7, 7), 40, 0, 0, 15, 350, 0, 14, KeyCode.V, d =>
            {
                d.onlyOne = true;
                d.accepts = ResourceKind.Wood;
            });
            var quarry = BuildingKit("quarry", "quarry", new Vector2(8, 8), 50, 0, 0, 18, 400, 0, 14, KeyCode.G, d =>
            {
                d.onlyOne = true;
                d.accepts = ResourceKind.Stone;
            });
            var barracks = BuildingKit("barracks", "barracks", new Vector2(12, 9), 120, 60, 0, 35, 900, 0, 0, KeyCode.T, d => d.trains = new[] { UnitKind.Swordsman, UnitKind.Archer });
            var tower = BuildingKit("tower", "tower", new Vector2(4, 4), 60, 80, 0, 30, 700, 0, 0, KeyCode.Y, d =>
            {
                d.range = 14;
                d.damage = 12;
                d.interval = 1.5f;
            });
            BuildingKit("ashen_hall", "ashen_hall", new Vector2(14, 14), 0, 0, 0, 60, 2200, 0, 0, KeyCode.None);
            BuildingKit("ashen_tower", "ashen_tower", new Vector2(5, 5), 0, 0, 0, 30, 800, 0, 0, KeyCode.None, d =>
            {
                d.range = 12;
                d.damage = 10;
                d.interval = 1.6f;
            });

            // units
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalog>("Assets/_Game/Resources/UnitCatalog.asset");
            bool fresh = !catalog;
            if (fresh)
            {
                catalog = ScriptableObject.CreateInstance<UnitCatalog>();
                AssetDatabase.CreateAsset(catalog, "Assets/_Game/Resources/UnitCatalog.asset");
            }
            var entries = new List<UnitCatalog.Entry>();
            void Entry(UnitKind kind, Faction faction, GameObject prefab, string title, string icon, int w, int f, float seconds)
            {
                var old = System.Array.Find(catalog.entries, e => e.kind == kind && e.faction == faction);
                var e = old ?? new UnitCatalog.Entry { kind = kind, faction = faction, title = title, icon = icon, wood = w, food = f, seconds = seconds };
                e.prefab = prefab;
                entries.Add(e);
            }
            Entry(UnitKind.Worker, Faction.Player, UnitKit("Crown_Worker", "worker", UnitKind.Worker, Faction.Player, "Frontier worker", 1.8f, Color.white), "Frontier worker", "unit_worker", 0, 50, 10);
            Entry(UnitKind.Swordsman, Faction.Player, UnitKit("Crown_Swordsman", "swordsman", UnitKind.Swordsman, Faction.Player, "Crown swordsman", 1.95f, Color.white), "Crown swordsman", "unit_swordsman", 20, 40, 15);
            Entry(UnitKind.Archer, Faction.Player, UnitKit("Crown_Archer", "archer", UnitKind.Archer, Faction.Player, "Crown archer", 1.95f, Color.white), "Crown archer", "unit_archer", 40, 30, 15);
            Entry(UnitKind.Wagon, Faction.Player, UnitKit("Crown_Wagon", "wagon", UnitKind.Wagon, Faction.Player, "Crown caravan", 2.6f, Color.white), "Crown caravan", "unit_wagon", 80, 0, 20);
            Entry(UnitKind.Swordsman, Faction.Enemy, UnitKit("Ashen_Raider", "ashen_raider", UnitKind.Swordsman, Faction.Enemy, "Ashen raider", 2.05f, Color.white), "Ashen raider", "unit_ashen", 0, 0, 15);
            Entry(UnitKind.Archer, Faction.Enemy, UnitKit("Ashen_Archer", "archer", UnitKind.Archer, Faction.Enemy, "Ashen archer", 1.95f, new Color(.62f, .42f, .38f)), "Ashen archer", "unit_ashen", 0, 0, 15);
            Entry(UnitKind.Wolf, Faction.Wildlife, UnitKit("Wolf", "wolf", UnitKind.Wolf, Faction.Wildlife, "Greyfang wolf", 1.2f, Color.white), "Greyfang wolf", "unit_wolf", 0, 0, 10);
            catalog.entries = entries.ToArray();
            EditorUtility.SetDirty(catalog);

            // nature and props
            Prop("Pine", "pine", 10, false, null);
            Prop("Oak", "oak", 8.5f, false, null);
            Prop("Boulder", "boulder", 3.2f, true, null, new Vector2(3, 3));
            Prop("RuinWall", "ruin_wall", 8, true, null, new Vector2(8, 3));
            Prop("WolfDen", "wolf_den", 9, true, null, new Vector2(8, 7));
            Prop("StoneDeposit", "stone_deposit", 6, true, n =>
            {
                n.resource = ResourceKind.Stone;
                n.remaining = 400;
                n.reach = 3.2f;
            }, new Vector2(5, 5));
            Prop("BerryBush", "berry_bush", 2.2f, false, n =>
            {
                n.resource = ResourceKind.Food;
                n.remaining = 150;
                n.reach = 1.2f;
            });

            foreach (var layer in new[] { ("grass", 12f), ("meadow", 12f), ("dirt", 10f), ("road", 6f), ("rock", 10f), ("sand", 8f), ("forest", 10f), ("field", 8f) })
                TerrainLayerFor(layer.Item1, layer.Item2);
            WaterMaterial();
            AssetDatabase.SaveAssets();
            Debug.Log("LEVEL KIT FORGED: catalog " + catalog.entries.Length + " units");
        }

        static T LoadOrCreate<T>(string path, out bool created) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            created = !asset;
            if (created)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }
            return asset;
        }

        // URP Lit with the model's painted texture, matte, so the hand-painted light reads.
        public static Material MaterialFor(string model, Color tint)
        {
            string suffix = tint == Color.white ? "" : "_tinted";
            string path = Models + "/Materials/" + model + suffix + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            var texPath = Models + "/" + model + ".jpg";
            var importer = AssetImporter.GetAtPath(texPath) as TextureImporter;
            if (importer && importer.maxTextureSize != 1024)
            {
                importer.maxTextureSize = 1024;
                importer.SaveAndReimport();
            }
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
            mat.SetColor("_BaseColor", tint);
            mat.SetFloat("_Smoothness", .08f);
            mat.SetFloat("_Metallic", 0);
            mat.SetFloat("_SpecularHighlights", 0);
            mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // "Model" child: the FBX scaled so its largest side (or its height) is size metres, turned by Yaw, matte.
        static GameObject Model(Transform parent, string model, float size, bool byHeight, Color tint)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Models + "/" + model + ".fbx");
            var holder = new GameObject("Model");
            holder.transform.SetParent(parent, false);
            if (!fbx)
            {
                Debug.LogWarning("Missing model " + model + ", using a box");
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(box.GetComponent<Collider>());
                box.transform.SetParent(holder.transform, false);
                box.transform.localPosition = Vector3.up * .5f;
                holder.transform.localScale = Vector3.one * size;
                return holder;
            }
            var controller = Animated(model);
            if (controller)
                fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Models + "/" + model + ".fbx"); // reimported
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.transform.SetParent(holder.transform, false);
            if (controller)
            {
                var animator = inst.GetComponent<Animator>() ? inst.GetComponent<Animator>() : inst.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            }
            var mat = MaterialFor(model, tint);
            foreach (var r in inst.GetComponentsInChildren<Renderer>())
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            var b = Bounds(inst);
            float measure = byHeight ? b.size.y : Mathf.Max(b.size.x, b.size.z);
            holder.transform.localScale = Vector3.one * (size / Mathf.Max(measure, .01f));
            holder.transform.localRotation = Quaternion.Euler(0, Yaw.TryGetValue(model, out var yaw) ? yaw : 0, 0);
            // stand on the ground, centred on the root
            inst.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
            return holder;
        }

        // A rigged model (tools/blender_rig.py) is imported as Generic with its takes as clips, and gets its own
        // controller: Idle <-> Walk by Speed (paced by Pace), Work while Work is set, Attack from anywhere on the
        // trigger, and Death with no way out (the remains play it by name). Null for a model without takes.
        // one controller per model per forge run: two units sharing a model (Crown and Ashen archers) share it
        static readonly Dictionary<string, AnimatorController> controllers = new Dictionary<string, AnimatorController>();

        static AnimatorController Animated(string model)
        {
            if (controllers.TryGetValue(model, out var made) && made)
                return made;
            string path = Models + "/" + model + ".fbx";
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (!importer || importer.importedTakeInfos.Length == 0)
                return null;
            var takes = importer.defaultClipAnimations;
            foreach (var c in takes)
            {
                c.name = c.name.Contains("|") ? c.name.Substring(c.name.LastIndexOf('|') + 1) : c.name;
                c.loopTime = c.name != "Attack" && c.name != "Death";
            }
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.clipAnimations = takes;
            importer.SaveAndReimport();
            var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToDictionary(c => c.name);
            Directory.CreateDirectory(Kit + "/Units/Anim");
            string controllerPath = Kit + "/Units/Anim/" + model + ".controller";
            AssetDatabase.DeleteAsset(controllerPath);
            var ctl = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            ctl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctl.AddParameter("Pace", AnimatorControllerParameterType.Float);
            ctl.AddParameter("Work", AnimatorControllerParameterType.Bool);
            ctl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            var sm = ctl.layers[0].stateMachine;
            AnimatorState State(string name)
            {
                if (!clips.TryGetValue(name, out var clip))
                    return null;
                var s = sm.AddState(name);
                s.motion = clip;
                return s;
            }
            var idle = State("Idle");
            var walk = State("Walk");
            var work = State("Work");
            var attack = State("Attack");
            State("Death");
            sm.defaultState = idle;
            walk.speedParameter = "Pace";
            walk.speedParameterActive = true;
            void Go(AnimatorState from, AnimatorState to, AnimatorConditionMode mode, float threshold, string parameter)
            {
                var t = from.AddTransition(to);
                t.hasExitTime = false;
                t.duration = .12f;
                t.AddCondition(mode, threshold, parameter);
            }
            Go(idle, walk, AnimatorConditionMode.Greater, .3f, "Speed");
            Go(walk, idle, AnimatorConditionMode.Less, .3f, "Speed");
            if (work)
            {
                Go(idle, work, AnimatorConditionMode.If, 0, "Work");
                Go(walk, work, AnimatorConditionMode.If, 0, "Work");
                Go(work, idle, AnimatorConditionMode.IfNot, 0, "Work");
            }
            var strike = sm.AddAnyStateTransition(attack);
            strike.AddCondition(AnimatorConditionMode.If, 0, "Attack");
            strike.duration = .06f;
            strike.canTransitionToSelf = true;
            var back = attack.AddTransition(idle);
            back.hasExitTime = true;
            back.exitTime = .92f;
            back.duration = .1f;
            AssetDatabase.SaveAssets();
            controllers[model] = ctl;
            return ctl;
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds;
            foreach (var r in rs)
                b.Encapsulate(r.bounds);
            // local to the object's parent space (the instance sits at the origin of a fresh holder)
            b.center -= go.transform.parent ? go.transform.parent.position : Vector3.zero;
            return b;
        }

        static void SaveKit(GameObject root, string path)
        {
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
        }

        static BuildingDef BuildingKit(string id, string model, Vector2 footprint, int wood, int stone, int food, float seconds, float health, int housing, float territory, KeyCode key, System.Action<BuildingDef> extra = null)
        {
            var def = LoadOrCreate<BuildingDef>(Defs + "/" + id + ".asset", out bool created);
            if (created)
            {
                def.id = id;
                def.icon = "bld_" + id;
                def.hotkey = key;
                def.footprint = footprint;
                def.wood = wood;
                def.stone = stone;
                def.food = food;
                def.buildSeconds = seconds;
                def.health = health;
                def.housing = housing;
                def.territory = territory;
                extra?.Invoke(def);
            }
            var root = new GameObject(id);
            Model(root.transform, model, Mathf.Max(def.footprint.x, def.footprint.y) * 1.05f, false, Color.white);
            var building = root.AddComponent<Building>();
            building.def = def;
            building.footprint = def.footprint;
            building.title = id;
            building.owner = id.StartsWith("ashen") ? Faction.Enemy : Faction.Player;
            var col = root.AddComponent<BoxCollider>();
            var mb = Bounds(root.transform.Find("Model").gameObject);
            col.center = new Vector3(0, mb.size.y / 2, 0);
            col.size = new Vector3(def.footprint.x, Mathf.Max(2, mb.size.y), def.footprint.y);
            if (def.territory > 0)
            {
                var store = root.AddComponent<ResourceStore>();
                store.title = id;
                store.owner = building.owner;
                store.radius = def.territory;
                store.dockingDistance = def.footprint.y / 2 + 1.5f;
                store.onlyOne = def.onlyOne;
                store.accepts = def.accepts;
                store.wood = store.stone = store.food = 0;
            }
            string path = Kit + "/Buildings/" + id + ".prefab";
            SaveKit(root, path);
            def.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            EditorUtility.SetDirty(def);
            return def;
        }

        // Units read larger than life next to buildings, as RTS units do; heights below are real-world.
        const float UnitScale = 1.7f;

        static GameObject UnitKit(string name, string model, UnitKind kind, Faction faction, string title, float size, Color tint)
        {
            size *= UnitScale;
            var root = new GameObject(name);
            bool beast = kind == UnitKind.Wolf || kind == UnitKind.Wagon;
            Model(root.transform, model, beast ? size * (kind == UnitKind.Wagon ? 1.7f : 1.5f) : size, !beast, tint);
            var u = root.AddComponent<Unit>();
            u.kind = kind;
            u.faction = faction;
            u.title = title;
            u.maxHealth = u.health =
                kind == UnitKind.Wagon ? 240
                : kind == UnitKind.Wolf ? 65
                : kind == UnitKind.Worker ? 65
                : kind == UnitKind.Archer ? 80
                : 120;
            var motor = root.AddComponent<UnitMotor>();
            motor.speed =
                kind == UnitKind.Wagon ? 3.4f
                : kind == UnitKind.Wolf ? 6
                : kind == UnitKind.Worker ? 4
                : 5;
            motor.radius = kind == UnitKind.Wagon ? 1.4f : .6f;
            if (kind == UnitKind.Worker)
                root.AddComponent<WorkerAgent>();
            else if (kind == UnitKind.Wagon)
                root.AddComponent<TradeRoute>();
            else
            {
                var c = root.AddComponent<CombatAgent>();
                if (kind == UnitKind.Wolf)
                {
                    c.damage = 11;
                    c.interval = .8f;
                    c.awareness = 11;
                }
                else if (kind == UnitKind.Archer)
                {
                    c.ranged = true;
                    c.range = 10;
                    c.damage = 9;
                    c.interval = 1.4f;
                    c.awareness = 12;
                }
                if (faction == Faction.Player)
                    root.AddComponent<EscortOrder>();
            }
            root.AddComponent<UnitAnimator>().stride = motor.speed * .85f;
            var col = root.AddComponent<CapsuleCollider>();
            col.height = beast ? 1.6f : size;
            col.radius = beast ? .9f : .55f;
            col.center = Vector3.up * col.height / 2;
            string path = Kit + "/Units/" + name + ".prefab";
            SaveKit(root, path);
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        // Nature: trees (for terrain painting, no collider), obstacles with a footprint, or resource deposits.
        static GameObject Prop(string name, string model, float size, bool obstacle, System.Action<ResourceNode> node, Vector2 footprint = default)
        {
            var root = new GameObject(name);
            bool tree = node == null && !obstacle;
            // tree foliage renders brighter than the muted terrain: tint it down
            var holder = Model(root.transform, model, size, tree, tree ? new Color(.72f, .78f, .68f) : Color.white);
            if (tree)
            {
                // terrain trees need the renderer on the prefab itself: bake the holder into one mesh object
                var mf = holder.GetComponentInChildren<MeshFilter>();
                var r = holder.GetComponentInChildren<MeshRenderer>();
                var t = root.AddComponent<MeshFilter>();
                t.sharedMesh = BakedMesh(name, mf, root.transform);
                root.AddComponent<MeshRenderer>().sharedMaterial = r.sharedMaterial;
                Object.DestroyImmediate(holder);
            }
            if (obstacle)
            {
                var b = root.AddComponent<Building>();
                b.footprint = footprint;
                b.title = name;
                var col = root.AddComponent<BoxCollider>();
                col.center = Vector3.up * size * .3f;
                col.size = new Vector3(footprint.x, size * .6f, footprint.y);
            }
            if (node != null)
            {
                node(root.AddComponent<ResourceNode>());
                if (!obstacle)
                {
                    var col = root.AddComponent<SphereCollider>();
                    col.radius = size * .45f;
                    col.center = Vector3.up * size * .4f;
                }
            }
            string path = Kit + "/Nature/" + name + ".prefab";
            SaveKit(root, path);
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        // One mesh in the root's space, saved as an asset (terrain tree prototypes must be a single renderer).
        static Mesh BakedMesh(string name, MeshFilter source, Transform root)
        {
            var mesh = Object.Instantiate(source.sharedMesh);
            var m = root.worldToLocalMatrix * source.transform.localToWorldMatrix;
            var v = mesh.vertices;
            for (int i = 0; i < v.Length; i++)
                v[i] = m.MultiplyPoint3x4(v[i]);
            mesh.vertices = v;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            string path = Kit + "/Nature/" + name + "_mesh.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing)
            {
                EditorUtility.CopySerialized(mesh, existing);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        public static TerrainLayer TerrainLayerFor(string name, float tile)
        {
            string path = Terrain + "/" + name + ".terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (!layer)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, path);
            }
            layer.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Terrain + "/" + name + ".png");
            layer.tileSize = new Vector2(tile, tile);
            layer.smoothness = 0;
            layer.metallic = 0;
            EditorUtility.SetDirty(layer);
            return layer;
        }

        public static Material WaterMaterial()
        {
            string path = Terrain + "/Water.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Terrain + "/water.png"));
            mat.SetTextureScale("_BaseMap", new Vector2(18, 18));
            mat.SetColor("_BaseColor", new Color(.78f, .9f, .92f, .82f));
            mat.SetFloat("_Smoothness", .82f);
            // transparent surface so the river bed shows through at the ford
            mat.SetFloat("_Surface", 1);
            mat.SetFloat("_Blend", 0);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
