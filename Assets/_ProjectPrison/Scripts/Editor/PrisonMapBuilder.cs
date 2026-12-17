using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Items;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Presentation.Player;
using ProjectPrison.Services.Round;
using ProjectPrison.World;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectPrison.EditorTools
{
    /// <summary>
    /// Puts the prototype's gameplay layer onto the real Synty map (Scenes/PrisonMap.unity). Re-runnable: everything it
    /// creates lives under the "Gameplay" root and is rebuilt from scratch; map objects it changes (door rotations,
    /// door/fence colliders, one wall tile swapped for the vent grate) are changed idempotently.
    ///
    /// Room mapping (found from the props):
    /// - Traditional cross-shaped block: 44 ground-floor cells (beds), octagonal hub with desks/computers/weapon lockers
    ///   = security office, its upper floor with the electric chair (SM_Prop_Chair_05) = execution room, SW/SE shower
    ///   rooms, the cell next to the hub = detention, fenced compound around the block = yard, plaza at the entrance =
    ///   roll call.
    /// - Canteen building (soup cookers = food counters, ovens = stoves), workshop (licence plate presses = workbenches),
    ///   admin building (sick beds = infirmary, weapon lockers = armory), reception = main gate.
    /// - Escape areas built from Synty kit pieces: vent shaft behind the SE showers, fenced maintenance yard east of the
    ///   workshop, fenced pen in the yard's SW corner behind the yard gate, outside the reception's main door.
    /// </summary>
    public static class PrisonMapBuilder
    {
        public const string ScenePath = "Assets/_ProjectPrison/Scenes/PrisonMap.unity";
        private const string NavMeshPath = "Assets/_ProjectPrison/Content/Balance/PrisonMap_NavMesh.asset";
        private const string IndicatorMaterial = "Assets/_ProjectPrison/Art/Materials/Interactable_Indicator.mat";
        private const string RootName = "Gameplay";

        private const string WallPrefab = "Assets/Synty/PolygonGeneric/Prefabs/Base/SM_Bld_Base_Wall_01.prefab";
        private const string WallDoorPrefab = "Assets/Synty/PolygonGeneric/Prefabs/Base/SM_Bld_Base_Wall_Door_01.prefab";
        private const string RoofPrefab = "Assets/Synty/PolygonMapsPrison/Prefabs/Building/SM_Bld_Roof_Corrugated_01.prefab";
        private const string FencePrefab = "Assets/Synty/PolygonMapsPrison/Prefabs/Building/SM_Bld_Prison_Fence_01.prefab";
        private const string FenceDoorwayPrefab = "Assets/Synty/PolygonMapsPrison/Prefabs/Building/SM_Bld_Prison_Fence_Doorway_01.prefab";
        private const string FencePillarPrefab = "Assets/Synty/PolygonMapsPrison/Prefabs/Building/SM_Bld_Prison_Fence_Pillar_01.prefab";
        private const string FenceGatePrefab = "Assets/Synty/PolygonMapsPrison/Prefabs/Building/SM_Bld_Prison_Fence_Door_01.prefab";
        private const string GrateLeafPrefab = "Assets/Synty/PolygonMapsPrison/Prefabs/Building/SM_Bld_Prison_Fence_Door_02.prefab";
        private const string PowerboxPrefab = "Assets/Synty/PolygonMapsPrison/Prefabs/Props/SM_Prop_Prison_Powerbox_01.prefab";
        private const string BucketPrefab = "Assets/Synty/PolygonHorrorAsylum/Prefabs/Props/SM_Prop_Bucket_01.prefab";
        private const string CorkboardPrefab = "Assets/Synty/PolygonPoliceStation/Prefabs/Props/SM_Prop_Corkboard_02.prefab";
        private const string KeypadPrefab = "Assets/Synty/PolygonGeneric/Prefabs/Props/SM_Gen_Prop_Keypad_01.prefab";
        private const string BinPrefab = "Assets/Synty/PolygonPoliceStation/Prefabs/Props/SM_Prop_Bin_02.prefab";

        // Hand-measured map coordinates (metres, world space).
        private static readonly Bounds Hub = MinMax(-68.45f, -0.2f, -29.0f, -58.55f, 3.0f, -19.05f);
        private static readonly Bounds HubUpper = MinMax(-68.45f, 3.0f, -29.0f, -58.55f, 6.8f, -19.05f);
        private static readonly Vector3 ElectricChair = new Vector3(-62.8f, 3.11f, -20.9f);
        private static readonly Vector3 SecurityDoorAt = new Vector3(-28.8f, 1.5f, 39.0f);
        /// <summary>Admin office with four computers: the guards' security office (the hub is the block's only through-route).</summary>
        private static readonly Bounds SecurityOffice = MinMax(-33.55f, 1.3f, 34.95f, -28.95f, 4.6f, 42.05f);
        private static readonly Vector3 DetentionCellNear = new Vector3(-49.8f, 0f, -19f);
        private static readonly Bounds RollCallArea = MinMax(-68.3f, -1f, -15.5f, -58.7f, 3f, -8.7f);
        private static readonly Bounds Compound = MinMax(-107.2f, -1f, -74.6f, -19.8f, 5f, -8.6f);
        private static readonly Bounds SportsField = MinMax(-113.5f, -1f, 2f, -83.5f, 4f, 45f);
        private static readonly Bounds Campus = MinMax(-121f, -2f, -104f, 92f, 9f, 74f);

        private static readonly Color DoorButtonOff = new Color(0.15f, 0.4f, 0.15f);
        private static readonly Color DoorButtonOn = new Color(0.3f, 1f, 0.3f);

        private static readonly Regex Suffix = new Regex(@"\s*\(\d+\)$");
        private static readonly Regex DoorLeaf = new Regex(@"^SM_Bld_(Door_\d+|Door_Large_\d+|Prison_Fence_Door_\d+)$");

        private static List<Transform> s_instances;
        private static StringBuilder s_report;
        private static Material s_indicator;
        private static Transform s_signs;

        [MenuItem("Project Prison/Build PrisonMap Gameplay")]
        public static void BuildMenu() => Debug.Log(Build());

        public static string Build()
        {
            s_report = new StringBuilder();
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            s_indicator = AssetDatabase.LoadAssetAtPath<Material>(IndicatorMaterial);

            Cleanup(scene);
            var root = new GameObject(RootName).transform;
            var state = root.gameObject.AddComponent<MapBuildState>();
            s_signs = Group(root, "Signs");
            IndexInstances(scene);

            s_fenced.Clear();
            s_fenceColliders = Group(root, "FenceColliders");
            var doorsGroup = Group(root, "Doors");
            var structures = Group(root, "EscapeStructures");
            UnmirrorColliderProps();
            var reset = ResetDoorsClosed();
            AddFrameColliders(Group(root, "FrameColliders"));
            AddFenceColliders();
            Physics.SyncTransforms();

            var vent = BuildVentShaft(structures, state);
            var maint = BuildFencedPen(structures, "Wartungshof", new Vector3(31f, 0f, 42f), 3, 3, Side.West, Vector3.right);
            // The block's own fenced lawn has no way in, so the sports field is the yard; the coop pen sits in its SW corner.
            var coop = BuildFencedPen(structures, "Hofzwinger", new Vector3(-112.3f, 0f, 4.2f), 3, 3, Side.North, Vector3.back);
            Physics.SyncTransforms();

            var cells = FindCells();
            var detention = cells.OrderBy(c => (c.Door.position - DetentionCellNear).sqrMagnitude).First();
            cells.Remove(detention);
            cells = OrderCells(cells);

            var gameplayLeaves = new HashSet<Transform>();
            s_navBlockers = Group(root, "NavBlockers");
            var interactables = Group(root, "Interactables");
            BuildGameplayDoors(doorsGroup, interactables, detention, vent, maint, coop, gameplayLeaves);
            var autoDoors = ConfigureMapDoors(gameplayLeaves);

            BuildZones(Group(root, "Zones"), cells, detention, vent, maint, coop);
            BuildSpawns(Group(root, "SpawnPoints"), cells);
            BuildInteractables(interactables, cells, vent, maint);
            BuildItems(Group(root, "ItemAnchors"), cells);
            BuildNpcSpots(Group(root, "NpcSpots"));
            BuildExitsAndAnchors(root, detention, vent, maint, coop);
            BuildCameras(Group(root, "SecurityCameras"));
            BuildAlarmLights(Group(root, "AlarmLights"));
            BuildSigns(cells, detention, maint, coop);
            DisableTestRig(scene);

            Physics.SyncTransforms();
            var navData = NavMeshBaker.BuildData();
            navData.name = "PrisonMap_NavMesh";
            AssetDatabase.DeleteAsset(NavMeshPath);
            AssetDatabase.CreateAsset(navData, NavMeshPath);
            Group(root, "NavMesh").gameObject.AddComponent<PrebakedNavMesh>().data = navData;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            // Reopen so in-scene NetworkObjects get their global ids, then save again (same as the block prison).
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            foreach (var no in Object.FindObjectsByType<NetworkObject>(FindObjectsInactive.Include)) EditorUtility.SetDirty(no);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            EnsureInBuildSettings();

            var summary = $"[PrisonMapBuilder] cells={cells.Count} detention=1 doorsReset={reset} autoDoors={autoDoors} " +
                          $"interactables={Object.FindObjectsByType<Interactable>(FindObjectsInactive.Include).Length} " +
                          $"spawns={Object.FindObjectsByType<SpawnPoint>(FindObjectsInactive.Include).Length} navBounds={NavMeshBaker.MapBounds()}";
            return summary + "\n" + s_report;
        }

        // ------------------------------------------------------------------ setup / cleanup

        private static void Cleanup(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var r in scene.GetRootGameObjects())
            {
                if (r.name != RootName) continue;
                var state = r.GetComponent<MapBuildState>();
                if (state != null)
                    foreach (var go in state.disabledObjects)
                        if (go != null) go.SetActive(true);
                Object.DestroyImmediate(r);
            }
        }

        private static void DisableTestRig(UnityEngine.SceneManagement.Scene scene)
        {
            // The offline first-person test characters would fight the networked player for the camera.
            foreach (var r in scene.GetRootGameObjects())
                if (r.name == "Playable Characters" || r.GetComponent<FirstPersonCharacter>() != null)
                    r.SetActive(false);
        }

        private static void EnsureInBuildSettings()
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == ScenePath)) return;
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void IndexInstances(UnityEngine.SceneManagement.Scene scene)
        {
            s_instances = new List<Transform>();
            foreach (var r in scene.GetRootGameObjects())
            {
                if (r.name == RootName) continue;
                foreach (var t in r.GetComponentsInChildren<Transform>(true))
                    if (PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)) s_instances.Add(t);
            }
        }

        private static string Clean(string name) => Suffix.Replace(name, string.Empty);
        private static IEnumerable<Transform> Props(string cleanName) => s_instances.Where(t => t != null && Clean(t.name) == cleanName);

        private static Transform Nearest(string cleanName, Vector3 point, float maxDistance = 3f)
        {
            Transform best = null;
            var bestD = maxDistance * maxDistance;
            foreach (var t in Props(cleanName))
            {
                var d = (t.position - point).sqrMagnitude;
                if (d < bestD)
                {
                    bestD = d;
                    best = t;
                }
            }
            if (best == null) s_report.AppendLine($"WARN: no {cleanName} near {point}");
            return best;
        }

        private static Transform Group(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static Bounds MinMax(float x0, float y0, float z0, float x1, float y1, float z1)
        {
            var b = new Bounds();
            b.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1));
            return b;
        }

        private static GameObject Spawn(string prefabPath, Transform parent, Vector3 position, Quaternion rotation)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                s_report.AppendLine("WARN: prefab missing " + prefabPath);
                return new GameObject(System.IO.Path.GetFileNameWithoutExtension(prefabPath));
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.SetPositionAndRotation(position, rotation);
            return go;
        }

        /// <summary>Rotation whose local +X points along <paramref name="direction"/> (Synty kit tiles span local x -2.5..0).</summary>
        private static Quaternion AlongX(Vector3 direction) => Quaternion.Euler(0f, Mathf.Atan2(-direction.z, direction.x) * Mathf.Rad2Deg, 0f);

        /// <summary>One 2.5 m kit tile from a to b (pivot at b).</summary>
        private static GameObject Tile(string prefab, Transform parent, Vector3 a, Vector3 b) => Spawn(prefab, parent, b, AlongX(b - a));

        /// <summary>Mesh bounds of a prefab instance in its own space.</summary>
        private static Bounds LocalBounds(Transform root)
        {
            var has = false;
            var bounds = new Bounds();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var local = root.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (has) bounds.Encapsulate(local);
                    else bounds = new Bounds(local, Vector3.zero);
                    has = true;
                }
            }
            return bounds;
        }

        private static Bounds WorldBounds(Transform root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(root.position, Vector3.zero);
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }

        private static bool IsStructure(Collider c)
        {
            if (c.isTrigger) return false;
            var n = c.name;
            return n.Contains("Wall") || n.Contains("Window") || n.Contains("Door") || n.Contains("Fence") || n.Contains("Pillar");
        }

        private static float WallDistance(Vector3 from, Vector3 direction, float max)
        {
            var hits = Physics.RaycastAll(from, direction, max, ~0, QueryTriggerInteraction.Ignore);
            var best = max;
            foreach (var h in hits)
                if (IsStructure(h.collider) && h.distance < best) best = h.distance;
            return best;
        }

        /// <summary>Axis-aligned room around a seed point, measured by rays to the surrounding walls.</summary>
        private static Bounds RoomBox(Vector3 seed, float floorY, float height, float max = 30f)
        {
            var p = new Vector3(seed.x, floorY + 1.2f, seed.z);
            var b = new Bounds();
            b.SetMinMax(new Vector3(p.x - WallDistance(p, Vector3.left, max), floorY - 0.2f, p.z - WallDistance(p, Vector3.back, max)),
                new Vector3(p.x + WallDistance(p, Vector3.right, max), floorY + height, p.z + WallDistance(p, Vector3.forward, max)));
            return b;
        }

        private static float FloorY(Vector3 point)
        {
            var from = point + Vector3.up * 1.5f;
            return Physics.Raycast(from, Vector3.down, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : point.y;
        }

        private static bool Free(Vector3 p) => !Physics.CheckCapsule(p + Vector3.up * 0.4f, p + Vector3.up * 1.6f, 0.3f, ~0, QueryTriggerInteraction.Ignore);

        /// <summary>Nearest standing spot without obstacles around <paramref name="p"/>, inside <paramref name="limit"/> if given.</summary>
        private static Vector3 FreeSpot(Vector3 p, Bounds? limit = null)
        {
            var baseY = p.y;
            p.y = FloorY(p);
            if (p.y - baseY < 0.35f && Free(p)) return p;
            for (var r = 0.25f; r <= 1.5f; r += 0.25f)
                for (var a = 0; a < 360; a += 30)
                {
                    var q = p + Quaternion.Euler(0f, a, 0f) * Vector3.forward * r;
                    if (limit.HasValue && !limit.Value.Contains(new Vector3(q.x, limit.Value.center.y, q.z))) continue;
                    q.y = FloorY(q);
                    if (q.y - baseY < 0.35f && Free(q)) return q;
                }
            s_report.AppendLine($"WARN: no free spot near {p}");
            return p;
        }

        // ------------------------------------------------------------------ doors and fences

        private static bool IsFrame(Transform t) => t != null && (t.name.Contains("Door") || t.name.Contains("Entrance") || t.name.Contains("Doorway"));

        private static IEnumerable<Transform> AllLeaves() => s_instances.Where(t => t != null && DoorLeaf.IsMatch(Clean(t.name)));

        /// <summary>
        /// Some doors were left half open in the scene. Closed = the leaf lies in its frame's wall line with the free
        /// edge towards the opening's centre (this also pairs double doors correctly).
        /// </summary>
        private static int ResetDoorsClosed()
        {
            var changed = 0;
            foreach (var leaf in AllLeaves())
            {
                var frame = leaf.parent;
                if (!IsFrame(frame)) continue;
                var axis = frame.name.Contains("_45_") ? 45f : 0f;
                var frameBounds = LocalBounds(frame);
                var leafBounds = LocalBounds(leaf);
                var freeEdgeLocal = new Vector3(Mathf.Abs(leafBounds.min.x) > Mathf.Abs(leafBounds.max.x) ? leafBounds.min.x : leafBounds.max.x, 0f, 0f);
                var current = leaf.localEulerAngles.y;
                var bestYaw = current;
                var bestScore = float.MaxValue;
                foreach (var candidate in new[] { axis, axis + 180f })
                {
                    var rot = Quaternion.Euler(0f, candidate, 0f);
                    var freeEdge = leaf.localPosition + rot * freeEdgeLocal;
                    var toCenter = new Vector2(freeEdge.x - frameBounds.center.x, freeEdge.z - frameBounds.center.z).magnitude;
                    var score = toCenter + Mathf.Abs(Mathf.DeltaAngle(current, candidate)) * 0.001f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestYaw = candidate;
                    }
                }
                if (Mathf.Abs(Mathf.DeltaAngle(current, bestYaw)) > 0.5f)
                {
                    var e = leaf.localEulerAngles;
                    leaf.localRotation = Quaternion.Euler(e.x, bestYaw, e.z);
                    changed++;
                }
                // Fence gates come without colliders.
                if (leaf.GetComponentInChildren<Collider>(true) == null)
                {
                    var box = leaf.gameObject.AddComponent<BoxCollider>();
                    box.center = leafBounds.center;
                    box.size = leafBounds.size + new Vector3(0f, 0f, 0.1f);
                }
            }
            return changed;
        }

        /// <summary>
        /// A few map props are mirrored with scale x = -1, which BoxColliders reject (console warnings, odd collision).
        /// The props are close to symmetric, so a 180 degree turn (around the bounds centre, or the hinge for doors)
        /// replaces the mirror.
        /// </summary>
        private static void UnmirrorColliderProps()
        {
            var fixedCount = 0;
            foreach (var t in s_instances)
            {
                if (t == null || t.localScale.x >= 0f || t.GetComponentInChildren<BoxCollider>(true) == null) continue;
                var pivot = DoorLeaf.IsMatch(Clean(t.name)) ? t.position : WorldBounds(t).center;
                var scale = t.localScale;
                scale.x = -scale.x;
                t.localScale = scale;
                t.RotateAround(pivot, Vector3.up, 180f);
                fixedCount++;
            }
            s_report.AppendLine($"mirrored props fixed: {fixedCount}");
        }

        /// <summary>
        /// The Synty prison fences have no colliders at all. Each panel gets an oriented box under Gameplay/FenceColliders
        /// (not on the Synty object itself: some fences are mirrored with negative scale, which BoxColliders reject).
        /// </summary>
        private static void AddFenceColliders()
        {
            var added = 0;
            foreach (var t in s_instances.ToList())
            {
                if (t == null) continue;
                var n = Clean(t.name);
                if (!n.StartsWith("SM_Bld_Prison_Fence") || DoorLeaf.IsMatch(n)) continue;
                // Colliders an earlier builder version put directly on the fence.
                foreach (var c in t.GetComponents<BoxCollider>())
                    if (PrefabUtility.IsAddedComponentOverride(c)) Object.DestroyImmediate(c);
                if (t.GetComponent<Collider>() != null || !s_fenced.Add(t)) continue;
                var lb = LocalBounds(t);
                if (n.StartsWith("SM_Bld_Prison_Fence_Doorway"))
                {
                    // Two panels left and right of the ~1 m gate opening (the gate leaf has its own collider).
                    var leaf = t.GetComponentsInChildren<Transform>(true).FirstOrDefault(c => c != t && DoorLeaf.IsMatch(Clean(c.name)));
                    var leafLb = leaf != null ? LocalBounds(leaf) : new Bounds(new Vector3(-1.25f, 1f, 0f), new Vector3(1f, 2f, 0.1f));
                    var leafMin = leaf != null ? t.InverseTransformPoint(leaf.TransformPoint(leafLb.min)).x : -1.75f;
                    var leafMax = leaf != null ? t.InverseTransformPoint(leaf.TransformPoint(leafLb.max)).x : -0.75f;
                    FenceBox(t, Mathf.Min(lb.min.x, lb.max.x), Mathf.Min(leafMin, leafMax) - 0.05f, lb);
                    FenceBox(t, Mathf.Max(leafMin, leafMax) + 0.05f, Mathf.Max(lb.min.x, lb.max.x), lb);
                }
                else
                {
                    FenceBox(t, lb.min.x, lb.max.x, lb);
                }
                added++;
            }
            s_report.AppendLine($"fence colliders added: {added}");
        }

        /// <summary>
        /// Several Synty door frames (notably the 45 degree ones around the security hub) have no collider: only the
        /// leaf blocks, the wall beside it is walk-through. Adds the two wall panels beside the opening, aligned with the
        /// closed leaf, for every frame without its own collider.
        /// </summary>
        private static void AddFrameColliders(Transform parent)
        {
            var added = 0;
            foreach (var group in AllLeaves().Where(l => IsFrame(l.parent) && l.parent.GetComponent<Collider>() == null).GroupBy(l => l.parent))
            {
                var frame = group.Key;
                var leaves = group.ToList();
                var axis = leaves[0].right;
                axis.y = 0f;
                axis.Normalize();
                var origin = leaves[0].position;
                // Frame extent along the wall axis (from its mesh corners) and the door opening (all leaves).
                float Proj(Vector3 w) => Vector3.Dot(w - origin, axis);
                var fb = LocalBounds(frame);
                float f0 = float.MaxValue, f1 = float.MinValue;
                for (var i = 0; i < 8; i++)
                {
                    var c = frame.TransformPoint(fb.center + Vector3.Scale(fb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    f0 = Mathf.Min(f0, Proj(c));
                    f1 = Mathf.Max(f1, Proj(c));
                }
                float o0 = float.MaxValue, o1 = float.MinValue;
                foreach (var leaf in leaves)
                {
                    var lb = LocalBounds(leaf);
                    foreach (var x in new[] { lb.min.x, lb.max.x })
                    {
                        var w = Proj(leaf.TransformPoint(new Vector3(x, 0f, 0f)));
                        o0 = Mathf.Min(o0, w);
                        o1 = Mathf.Max(o1, w);
                    }
                }
                var rotation = Quaternion.LookRotation(Vector3.Cross(axis, Vector3.up), Vector3.up);
                foreach (var (a, b) in new[] { (f0, o0 - 0.04f), (o1 + 0.04f, f1) })
                {
                    if (b - a < 0.1f) continue;
                    var go = new GameObject("FrameCollider_" + frame.name);
                    go.transform.SetParent(parent, false);
                    go.transform.SetPositionAndRotation(origin + axis * ((a + b) * 0.5f) + Vector3.up * 1.5f, rotation);
                    go.AddComponent<BoxCollider>().size = new Vector3(b - a, 3f, 0.25f);
                    added++;
                }
            }
            s_report.AppendLine($"frame colliders added: {added}");
        }

        private static readonly HashSet<Transform> s_fenced = new HashSet<Transform>();
        private static Transform s_fenceColliders;

        private static void FenceBox(Transform fence, float x0, float x1, Bounds lb)
        {
            if (x1 - x0 < 0.05f) return;
            var height = Mathf.Min(lb.max.y, 3.2f);
            var go = new GameObject("FenceCollider_" + fence.name);
            go.transform.SetParent(s_fenceColliders, false);
            go.transform.SetPositionAndRotation(fence.TransformPoint(new Vector3((x0 + x1) * 0.5f, height * 0.5f, lb.center.z)), fence.rotation);
            var scale = fence.lossyScale;
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(Mathf.Abs((x1 - x0) * scale.x), Mathf.Abs(height * scale.y), Mathf.Max(Mathf.Abs(lb.size.z * scale.z), 0.3f));
        }

        private static bool IsPerimeter(Vector3 p) =>
            Mathf.Abs(p.x + 120.5f) < 4f || Mathf.Abs(p.x - 91.8f) < 4f || Mathf.Abs(p.z + 103.5f) < 4f || Mathf.Abs(p.z - 62.5f) < 4f;

        /// <summary>
        /// Every map door swings open automatically, except gameplay doors (DoorNet) and doors that must stay shut:
        /// the second security office door, perimeter gates, guard tower doors and the reception's side doors (they lead
        /// outside the perimeter; the reception corridor ends at the main gate).
        /// </summary>
        private static int ConfigureMapDoors(HashSet<Transform> gameplayLeaves)
        {
            var auto = 0;
            var locked = 0;
            foreach (var leaf in AllLeaves())
            {
                var n = Clean(leaf.name);
                var lockIt = !gameplayLeaves.Contains(leaf) && (false
                             || (n.StartsWith("SM_Bld_Prison_Fence_Door") && (IsPerimeter(leaf.position) || (leaf.parent != null && leaf.parent.name.Contains("Tower"))))
                             || (IsUnder(leaf, "Building_Reception_01") && !(n == "SM_Bld_Door_Large_04" && leaf.position.z < 60f)));
                var existing = leaf.GetComponent<AutoDoor>();
                if (gameplayLeaves.Contains(leaf) || lockIt)
                {
                    if (existing != null) Object.DestroyImmediate(existing);
                    if (lockIt)
                    {
                        foreach (var c in leaf.GetComponentsInChildren<Collider>(true)) c.enabled = true;
                        NavBlockAt(leaf);
                        locked++;
                    }
                    continue;
                }
                foreach (var c in leaf.GetComponentsInChildren<Collider>(true)) c.enabled = true;
                if (existing == null) leaf.gameObject.AddComponent<AutoDoor>();
                auto++;
            }
            s_report.AppendLine($"locked doors: {locked}");
            return auto;
        }

        private static Transform s_navBlockers;

        /// <summary>Not-walkable box over a closed door so NPC paths go around it.</summary>
        private static void NavBlockAt(Transform leaf)
        {
            var lb = LocalBounds(leaf);
            var go = new GameObject("NavBlocker_" + leaf.name);
            go.transform.SetParent(s_navBlockers, false);
            go.transform.SetPositionAndRotation(leaf.TransformPoint(lb.center), leaf.rotation);
            go.AddComponent<NavBlocker>().size = new Vector3(Mathf.Abs(lb.size.x) + 0.4f, 2.4f, 1.0f);
        }

        private static bool IsUnder(Transform t, string rootName)
        {
            for (var p = t; p != null; p = p.parent)
                if (p.name == rootName) return true;
            return false;
        }

        /// <summary>Networked gameplay door on existing leaves. Leaves swing toward <paramref name="openTowards"/>.</summary>
        private static DoorNet GameplayDoor(Transform parent, string id, IList<Transform> leaves, Vector3 openTowards, bool startOpen, HashSet<Transform> used)
        {
            leaves = leaves.Where(l => l != null).ToList();
            var centers = leaves.Select(l => l.TransformPoint(LocalBounds(l).center)).ToList();
            var center = centers.Aggregate(Vector3.zero, (a, b) => a + b) / Mathf.Max(1, centers.Count);
            var first = leaves[0];
            var root = new GameObject("Door_" + id);
            root.transform.SetParent(parent, false);
            // Leaf pivots sit on the floor (raycasting down would hit the leaf's own collider).
            var floor = leaves.Min(l => l.position.y);
            root.transform.SetPositionAndRotation(new Vector3(center.x, floor + 1.1f, center.z), first.rotation);
            root.AddComponent<NetworkObject>();
            var door = root.AddComponent<DoorNet>();
            var blocker = root.AddComponent<BoxCollider>();
            var width = leaves.Count > 1 ? Vector3.Distance(leaves[0].position, leaves[leaves.Count - 1].position) : Mathf.Abs(LocalBounds(first).size.x);
            blocker.size = new Vector3(width + 0.1f, 2.2f, 0.3f);
            blocker.center = root.transform.InverseTransformPoint(new Vector3(center.x, root.transform.position.y, center.z));

            var angles = new float[leaves.Count];
            for (var i = 0; i < leaves.Count; i++)
            {
                angles[i] = Vector3.Dot(leaves[i].forward, openTowards) >= 0f ? 90f : -90f;
                foreach (var c in leaves[i].GetComponentsInChildren<Collider>(true)) c.enabled = false; // the blocker blocks
                used.Add(leaves[i]);
            }

            var so = new SerializedObject(door);
            so.FindProperty("doorId").stringValue = id;
            so.FindProperty("blocker").objectReferenceValue = blocker;
            so.FindProperty("startOpen").boolValue = startOpen;
            var leafProp = so.FindProperty("leaves");
            leafProp.arraySize = leaves.Count;
            for (var i = 0; i < leaves.Count; i++) leafProp.GetArrayElementAtIndex(i).objectReferenceValue = leaves[i];
            var angleProp = so.FindProperty("leafAngles");
            angleProp.arraySize = angles.Length;
            for (var i = 0; i < angles.Length; i++) angleProp.GetArrayElementAtIndex(i).floatValue = angles[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            return door;
        }

        // ------------------------------------------------------------------ escape structures

        private enum Side { North, East, South, West }

        private sealed class EscapeArea
        {
            public Bounds Area;
            public Transform Leaf;
            public Vector3 Entry;
            public Vector3 Exit;
            public Vector3 OpenTowards;
            public Vector3 GateCenter;
        }

        /// <summary>
        /// Vent route: the barred window in the SE locker room's east wall becomes a frame with a grate; behind it a
        /// roofed shaft (three wall tiles long) ends at the exit.
        /// </summary>
        private static EscapeArea BuildVentShaft(Transform parent, MapBuildState state)
        {
            var probe = new Vector3(-53.65f, 1.5f, -36.6f);
            var tile = s_instances.Where(t => t != null && IsUnder(t, "Building_PrisonBlock_Traditional") && Clean(t.name).StartsWith("SM_Bld_") && Clean(t.name).Contains("Wall") && !IsFrame(t))
                .Select(t => (t, b: WorldBounds(t)))
                .Where(x => x.b.size.y > 2.5f && x.b.min.y < 0.5f && Mathf.Abs(x.b.center.x - probe.x) < 0.4f && x.b.min.z - 0.1f <= probe.z && x.b.max.z + 0.1f >= probe.z)
                .OrderBy(x => Mathf.Abs(x.b.center.z - probe.z)).Select(x => x.t).FirstOrDefault();
            if (tile == null)
            {
                s_report.AppendLine("WARN: vent wall tile not found");
                return new EscapeArea { Area = new Bounds(probe, Vector3.one), Entry = probe, Exit = probe };
            }
            var tb = WorldBounds(tile);
            s_report.AppendLine($"vent: replaced {tile.name} z {tb.min.z:F2}..{tb.max.z:F2}");
            tile.gameObject.SetActive(false);
            state.disabledObjects.Add(tile.gameObject);

            // Placed from the tile's measured extent, so it does not depend on the replaced piece's pivot convention.
            var frame = Tile(WallDoorPrefab, parent, new Vector3(tb.center.x, 0f, tb.min.z), new Vector3(tb.center.x, 0f, tb.max.z));
            frame.name = "VentGrate_Frame";
            var reference = AllLeaves().FirstOrDefault(l => l.parent != null && Clean(l.parent.name) == "SM_Bld_Base_Wall_Door_01" && Mathf.Abs(Mathf.DeltaAngle(l.localEulerAngles.y, 0f)) < 1f);
            var leaf = Spawn(GrateLeafPrefab, frame.transform, Vector3.zero, Quaternion.identity);
            leaf.name = "VentGrate_Leaf";
            leaf.transform.localPosition = reference != null ? reference.localPosition : new Vector3(-0.75f, 0f, 0f);
            leaf.transform.localRotation = Quaternion.identity;
            var lb = LocalBounds(leaf.transform);
            var lc = leaf.AddComponent<BoxCollider>();
            lc.center = lb.center;
            lc.size = lb.size;

            // Shaft east of the wall line, as wide as the replaced tile.
            var x0 = tb.center.x;
            var z0 = tb.min.z;
            var z1 = tb.max.z;
            var shaft = Group(parent, "VentShaft");
            for (var i = 0; i < 3; i++)
            {
                Tile(WallPrefab, shaft, new Vector3(x0 + 2.5f * i, 0f, z0), new Vector3(x0 + 2.5f * (i + 1), 0f, z0));
                Tile(WallPrefab, shaft, new Vector3(x0 + 2.5f * (i + 1), 0f, z1), new Vector3(x0 + 2.5f * i, 0f, z1));
                Spawn(RoofPrefab, shaft, new Vector3(x0 + 2.5f * (i + 1), 3.0f, z1), Quaternion.identity);
            }
            Tile(WallPrefab, shaft, new Vector3(x0 + 7.5f, 0f, z0), new Vector3(x0 + 7.5f, 0f, z1));

            var zc = (z0 + z1) * 0.5f;
            return new EscapeArea
            {
                Area = MinMax(x0 + 0.2f, -0.5f, z0 + 0.2f, x0 + 7.3f, 3f, z1 - 0.2f),
                Leaf = leaf.transform,
                Entry = new Vector3(x0 - 1.1f, 0f, zc),
                Exit = new Vector3(x0 + 6.3f, 0f, zc),
                OpenTowards = Vector3.right,
                GateCenter = new Vector3(x0, 0f, zc),
            };
        }

        /// <summary>Square fenced pen of w x d kit tiles with its gate in the middle tile of one side.</summary>
        private static EscapeArea BuildFencedPen(Transform parent, string name, Vector3 corner, int w, int d, Side gateSide, Vector3 openTowards)
        {
            var pen = Group(parent, name);
            var x1 = corner.x + 2.5f * w;
            var z1 = corner.z + 2.5f * d;
            Transform gateLeaf = null;
            var gateCenter = Vector3.zero;
            void Line(Vector3 a, Vector3 b, int tiles, bool gate)
            {
                var step = (b - a) / tiles;
                for (var i = 0; i < tiles; i++)
                {
                    var isGate = gate && i == tiles / 2;
                    var t = Tile(isGate ? FenceDoorwayPrefab : FencePrefab, pen, a + step * i, a + step * (i + 1));
                    if (!isGate) continue;
                    gateLeaf = GateLeafOf(t);
                    gateCenter = a + step * (i + 0.5f);
                }
            }
            Line(new Vector3(corner.x, 0f, corner.z), new Vector3(x1, 0f, corner.z), w, gateSide == Side.South);
            Line(new Vector3(x1, 0f, corner.z), new Vector3(x1, 0f, z1), d, gateSide == Side.East);
            Line(new Vector3(x1, 0f, z1), new Vector3(corner.x, 0f, z1), w, gateSide == Side.North);
            Line(new Vector3(corner.x, 0f, z1), new Vector3(corner.x, 0f, corner.z), d, gateSide == Side.West);
            foreach (var c in new[] { corner, new Vector3(x1, 0f, corner.z), new Vector3(x1, 0f, z1), new Vector3(corner.x, 0f, z1) })
                Spawn(FencePillarPrefab, pen, c, Quaternion.identity);
            AddPenColliders(pen);
            return PenArea(corner, x1, z1, gateLeaf, gateCenter, openTowards);
        }

        /// <summary>The doorway prefab has no gate leaf (the map's doorways got theirs by hand): add one like they did.</summary>
        private static Transform GateLeafOf(GameObject doorway)
        {
            var leaf = doorway.GetComponentsInChildren<Transform>(true).FirstOrDefault(c => c != doorway.transform && DoorLeaf.IsMatch(Clean(c.name)));
            if (leaf != null) return leaf;
            var go = Spawn(FenceGatePrefab, doorway.transform, Vector3.zero, Quaternion.identity);
            go.transform.localPosition = new Vector3(-0.81f, -0.03f, 0f);
            go.transform.localRotation = Quaternion.identity;
            return go.transform;
        }

        /// <summary>Coop route: pen in the yard's SW corner (the compound fence closes two sides), gate facing the yard.</summary>
        private static EscapeArea BuildYardPen(Transform parent)
        {
            var pen = Group(parent, "Hofzwinger");
            var corner = new Vector3(Compound.min.x, 0f, Compound.min.z);
            var x1 = corner.x + 7.5f;
            var z1 = corner.z + 7.5f;
            Transform gateLeaf = null;
            var gateCenter = Vector3.zero;
            for (var i = 0; i < 3; i++)
            {
                var a = new Vector3(corner.x + 2.5f * i, 0f, z1);
                var b = new Vector3(corner.x + 2.5f * (i + 1), 0f, z1);
                var t = Tile(i == 1 ? FenceDoorwayPrefab : FencePrefab, pen, a, b);
                if (i == 1)
                {
                    gateLeaf = GateLeafOf(t);
                    gateCenter = (a + b) * 0.5f;
                }
                Tile(FencePrefab, pen, new Vector3(x1, 0f, corner.z + 2.5f * i), new Vector3(x1, 0f, corner.z + 2.5f * (i + 1)));
            }
            Spawn(FencePillarPrefab, pen, new Vector3(x1, 0f, z1), Quaternion.identity);
            AddPenColliders(pen);
            return PenArea(corner, x1, z1, gateLeaf, gateCenter, Vector3.back);
        }

        private static void AddPenColliders(Transform pen)
        {
            var before = s_instances.Count;
            foreach (var t in pen.GetComponentsInChildren<Transform>(true))
                if (PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)) s_instances.Add(t);
            AddFenceColliders();
            foreach (var t in pen.GetComponentsInChildren<Transform>(true))
            {
                if (!DoorLeaf.IsMatch(Clean(t.name)) || t.GetComponent<Collider>() != null) continue;
                var lb = LocalBounds(t);
                var box = t.gameObject.AddComponent<BoxCollider>();
                box.center = lb.center;
                box.size = lb.size;
            }
            s_report.AppendLine($"{pen.name}: {s_instances.Count - before} kit pieces");
        }

        private static EscapeArea PenArea(Vector3 corner, float x1, float z1, Transform gateLeaf, Vector3 gateCenter, Vector3 openTowards)
        {
            var area = MinMax(corner.x + 0.4f, -0.5f, corner.z + 0.4f, x1 - 0.4f, 3f, z1 - 0.4f);
            var inward = (new Vector3(area.center.x, 0f, area.center.z) - gateCenter).normalized;
            return new EscapeArea
            {
                Area = area,
                Leaf = gateLeaf,
                Entry = gateCenter - inward * 1.4f,
                Exit = new Vector3(area.center.x, 0f, area.center.z) + inward * 1.2f,
                OpenTowards = openTowards,
                GateCenter = gateCenter,
            };
        }

        // ------------------------------------------------------------------ cells

        private sealed class Cell
        {
            public Transform Bed;
            public Transform Door;
            public Transform Table;
            public Bounds Box;
            public Vector3 Inward;
            public Vector3 DoorInside;
            public int Index;
        }

        /// <summary>Ground-floor cells of the traditional block, measured around each bed and paired with its cell door.</summary>
        private static List<Cell> FindCells()
        {
            var cells = new List<Cell>();
            // Lower bunks only (some cells have a second bed stacked on top).
            var beds = Props("SM_Prop_Bed_01").Where(b => IsUnder(b, "Building_PrisonBlock_Traditional") && b.position.y < 0.5f).ToList();
            var doors = AllLeaves().Where(l => Clean(l.name) == "SM_Bld_Door_04" && IsUnder(l, "Building_PrisonBlock_Traditional") && l.position.y < 1.5f).ToList();
            var used = new HashSet<Transform>();
            foreach (var bed in beds)
            {
                var p = bed.position + Vector3.up * 1.2f;
                // Corridor axis from the nearest cell door, then the cell's own side walls; the bed stands against a
                // side wall, so the neighbour's door can be closer than the own one. Only doors between the walls count.
                var probeDoor = doors.OrderBy(d => (d.position - bed.position).sqrMagnitude).FirstOrDefault();
                if (probeDoor == null) continue;
                var frameNormal = probeDoor.parent != null ? probeDoor.parent.forward : probeDoor.forward;
                var alongX = Mathf.Abs(frameNormal.x) > Mathf.Abs(frameNormal.z);
                var lateral = alongX ? Vector3.forward : Vector3.right;
                var sideA = WallDistance(p, lateral, 4.5f);
                var sideB = WallDistance(p, -lateral, 4.5f);
                var latMin = Vector3.Dot(p, lateral) - sideB;
                var latMax = Vector3.Dot(p, lateral) + sideA;

                Transform door = null;
                var best = float.MaxValue;
                foreach (var d in doors)
                {
                    if (used.Contains(d)) continue;
                    var c = d.TransformPoint(LocalBounds(d).center);
                    var lat = Vector3.Dot(c, lateral);
                    if (lat < latMin || lat > latMax) continue;
                    var dist = new Vector2(c.x - p.x, c.z - p.z).sqrMagnitude;
                    if (dist < best && dist < 6.5f * 6.5f)
                    {
                        best = dist;
                        door = d;
                    }
                }
                if (door == null)
                {
                    s_report.AppendLine($"WARN: bed without door at {bed.position}");
                    continue;
                }
                used.Add(door);

                var doorCenter = door.TransformPoint(LocalBounds(door).center);
                var normal = alongX ? new Vector3(Mathf.Sign(p.x - doorCenter.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(p.z - doorCenter.z));
                var back = WallDistance(p, normal, 7f);
                var frontN = Vector3.Dot(doorCenter, normal);
                var backN = Vector3.Dot(p, normal) + back;

                // Only the cell's own rectangle: front = door line, back = wall, sides = walls (minus wall thickness).
                Vector3 min, max;
                if (alongX)
                {
                    var x0 = Mathf.Min(frontN * normal.x, backN * normal.x);
                    var x1 = Mathf.Max(frontN * normal.x, backN * normal.x);
                    min = new Vector3(x0, 0f, latMin);
                    max = new Vector3(x1, 0f, latMax);
                }
                else
                {
                    var z0 = Mathf.Min(frontN * normal.z, backN * normal.z);
                    var z1 = Mathf.Max(frontN * normal.z, backN * normal.z);
                    min = new Vector3(latMin, 0f, z0);
                    max = new Vector3(latMax, 0f, z1);
                }
                var box = new Bounds();
                box.SetMinMax(new Vector3(min.x + 0.12f, -0.2f, min.z + 0.12f), new Vector3(max.x - 0.12f, 3f, max.z - 0.12f));
                var depth = alongX ? box.size.x : box.size.z;
                var width = alongX ? box.size.z : box.size.x;
                if (depth < 2.5f || depth > 6.5f || width < 2f || width > 5f)
                {
                    s_report.AppendLine($"WARN: odd cell at {bed.position}: {width:F1} x {depth:F1}");
                    continue;
                }
                cells.Add(new Cell
                {
                    Bed = bed,
                    Door = door,
                    Table = Props("SM_Prop_Prison_Table_01").Where(t => box.Contains(new Vector3(t.position.x, 1f, t.position.z))).OrderBy(t => (t.position - bed.position).sqrMagnitude).FirstOrDefault(),
                    Box = box,
                    Inward = normal,
                    DoorInside = new Vector3(doorCenter.x, 0f, doorCenter.z) + normal * 0.9f,
                });
            }
            return cells;
        }

        /// <summary>Cell numbers run wing by wing (west, east, south), each row along the corridor.</summary>
        private static List<Cell> OrderCells(List<Cell> cells)
        {
            int Wing(Cell c) => c.Box.center.x < -73f ? 0 : c.Box.center.x > -54f ? 1 : 2;
            var ordered = cells
                .OrderBy(Wing)
                .ThenBy(c => Wing(c) == 2 ? c.Box.center.x : c.Box.center.z * -1f)
                .ThenBy(c => Wing(c) == 2 ? -c.Box.center.z : c.Box.center.x)
                .ToList();
            for (var i = 0; i < ordered.Count; i++) ordered[i].Index = i;
            return ordered;
        }

        // ------------------------------------------------------------------ gameplay doors and zones

        private static void BuildGameplayDoors(Transform doors, Transform interactables, Cell detention, EscapeArea vent, EscapeArea maint, EscapeArea coop, HashSet<Transform> used)
        {
            var security = Nearest("SM_Bld_Door_01", SecurityDoorAt);
            if (security != null)
            {
                var toHub = SecurityOffice.center - security.position;
                toHub.y = 0f;
                toHub.Normalize();
                GameplayDoor(doors, ServerMatch.DoorSecurity, new[] { security }, toHub, false, used);
                NavBlockAt(security); // guards only: inmate NPCs must not plan routes through the office
                var lb = LocalBounds(security);
                var hinge = security.position;
                var free = security.TransformPoint(new Vector3(lb.min.x, 0f, 0f));
                var along = (free - hinge).normalized;
                var normal = Vector3.Cross(Vector3.up, along).normalized;
                foreach (var (suffix, sign) in new[] { ("Outside", -1f), ("Inside", 1f) })
                {
                    var face = Vector3.Dot(normal, toHub) * sign >= 0f ? normal : -normal; // points into the room the button is in
                    var pos = free + along * 0.45f + face * 0.16f + Vector3.up * 1.25f;
                    var keypad = Spawn(KeypadPrefab, interactables, pos, Quaternion.LookRotation(face));
                    keypad.name = "Keypad_SecurityDoor_" + suffix;
                    Point(interactables, "DoorButton_" + suffix, "Sicherheitstür", InteractableKind.DoorButton, TaskKind.None, pos + face * 0.05f, Quaternion.LookRotation(face),
                        new Vector3(0.3f, 0.3f, 0.2f), door: ServerMatch.DoorSecurity, off: DoorButtonOff, on: DoorButtonOn, label: false);
                }
            }
            if (detention != null) GameplayDoor(doors, ServerMatch.DoorDetention, new[] { detention.Door }, -detention.Inward, true, used);
            if (vent.Leaf != null) GameplayDoor(doors, ServerMatch.DoorVentGrate, new[] { vent.Leaf }, vent.OpenTowards, false, used);
            if (maint.Leaf != null) GameplayDoor(doors, ServerMatch.DoorMaint, new[] { maint.Leaf }, maint.OpenTowards, false, used);
            if (coop.Leaf != null) GameplayDoor(doors, ServerMatch.DoorYardGate, new[] { coop.Leaf }, coop.OpenTowards, false, used);
            var mainLeaves = Props("SM_Bld_Door_Large_04").Where(l => l.position.z > 70f).ToList();
            if (mainLeaves.Count > 0) GameplayDoor(doors, ServerMatch.DoorMainGate, mainLeaves, Vector3.forward, false, used);
            else s_report.AppendLine("WARN: main gate leaves not found");
        }

        private static void Zone(Transform parent, ZoneKind kind, Bounds b, int cell = -1, string name = null)
        {
            var go = new GameObject(name ?? "Zone_" + kind) { layer = 2 }; // Ignore Raycast: never baked into the NavMesh
            go.transform.SetParent(parent, false);
            go.transform.position = b.center;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = b.size;
            var zone = go.AddComponent<ZoneVolume>();
            zone.kind = kind;
            zone.cellIndex = cell;
        }

        private static void BuildZones(Transform z, List<Cell> cells, Cell detention, EscapeArea vent, EscapeArea maint, EscapeArea coop)
        {
            // Outermost first; the smallest containing volume wins at runtime.
            Zone(z, ZoneKind.Hall, Campus, name: "Zone_Hall_Campus");
            Zone(z, ZoneKind.Yard, Compound, name: "Zone_Yard_Compound");
            Zone(z, ZoneKind.Yard, SportsField, name: "Zone_Yard_SportsField");
            Zone(z, ZoneKind.RollCall, RollCallArea);
            Zone(z, ZoneKind.CellBlock, MinMax(-105.2f, -0.2f, -34f, -68.45f, 7f, -14f), name: "Zone_CellBlock_West");
            Zone(z, ZoneKind.CellBlock, MinMax(-58.55f, -0.2f, -34f, -21.8f, 7f, -14f), name: "Zone_CellBlock_East");
            Zone(z, ZoneKind.CellBlock, MinMax(-73.6f, -0.2f, -65.8f, -53.4f, 7f, -29f), name: "Zone_CellBlock_South");
            Zone(z, ZoneKind.CellBlock, MinMax(-73.7f, -0.2f, -19.05f, -53.3f, 7f, -11.5f), name: "Zone_CellBlock_Entrance");
            foreach (var c in cells) Zone(z, ZoneKind.Cell, c.Box, c.Index, $"Zone_Cell_{c.Index + 1:00}");
            Zone(z, ZoneKind.Detention, detention.Box);
            Zone(z, ZoneKind.CellBlock, Hub, name: "Zone_CellBlock_Hub");
            Zone(z, ZoneKind.Security, SecurityOffice, name: "Zone_Security_Office");
            Zone(z, ZoneKind.Execution, HubUpper);
            Zone(z, ZoneKind.Showers, MinMax(-78.4f, -0.2f, -39.1f, -68.5f, 3f, -29f), name: "Zone_Showers_West");
            Zone(z, ZoneKind.Showers, MinMax(-58.5f, -0.2f, -39.1f, -48.6f, 3f, -29f), name: "Zone_Showers_East");
            Zone(z, ZoneKind.Canteen, RoomBox(new Vector3(14f, 0f, 18f), 0f, 4f));
            Zone(z, ZoneKind.Workshop, RoomBox(new Vector3(14f, 0f, 45f), 0f, 4f), name: "Zone_Workshop_Hall");
            Zone(z, ZoneKind.Workshop, RoomBox(new Vector3(26.5f, 0f, 44.2f), 0f, 4f, 6f), name: "Zone_Workshop_Office");
            Zone(z, ZoneKind.Infirmary, RoomBox(new Vector3(-23.5f, 1.5f, 8f), 1.5f, 3.5f, 15f));
            Zone(z, ZoneKind.Security, RoomBox(new Vector3(-19.5f, 1.5f, 25.5f), 1.5f, 3.5f, 10f), name: "Zone_Security_Armory");
            Zone(z, ZoneKind.EscapeArea, vent.Area, name: "Zone_Escape_Vent");
            Zone(z, ZoneKind.EscapeArea, maint.Area, name: "Zone_Escape_Maint");
            Zone(z, ZoneKind.EscapeArea, coop.Area, name: "Zone_Escape_Coop");
            Zone(z, ZoneKind.EscapeArea, MinMax(-16f, -1f, 75.5f, -6f, 4f, 84f), name: "Zone_Escape_Gate");
        }

        // ------------------------------------------------------------------ spawns, interactables, items, spots

        private static void AddSpawn(Transform parent, string name, Vector3 p, float yaw, Role role)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<SpawnPoint>().role = role;
        }

        private static float YawTo(Vector3 from, Vector3 to)
        {
            var d = to - from;
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        private static void BuildSpawns(Transform parent, List<Cell> cells)
        {
            // Two inmates per cell; ServerMatch maps spawn slot / 2 to the cell, so names must sort in cell order.
            foreach (var c in cells)
            {
                var inner = c.Box;
                inner.Expand(new Vector3(-0.5f, 0f, -0.5f));
                var center = new Vector3(c.Box.center.x, 0f, c.Box.center.z);
                var a = FreeSpot(Vector3.Lerp(c.DoorInside, center, 0.25f), inner);
                var b = FreeSpot(Vector3.Lerp(c.DoorInside, center, 0.85f), inner);
                var yaw = YawTo(center, c.DoorInside);
                AddSpawn(parent, $"Spawn_Inmate_{c.Index * 2:000}", a, yaw, Role.Inmate);
                AddSpawn(parent, $"Spawn_Inmate_{c.Index * 2 + 1:000}", b, yaw, Role.Inmate);
            }
            var guardSeeds = new[] { new Vector3(-30.2f, 1.5f, 40.2f), new Vector3(-30.2f, 1.5f, 38.0f), new Vector3(-31.6f, 1.5f, 39.0f) };
            for (var i = 0; i < guardSeeds.Length; i++)
            {
                var p = FreeSpot(guardSeeds[i], SecurityOffice);
                AddSpawn(parent, $"Spawn_Guard_{i:00}", p, YawTo(p, SecurityDoorAt), Role.Guard);
            }
        }

        private static Interactable Point(Transform parent, string objectName, string displayName, InteractableKind kind, TaskKind task, Vector3 center, Quaternion rotation, Vector3 size,
            int cell = -1, int switchIndex = 0, string door = null, Color? off = null, Color? on = null, bool label = true)
        {
            var root = new GameObject(objectName);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(center, rotation);
            root.AddComponent<NetworkObject>();
            var interactable = root.AddComponent<Interactable>();
            var hitbox = new GameObject("Hitbox");
            hitbox.transform.SetParent(root.transform, false);
            var box = hitbox.AddComponent<BoxCollider>();
            box.size = size;

            Renderer indicator = null;
            if (off.HasValue)
            {
                // Small status lamp: the real prop keeps its own materials.
                var lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                lamp.name = "StatusLamp";
                Object.DestroyImmediate(lamp.GetComponent<Collider>());
                lamp.transform.SetParent(root.transform, false);
                lamp.transform.localPosition = new Vector3(0f, size.y * 0.5f + 0.07f, 0f);
                lamp.transform.localScale = Vector3.one * 0.09f;
                indicator = lamp.GetComponent<Renderer>();
                indicator.sharedMaterial = s_indicator;
                indicator.shadowCastingMode = ShadowCastingMode.Off;
            }

            var so = new SerializedObject(interactable);
            so.FindProperty("displayName").stringValue = displayName;
            so.FindProperty("kind").intValue = (int)kind;
            so.FindProperty("task").intValue = (int)task;
            so.FindProperty("cellIndex").intValue = cell;
            so.FindProperty("switchIndex").intValue = switchIndex;
            so.FindProperty("doorId").stringValue = door ?? string.Empty;
            so.FindProperty("allowedRoles").intValue = (int)RoleMask.Any;
            so.FindProperty("indicator").objectReferenceValue = indicator;
            so.FindProperty("offColor").colorValue = off ?? Color.gray;
            so.FindProperty("onColor").colorValue = on ?? Color.yellow;
            so.FindProperty("interactionCollider").objectReferenceValue = box;
            so.ApplyModifiedPropertiesWithoutUndo();

            if (label) Sign(displayName, center + Vector3.up * (size.y * 0.5f + 0.35f), Color.white, 7f, false);
            return interactable;
        }

        /// <summary>Interaction point wrapped around an existing prop (hitbox slightly larger than the prop).</summary>
        private static Interactable OnProp(Transform parent, Transform prop, string objectName, string displayName, InteractableKind kind, TaskKind task = TaskKind.None,
            int cell = -1, int switchIndex = 0, Color? off = null, Color? on = null, bool label = true)
        {
            if (prop == null)
            {
                s_report.AppendLine($"WARN: prop for {objectName} missing");
                return null;
            }
            var lb = LocalBounds(prop);
            var size = Vector3.Max(lb.size + Vector3.one * 0.08f, new Vector3(0.3f, 0.3f, 0.3f));
            return Point(parent, objectName, displayName, kind, task, prop.TransformPoint(lb.center), prop.rotation, size, cell, switchIndex, null, off, on, label);
        }

        /// <summary>New wall-mounted prop (powerbox, corkboard, keypad) facing <paramref name="facing"/>, with an interaction point on it.</summary>
        private static Interactable OnNewProp(Transform parent, string prefab, Vector3 position, Vector3 facing, string objectName, string displayName, InteractableKind kind,
            TaskKind task = TaskKind.None, int switchIndex = 0, Color? off = null, Color? on = null)
        {
            var prop = Spawn(prefab, parent, position, Quaternion.LookRotation(facing));
            prop.name = objectName + "_Prop";
            return OnProp(parent, prop.transform, objectName, displayName, kind, task, -1, switchIndex, off, on);
        }

        private static void BuildInteractables(Transform p, List<Cell> cells, EscapeArea vent, EscapeArea maint)
        {
            var wood = new Color(0.62f, 0.45f, 0.28f);
            foreach (var c in cells)
            {
                OnProp(p, c.Bed, $"Bed_{c.Index}", $"Bett (Zelle {c.Index + 1})", InteractableKind.Task, TaskKind.MakeBed, c.Index, label: false);
                if (c.Index % 5 == 2 && c.Table != null) OnProp(p, c.Table, $"Stash_Cell_{c.Index}", "Schublade (Versteck)", InteractableKind.Stash, cell: c.Index);
            }

            // Canteen: soup cookers serve the food, the ovens are the kitchen job.
            var cookers = Props("SM_Prop_Soup_Cooker_01").OrderBy(t => t.position.z).ToList();
            for (var i = 0; i < cookers.Count && i < 3; i++) OnProp(p, cookers[i], $"FoodCounter_{i}", "Essensausgabe", InteractableKind.Task, TaskKind.GetFood);
            var ovens = Props("SM_Prop_Oven_01").OrderBy(t => t.position.z).ToList();
            for (var i = 0; i < ovens.Count && i < 2; i++) OnProp(p, ovens[i], $"Stove_{i}", "Herd (Küchendienst)", InteractableKind.Task, TaskKind.Kitchen);
            OnProp(p, Nearest("SM_Prop_Dumpster_01", new Vector3(19.9f, 0f, 10.8f)), "Stash_Canteen", "Müllcontainer (Versteck)", InteractableKind.Stash);
            OnNewProp(p, CorkboardPrefab, new Vector3(1.62f, 1.6f, 14f), Vector3.right, "HintBoard_Canteen", "Aushang", InteractableKind.HintBoard);
            OnNewProp(p, PowerboxPrefab, new Vector3(1.62f, 1.3f, 23f), Vector3.right, "CoopSwitch_B", "Schalter B", InteractableKind.CoopSwitch, switchIndex: 1,
                off: new Color(0.4f, 0.1f, 0.1f), on: new Color(0.2f, 1f, 0.3f));

            // Workshop: three licence plate presses are the workbenches.
            var presses = Props("SM_Prop_License_Machine_01").Where(t => t.position.z < 45f).OrderBy(t => t.position.x).ToList();
            var bench = 0;
            for (var k = 0; k < presses.Count && bench < 3; k += 2)
                OnProp(p, presses[k], $"Workbench_{bench++}", "Nummernschildpresse", InteractableKind.Task, TaskKind.Workbench);
            OnProp(p, Nearest("SM_Prop_Shelf_03", new Vector3(22.2f, 0f, 37.9f)), "Stash_Workshop", "Regal (Versteck)", InteractableKind.Stash);
            OnNewProp(p, PowerboxPrefab, new Vector3(4.3f, 1.3f, 47.5f), Vector3.right, "CoopSwitch_A", "Schalter A", InteractableKind.CoopSwitch, switchIndex: 0,
                off: new Color(0.4f, 0.1f, 0.1f), on: new Color(0.2f, 1f, 0.3f));
            // On the workshop's outer east wall, next to its door and opposite the maintenance yard gate.
            var maintWall = new Vector3(29.17f, 1.3f, maint.GateCenter.z - 2.1f);
            OnNewProp(p, PowerboxPrefab, maintWall, Vector3.right, "MaintStation", "Wartungsstation", InteractableKind.MaintStation,
                off: new Color(0.45f, 0.15f, 0.15f), on: new Color(1f, 0.3f, 0.2f));

            // Cell block chores.
            OnProp(p, Nearest("SM_Prop_Bucket_01", new Vector3(-57.9f, 0f, -16.2f)), "CleanSpot_0", "Putzstelle", InteractableKind.Task, TaskKind.Clean);
            foreach (var (pos, i) in new[] { (new Vector3(-96f, 0f, -20.4f), 1), (new Vector3(-30f, 0f, -27.6f), 2) })
            {
                var bucket = Spawn(BucketPrefab, p, new Vector3(pos.x, FloorY(pos), pos.z), Quaternion.Euler(0f, 30f * i, 0f));
                bucket.name = $"CleanSpot_{i}_Prop";
                OnProp(p, bucket.transform, $"CleanSpot_{i}", "Putzstelle", InteractableKind.Task, TaskKind.Clean);
            }
            OnProp(p, Nearest("SM_Prop_Floor_Drain_01", new Vector3(-56.2f, 0f, -33.4f)), "Drain", "Abfluss", InteractableKind.RepairPoint, TaskKind.Repair);
            var ventPanelDz = vent.GateCenter.z > -36.4f ? -1.6f : 1.6f; // stay inside the locker room
            OnNewProp(p, PowerboxPrefab, new Vector3(vent.GateCenter.x - 0.16f, 1.25f, vent.GateCenter.z + ventPanelDz), Vector3.left, "VentPanel", "Wartungsklappe", InteractableKind.VentPanel,
                off: new Color(0.25f, 0.3f, 0.5f), on: new Color(0.2f, 0.6f, 1f));
            var poster = Props("SM_Prop_Prison_Poster_01").Where(t => t.position.y < 2.5f).OrderBy(t => (t.position - new Vector3(-80f, 1.5f, -19.5f)).sqrMagnitude).FirstOrDefault();
            OnProp(p, poster, "HintBoard_Hall", "Aushang", InteractableKind.HintBoard);

            // Security office (hub): the desks' computers are the guard terminals.
            OnProp(p, Nearest("SM_Prop_Computer_01", new Vector3(-31.8f, 2.3f, 41.8f)), "RecordsTerminal", "Aktencomputer", InteractableKind.RecordsTerminal);
            OnProp(p, Nearest("SM_Prop_Computer_01", new Vector3(-30.6f, 2.3f, 36.7f)), "CameraTerminal", "Kameramonitor", InteractableKind.CameraTerminal);
            OnProp(p, Nearest("SM_Prop_Computer_01", new Vector3(-32.2f, 2.3f, 37.5f)), "SecurityConsole", "Sicherheitskonsole", InteractableKind.SecurityConsole,
                off: new Color(0.2f, 0.2f, 0.35f), on: new Color(1f, 0.3f, 0.3f));
            OnProp(p, Nearest("SM_Prop_Computer_01", new Vector3(-33.1f, 1.5f, 39.4f)), "GateConsole_Office", "Torsteuerung", InteractableKind.GateConsole,
                off: new Color(0.5f, 0.4f, 0.1f), on: new Color(1f, 0.8f, 0.2f));
            OnNewProp(p, PowerboxPrefab, new Vector3(SecurityOffice.min.x + 0.12f, 2.8f, 35.9f), Vector3.right, "AlarmTerminal", "Alarmknopf", InteractableKind.AlarmTerminal,
                off: new Color(0.5f, 0.05f, 0.05f), on: new Color(1f, 0.1f, 0.1f));
            OnProp(p, Nearest("SM_Prop_Prison_Powerbox_01", new Vector3(-73.6f, 1f, -19.1f)), "FacilityPanel", "Anlagenprüfung", InteractableKind.Task, TaskKind.FacilityCheck,
                off: new Color(0.15f, 0.5f, 0.25f), on: new Color(0.3f, 1f, 0.5f));
            OnProp(p, Nearest("SM_Prop_Prison_Powerbox_01", new Vector3(-53.4f, 1f, -19.1f)), "FuseBox", "Sicherungskasten", InteractableKind.FuseBox,
                off: new Color(0.5f, 0.45f, 0.1f), on: new Color(1f, 0.9f, 0.2f));

            // Yard and roll call plaza (between the entrance towers).
            OnNewProp(p, CorkboardPrefab, new Vector3(-68.33f, 1.5f, -12.6f), Vector3.right, "RollCallBoard", "Appelltafel", InteractableKind.RollCallBoard, TaskKind.RollCallCheck);
            OnNewProp(p, PowerboxPrefab, new Vector3(-58.67f, 1.3f, -12.6f), Vector3.left, "GateConsole_Yard", "Torsteuerung", InteractableKind.GateConsole,
                off: new Color(0.5f, 0.4f, 0.1f), on: new Color(1f, 0.8f, 0.2f));
            OnNewProp(p, CorkboardPrefab, new Vector3(-95f, 1.6f, SportsField.max.z + 0.45f), Vector3.back, "HintBoard_Yard", "Aushang", InteractableKind.HintBoard);
            var bin = Spawn(BinPrefab, p, new Vector3(-86f, FloorY(new Vector3(-86f, 0f, 40f)), 40f), Quaternion.Euler(0f, 20f, 0f));
            bin.name = "Stash_Yard_Prop";
            OnProp(p, bin.transform, "Stash_Yard", "Mülltonne (Versteck)", InteractableKind.Stash);
        }

        private static void ItemAnchorAt(Transform parent, string name, Vector3 position, bool token, ItemKind kind)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var anchor = go.AddComponent<ItemAnchor>();
            anchor.tokenCandidate = token;
            if (token) anchor.tokenKind = kind;
            else anchor.fixedKind = kind;
        }

        /// <summary>Top surface of a prop (tables, shelves), so items lie on it.</summary>
        private static Vector3 OnTop(Transform prop, Vector3 fallback)
        {
            if (prop == null) return fallback;
            var b = WorldBounds(prop);
            return new Vector3(b.center.x, b.max.y + 0.02f, b.center.z);
        }

        private static Vector3 Floor(float x, float z) => new Vector3(x, FloorY(new Vector3(x, 0f, z)) + 0.02f, z);

        private static void BuildItems(Transform parent, List<Cell> cells)
        {
            Vector3 CellTable(int index)
            {
                var cell = cells[Mathf.Clamp(index, 0, cells.Count - 1)];
                return OnTop(cell.Table, new Vector3(cell.Box.center.x, 0.02f, cell.Box.center.z));
            }
            Vector3 Table(string name, Vector3 near) => OnTop(Nearest(name, near), near);

            var vent = new[] { CellTable(3), CellTable(20), Table("SM_Prop_Table_04", new Vector3(9.6f, 0f, 16.7f)), Floor(-76f, -37.5f), Floor(-105f, 30f), Table("SM_Prop_Table_01", new Vector3(16.2f, 0f, 41.1f)) };
            var maint = new[] { CellTable(10), CellTable(33), Table("SM_Prop_Table_01", new Vector3(9.6f, 0f, 47.6f)), Table("SM_Prop_Table_03", new Vector3(25.9f, 0f, 14.4f)), Floor(-90f, 14f), Table("SM_Prop_Table_04", new Vector3(-35f, 0f, -24f)) };
            foreach (var pos in vent) ItemAnchorAt(parent, $"TokenAnchor_VentToken_{pos.x:0}_{pos.z:0}", pos, true, ItemKind.VentToken);
            foreach (var pos in maint) ItemAnchorAt(parent, $"TokenAnchor_MaintToken_{pos.x:0}_{pos.z:0}", pos, true, ItemKind.MaintToken);
            ItemAnchorAt(parent, "Broom_A", Floor(-80f, -20.6f), false, ItemKind.Broom);
            ItemAnchorAt(parent, "Broom_B", Floor(-45f, -27.4f), false, ItemKind.Broom);
            ItemAnchorAt(parent, "Tray_A", Table("SM_Prop_Table_04", new Vector3(7.8f, 0f, 12.8f)), false, ItemKind.Tray);
            ItemAnchorAt(parent, "Tray_B", Table("SM_Prop_Table_04", new Vector3(11.4f, 0f, 20.7f)), false, ItemKind.Tray);
            ItemAnchorAt(parent, "Tray_C", Table("SM_Prop_Table_04", new Vector3(13.2f, 0f, 24.5f)), false, ItemKind.Tray);
            ItemAnchorAt(parent, "Note_A", CellTable(15), false, ItemKind.Note);
        }

        private static void Spot(Transform parent, NpcSpotKind kind, Vector3 p)
        {
            var go = new GameObject("NpcSpot_" + kind);
            go.transform.SetParent(parent, false);
            go.transform.position = FreeSpot(p);
            go.AddComponent<NpcSpot>().kind = kind;
        }

        private static void BuildNpcSpots(Transform s)
        {
            for (var i = 0; i < 8; i++)
                Spot(s, NpcSpotKind.RollCall, new Vector3(Mathf.Lerp(RollCallArea.min.x + 1.5f, RollCallArea.max.x - 1.5f, (i % 4) / 3f), 0f, i < 4 ? -10.2f : -13.2f));
            foreach (var p in new[] { new Vector3(6f, 0f, 14.75f), new Vector3(6f, 0f, 18.7f), new Vector3(6f, 0f, 22.6f), new Vector3(15f, 0f, 14.75f), new Vector3(15f, 0f, 18.7f), new Vector3(15f, 0f, 22.6f), new Vector3(10.5f, 0f, 26.3f), new Vector3(10.5f, 0f, 11f) })
                Spot(s, NpcSpotKind.Canteen, p);
            foreach (var p in new[] { new Vector3(-104f, 0f, 38f), new Vector3(-92f, 0f, 38f), new Vector3(-104f, 0f, 26f), new Vector3(-92f, 0f, 26f), new Vector3(-98f, 0f, 32f), new Vector3(-88f, 0f, 18f), new Vector3(-100f, 0f, 18f), new Vector3(-95f, 0f, 9f) })
                Spot(s, NpcSpotKind.Yard, p);
            foreach (var p in new[] { new Vector3(-88f, 0f, -24f), new Vector3(-38f, 0f, -24f), new Vector3(-63.5f, 0f, -45f), new Vector3(-63.5f, 0f, -58f), new Vector3(-100f, 0f, -24f), new Vector3(-27f, 0f, -24f), new Vector3(-63.5f, 0f, -4f) })
                Spot(s, NpcSpotKind.Hall, p);
            foreach (var p in new[] { new Vector3(-71f, 0f, -36.5f), new Vector3(-75.5f, 0f, -32f), new Vector3(-56f, 0f, -36.5f), new Vector3(-51f, 0f, -31.5f) })
                Spot(s, NpcSpotKind.Showers, p);
            foreach (var p in new[] { new Vector3(8f, 0f, 45.3f), new Vector3(13f, 0f, 45.3f), new Vector3(18f, 0f, 45.3f), new Vector3(21.5f, 0f, 39.2f) })
                Spot(s, NpcSpotKind.Workshop, p);
        }

        private static Transform Anchor(Transform parent, string name, Vector3 p, float yaw)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f));
            return go.transform;
        }

        private static void Exit(Transform parent, RouteId route, Bounds area)
        {
            var go = new GameObject("Exit_" + route) { layer = 2 };
            go.transform.SetParent(parent, false);
            go.transform.position = area.center;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = area.size;
            go.AddComponent<ExitTrigger>().route = route;
        }

        private static void BuildExitsAndAnchors(Transform root, Cell detention, EscapeArea vent, EscapeArea maint, EscapeArea coop)
        {
            var exits = Group(root, "Exits");
            Exit(exits, RouteId.Vent, MinMax(vent.Exit.x - 1.2f, -0.5f, vent.Area.min.z, vent.Area.max.x, 2.5f, vent.Area.max.z));
            Exit(exits, RouteId.Maint, MinMax(maint.Exit.x - 1.5f, -0.5f, maint.Area.min.z, maint.Area.max.x, 2.5f, maint.Area.max.z));
            Exit(exits, RouteId.Coop, MinMax(coop.Area.min.x, -0.5f, coop.Area.min.z, coop.Area.max.x, 2.5f, coop.Exit.z + 1.5f));
            Exit(exits, RouteId.Gate, MinMax(-15f, -0.5f, 77f, -7f, 2.5f, 83f));

            var anchors = new GameObject("SceneAnchors").AddComponent<SceneAnchors>();
            anchors.transform.SetParent(root, false);
            var a = anchors.transform;
            var chair = Props("SM_Prop_Chair_05").FirstOrDefault();
            var chairYaw = chair != null ? chair.eulerAngles.y : 266f;
            anchors.executionChair = Anchor(a, "ExecutionChair", chair != null ? new Vector3(chair.position.x, ElectricChair.y, chair.position.z) : ElectricChair, chairYaw);
            var chairPos = anchors.executionChair.position;
            anchors.executionCamera = Anchor(a, "ExecutionCamera", chairPos + Quaternion.Euler(0f, chairYaw, 0f) * new Vector3(0f, 1.55f, 3.2f), 0f);
            anchors.executionCamera.LookAt(chairPos + Vector3.up * 1.0f);
            var cellCenter = new Vector3(detention.Box.center.x, 0f, detention.Box.center.z);
            anchors.detentionPoint = Anchor(a, "DetentionPoint", FreeSpot(cellCenter + detention.Inward * 0.6f, detention.Box), YawTo(cellCenter, detention.DoorInside));
            anchors.ventEntry = Anchor(a, "VentEntry", FreeSpot(vent.Entry), YawTo(vent.Entry, vent.Exit));
            anchors.ventExit = Anchor(a, "VentExit", vent.Exit, YawTo(vent.Entry, vent.Exit));
            anchors.maintEntry = Anchor(a, "MaintEntry", FreeSpot(maint.Entry), YawTo(maint.Entry, maint.Exit));
            anchors.maintExit = Anchor(a, "MaintExit", maint.Exit, YawTo(maint.Entry, maint.Exit));
            anchors.coopGate = Anchor(a, "CoopGate", FreeSpot(coop.Entry), YawTo(coop.Entry, coop.Exit));
            anchors.coopExit = Anchor(a, "CoopExit", coop.Exit, YawTo(coop.Entry, coop.Exit));
            anchors.gateEntry = Anchor(a, "GateEntry", FreeSpot(new Vector3(-11f, 0f, 72.6f)), 0f);
            anchors.gateExit = Anchor(a, "GateExit", new Vector3(-11f, 0f, 80f), 0f);
        }

        // ------------------------------------------------------------------ presentation

        private static void BuildCameras(Transform parent)
        {
            var picks = new (string prop, Vector3 near, string label)[]
            {
                ("SM_Prop_Security_Camera_01", new Vector3(-89.1f, 2f, -21.3f), "Westflügel"),
                ("SM_Prop_Security_Camera_01", new Vector3(-37.1f, 2f, -26.7f), "Ostflügel"),
                ("SM_Prop_Security_Camera_01", new Vector3(-60.7f, 2f, -39.3f), "Südflügel"),
                ("SM_Prop_Security_Camera_02", new Vector3(14f, 3f, 18f), "Kantine"),
            };
            var index = 0;
            foreach (var (prop, near, label) in picks)
            {
                var t = Nearest(prop, near, prop.EndsWith("02") ? 15f : 3f);
                if (t == null) continue;
                var b = WorldBounds(t);
                var flat = t.forward;
                flat.y = 0f;
                AddCamera(parent, index++, label, b.center, b.center + flat.normalized * 8f + Vector3.down * 3.2f);
            }
            // The yard has no camera prop: mount one on the entrance tower, looking along the north lawn.
            AddCamera(parent, index, "Hof", new Vector3(-84.2f, 3.6f, 44.6f), new Vector3(-100f, 0f, 22f));
        }

        private static void AddCamera(Transform parent, int index, string label, Vector3 position, Vector3 lookAt)
        {
            var go = new GameObject("SecurityCamera_" + index);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.LookAt(lookAt);
            var cam = go.AddComponent<SecurityCamera>();
            cam.index = index;
            cam.label = label;
            cam.range = 26f;
        }

        private static void BuildAlarmLights(Transform parent)
        {
            foreach (var p in new[] { new Vector3(-88f, 2.6f, -24f), new Vector3(-38f, 2.6f, -24f), new Vector3(-63.5f, 2.6f, -47f), new Vector3(-63.5f, 2.6f, -20.2f), new Vector3(14f, 3f, 18f), new Vector3(14f, 2.8f, 45f), new Vector3(-63.5f, 3.2f, -12f), new Vector3(-31.2f, 4.2f, 38.5f) })
            {
                var go = new GameObject("AlarmLight");
                go.transform.SetParent(parent, false);
                go.transform.position = p;
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.1f, 0.05f);
                light.range = 16f;
                light.intensity = 4f;
                go.AddComponent<AlarmLight>();
            }
        }

        private static void Sign(string text, Vector3 position, Color color, float range = 35f, bool large = true)
        {
            var go = new GameObject("Sign_" + text);
            go.transform.SetParent(s_signs, false);
            go.transform.position = position;
            var sign = go.AddComponent<RoomSign>();
            sign.text = text;
            sign.color = color;
            sign.range = range;
            sign.large = large;
        }

        private static void BuildSigns(List<Cell> cells, Cell detention, EscapeArea maint, EscapeArea coop)
        {
            var cellsColor = new Color(0.55f, 0.75f, 1f);
            var danger = new Color(1f, 0.35f, 0.3f);
            var security = new Color(0.45f, 0.55f, 1f);
            Sign("Zellentrakt West", new Vector3(-88f, 2.6f, -24f), cellsColor);
            Sign("Zellentrakt Ost", new Vector3(-38f, 2.6f, -24f), cellsColor);
            Sign("Zellentrakt Süd", new Vector3(-63.5f, 2.6f, -47f), cellsColor);
            Sign("Kontrollpunkt", new Vector3(-63.5f, 2.6f, -20.4f), cellsColor);
            Sign("Sicherheitsbüro (Wärter)", new Vector3(SecurityOffice.center.x, 3.9f, SecurityOffice.center.z), security);
            Sign("Duschen", new Vector3(-73.5f, 2.5f, -34f), new Color(0.5f, 0.9f, 1f));
            Sign("Duschen", new Vector3(-53.5f, 2.5f, -31.5f), new Color(0.5f, 0.9f, 1f));
            Sign("Hinrichtungsraum", new Vector3(-63.5f, 5.6f, -24f), danger);
            Sign("Arrestzelle", detention.DoorInside + Vector3.up * 2.4f - detention.Inward * 1.6f, danger, 15f, false);
            Sign("Appellplatz", new Vector3(-63.5f, 2.4f, -12f), new Color(1f, 0.85f, 0.3f));
            Sign("Hof", new Vector3(-98f, 3f, 24f), new Color(0.6f, 0.9f, 0.4f));
            Sign("Hoftor", coop.GateCenter + Vector3.up * 2.6f, new Color(0.9f, 0.9f, 0.9f), 20f, false);
            Sign("Wartungstor", maint.GateCenter + Vector3.up * 2.6f, new Color(0.9f, 0.9f, 0.9f), 20f, false);
            Sign("Kantine", new Vector3(14f, 2.6f, 18f), new Color(1f, 0.7f, 0.4f));
            Sign("Werkstatt", new Vector3(14f, 2.6f, 45f), new Color(1f, 0.6f, 0.3f));
            Sign("Krankenstation", new Vector3(-23.5f, 3.8f, 8f), new Color(1f, 1f, 1f));
            Sign("Waffenkammer (Wärter)", new Vector3(-19.5f, 3.8f, 25.5f), security);
            Sign("Empfang", new Vector3(-11f, 2.6f, 60f), Color.white);
            Sign("Haupttor", new Vector3(-11f, 2.8f, 74.2f), new Color(0.9f, 0.9f, 0.9f), 25f, false);
            Sign("Lüftungsgitter", new Vector3(-53.4f, 2.4f, -36.6f), new Color(0.6f, 0.7f, 0.9f), 10f, false);
            foreach (var c in cells)
                Sign($"Zelle {c.Index + 1}", new Vector3(c.DoorInside.x, 2.5f, c.DoorInside.z) - c.Inward * 1.2f, cellsColor, 10f, false);
        }
    }
}
