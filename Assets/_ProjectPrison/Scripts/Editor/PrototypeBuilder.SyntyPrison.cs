using System.Collections.Generic;
using System.Linq;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Items;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Services.Round;
using ProjectPrison.World;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectPrison.EditorTools
{
    /// <summary>
    /// Low-poly prison (Phase 2, ART-01, MAP-01/02) built from the Synty POLYGON Generic modular kit on its 2.5 m grid.
    /// Synty assets are referenced, never modified. Gameplay objects (zones, interaction points, doors, exits) are the
    /// project's own components; Synty props are only their visuals.
    ///
    /// Layout (metres): building x 0..50, z 0..35. South wing: canteen, workshop, showers, infirmary. Hall z 12.5..17.5.
    /// Cell block x 0..35 with 2 x 12 cells and a corridor. East wing: security office, detention, execution room.
    /// Walled yard x -30..0 with roll-call area. Exits: vent tunnel (showers), maintenance yard (workshop),
    /// yard gate (coop), main gate (west).
    /// </summary>
    public static partial class PrototypeBuilder
    {
        private const float T = 2.5f;

        private enum Edge
        {
            Wall,
            Window,
            Doorway,
            Gap,
        }

        private static string BuildSyntyPrison(Materials m)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.transform.SetPositionAndRotation(new Vector3(5f, 55f, -40f), Quaternion.Euler(52f, 0f, 0f));
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 600f;
            cam.fieldOfView = 75f;
            cam.gameObject.AddComponent<AudioListener>();
            cam.gameObject.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.25f;
            sun.color = new Color(1f, 0.95f, 0.86f);
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            var sky = FindMaterial("Skybox_Generic");
            if (sky != null) RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.68f, 0.78f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.55f, 0.52f);
            RenderSettings.ambientGroundColor = new Color(0.35f, 0.32f, 0.28f);
            BuildPostProcessing();

            var root = new GameObject("Prison").transform;
            var building = Group(root, "Building");
            var yard = Group(root, "Yard");
            var props = Group(root, "Props");

            BuildGround(root, m);
            BuildBuildingShell(building, m);
            BuildYard(yard, m);
            BuildEscapeAreas(root, m);
            BuildDecor(props, m);

            var zones = Group(root, "Zones");
            BuildSyntyZones(zones);

            var spawns = Group(root, "SpawnPoints");
            for (var c = 0; c < 24; c++)
            {
                var (x, z0, z1, north) = CellRect(c);
                var front = north ? z0 + 1.2f : z1 - 1.2f;
                var back = north ? z1 - 1.3f : z0 + 1.3f;
                AddSpawn(spawns, $"Spawn_Inmate_{c * 2:00}", new Vector3(x + 1.25f, 0f, front), north ? 180f : 0f, Role.Inmate);
                AddSpawn(spawns, $"Spawn_Inmate_{c * 2 + 1:00}", new Vector3(x + 1.25f, 0f, (front + back) * 0.5f), north ? 180f : 0f, Role.Inmate);
            }
            AddSpawn(spawns, "Spawn_Guard_00", new Vector3(37.5f, 0f, 22f), 0f, Role.Guard);
            AddSpawn(spawns, "Spawn_Guard_01", new Vector3(39.5f, 0f, 22f), 0f, Role.Guard);
            AddSpawn(spawns, "Spawn_Guard_02", new Vector3(37.5f, 0f, 24.5f), 0f, Role.Guard);

            var points = Group(root, "Interactables");
            BuildSyntyInteractables(points, m);

            var doors = Group(root, "Doors");
            SyntyDoor(doors, ServerMatch.DoorSecurity, new Vector3(36.25f, 1.1f, 17.5f), new Vector3(2.2f, 2.2f, 0.25f), 0f, "SM_Bld_Base_Door_01", false);
            SyntyDoor(doors, ServerMatch.DoorDetention, new Vector3(42.5f, 1.1f, 21.25f), new Vector3(0.25f, 2.2f, 2.2f), 90f, "SM_Bld_Base_Door_01", true);
            SyntyDoor(doors, ServerMatch.DoorMaint, new Vector3(23.75f, 1.1f, 0f), new Vector3(2.2f, 2.2f, 0.25f), 0f, "SM_Bld_Base_Door_01", false);
            SyntyDoor(doors, ServerMatch.DoorVentGrate, new Vector3(36.25f, 0.6f, 0f), new Vector3(1.4f, 1.2f, 0.25f), 0f, null, false);
            SyntyDoor(doors, ServerMatch.DoorYardGate, new Vector3(-13.75f, 1.5f, -5f), new Vector3(2.4f, 3f, 0.3f), 0f, "SM_Bld_Base_Door_Large_01", false);
            SyntyDoor(doors, ServerMatch.DoorMainGate, new Vector3(-30f, 1.5f, 16.25f), new Vector3(0.3f, 3f, 2.4f), 90f, "SM_Bld_Base_Door_Large_01", false);

            var items = Group(root, "ItemAnchors");
            foreach (var p in new[] { new Vector3(4f, 0.8f, 4f), new Vector3(26f, 0.8f, 9.5f), new Vector3(38.5f, 0f, 2f), new Vector3(-27f, 0f, 37f), new Vector3(46f, 0f, 2f), new Vector3(1.2f, 0f, 27f) })
                TokenAnchor(items, p, ItemKind.VentToken);
            foreach (var p in new[] { new Vector3(14f, 0.8f, 8f), new Vector3(20f, 0f, 2f), new Vector3(33.6f, 0f, 27f), new Vector3(-26f, 0f, -2f), new Vector3(44f, 0f, 10f), new Vector3(6f, 0f, 15.5f) })
                TokenAnchor(items, p, ItemKind.MaintToken);
            AddItemAnchor(items, "Broom_A", new Vector3(10f, 0f, 16.5f), false, ItemKind.Broom);
            AddItemAnchor(items, "Broom_B", new Vector3(32f, 0f, 9f), false, ItemKind.Broom);
            AddItemAnchor(items, "Tray_A", new Vector3(5f, 0.8f, 7f), false, ItemKind.Tray);
            AddItemAnchor(items, "Tray_B", new Vector3(9f, 0.8f, 7f), false, ItemKind.Tray);
            AddItemAnchor(items, "Tray_C", new Vector3(13f, 0.8f, 4f), false, ItemKind.Tray);
            AddItemAnchor(items, "Note_A", new Vector3(27f, 0f, 26f), false, ItemKind.Note);

            var spots = Group(root, "NpcSpots");
            for (var i = 0; i < 8; i++) AddSpot(spots, NpcSpotKind.RollCall, new Vector3(-18f + (i % 4) * 2.5f, 0f, 13f + (i / 4) * 3.5f));
            foreach (var p in new[] { new Vector3(3f, 0f, 5.5f), new Vector3(7f, 0f, 5.5f), new Vector3(11f, 0f, 5.5f), new Vector3(3f, 0f, 8.5f), new Vector3(7f, 0f, 8.5f), new Vector3(11f, 0f, 8.5f), new Vector3(15f, 0f, 10f), new Vector3(15f, 0f, 3f) })
                AddSpot(spots, NpcSpotKind.Canteen, p);
            foreach (var p in new[] { new Vector3(-25f, 0f, 35f), new Vector3(-25f, 0f, 0f), new Vector3(-5f, 0f, 36f), new Vector3(-5f, 0f, -1f), new Vector3(-27f, 0f, 18f), new Vector3(-8f, 0f, 26f), new Vector3(-22f, 0f, 28f), new Vector3(-12f, 0f, 4f) })
                AddSpot(spots, NpcSpotKind.Yard, p);
            foreach (var p in new[] { new Vector3(4f, 0f, 15f), new Vector3(15f, 0f, 14f), new Vector3(26f, 0f, 16f), new Vector3(34f, 0f, 14f), new Vector3(8f, 0f, 26f), new Vector3(22f, 0f, 26f), new Vector3(45f, 0f, 8f) })
                AddSpot(spots, NpcSpotKind.Hall, p);
            foreach (var p in new[] { new Vector3(32f, 0f, 6f), new Vector3(36f, 0f, 9f), new Vector3(38f, 0f, 4f), new Vector3(33f, 0f, 2.5f) })
                AddSpot(spots, NpcSpotKind.Showers, p);
            foreach (var p in new[] { new Vector3(20f, 0f, 9f), new Vector3(24f, 0f, 6f), new Vector3(28f, 0f, 10f), new Vector3(21f, 0f, 3f) })
                AddSpot(spots, NpcSpotKind.Workshop, p);

            var exits = Group(root, "Exits");
            AddExit(exits, RouteId.Vent, new Vector3(36.25f, 1f, -11f), new Vector3(1.6f, 2f, 2f));
            AddExit(exits, RouteId.Maint, new Vector3(23.75f, 1f, -9f), new Vector3(5f, 2f, 2f));
            AddExit(exits, RouteId.Coop, new Vector3(-13.75f, 1f, -13f), new Vector3(6f, 2f, 3f));
            AddExit(exits, RouteId.Gate, new Vector3(-38f, 1f, 16.25f), new Vector3(3f, 2f, 7f));

            var anchors = new GameObject("SceneAnchors").AddComponent<SceneAnchors>();
            anchors.executionChair = Anchor(anchors.transform, "ExecutionChair", new Vector3(46.25f, 0f, 32.45f), 180f);
            anchors.executionCamera = Anchor(anchors.transform, "ExecutionCamera", new Vector3(46.25f, 2.3f, 27.5f), 0f);
            anchors.executionCamera.LookAt(new Vector3(46.25f, 1.1f, 32f));
            anchors.detentionPoint = Anchor(anchors.transform, "DetentionPoint", new Vector3(46.25f, 0f, 21f), 0f);
            anchors.ventEntry = Anchor(anchors.transform, "VentEntry", new Vector3(36.25f, 0f, 1.1f), 180f);
            anchors.ventExit = Anchor(anchors.transform, "VentExit", new Vector3(36.25f, 0f, -11f), 180f);
            anchors.maintEntry = Anchor(anchors.transform, "MaintEntry", new Vector3(23.75f, 0f, 1.3f), 180f);
            anchors.maintExit = Anchor(anchors.transform, "MaintExit", new Vector3(23.75f, 0f, -9f), 180f);
            anchors.coopGate = Anchor(anchors.transform, "CoopGate", new Vector3(-13.75f, 0f, -3.5f), 180f);
            anchors.coopExit = Anchor(anchors.transform, "CoopExit", new Vector3(-13.75f, 0f, -13f), 180f);
            anchors.gateEntry = Anchor(anchors.transform, "GateEntry", new Vector3(-28.5f, 0f, 16.25f), 270f);
            anchors.gateExit = Anchor(anchors.transform, "GateExit", new Vector3(-38f, 0f, 16.25f), 270f);

            var cameras = Group(root, "SecurityCameras");
            SecurityCam(cameras, 0, "Korridor West", new Vector3(0.6f, 2.7f, 13.1f), new Vector3(30f, 0f, 15f), m);
            SecurityCam(cameras, 1, "Korridor Ost", new Vector3(49.3f, 2.7f, 16.9f), new Vector3(20f, 0f, 15f), m);
            SecurityCam(cameras, 2, "Hof", new Vector3(-0.6f, 2.8f, 39.2f), new Vector3(-16f, 0f, 15f), m);
            SecurityCam(cameras, 3, "Kantine", new Vector3(17f, 2.7f, 12f), new Vector3(5f, 0f, 3f), m);
            SecurityCam(cameras, 4, "Zellengang", new Vector3(34.4f, 2.7f, 29.4f), new Vector3(5f, 0f, 25f), m);

            var alarmLights = Group(root, "AlarmLights");
            foreach (var p in new[] { new Vector3(10f, 2.7f, 15f), new Vector3(40f, 2.7f, 15f), new Vector3(17f, 2.7f, 26f), new Vector3(-1f, 2.8f, 20f), new Vector3(8f, 2.7f, 6f) })
            {
                var go = new GameObject("AlarmLight");
                go.transform.SetParent(alarmLights, false);
                go.transform.position = p;
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.1f, 0.05f);
                light.range = 14f;
                light.intensity = 4f;
                go.AddComponent<AlarmLight>();
            }

            Physics.SyncTransforms();
            var navData = NavMeshBaker.BuildData();
            navData.name = "Prison_NavMesh";
            var navPath = ContentDir + "/Prison_NavMesh.asset";
            AssetDatabase.DeleteAsset(navPath);
            AssetDatabase.CreateAsset(navData, navPath);
            new GameObject("NavMesh").AddComponent<PrebakedNavMesh>().data = navData;

            var path = $"{SceneDir}/Prison_Prototype.unity";
            EditorSceneManager.SaveScene(scene, path);
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            foreach (var no in Object.FindObjectsByType<NetworkObject>(FindObjectsInactive.Include)) EditorUtility.SetDirty(no);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return path;
        }

        // ------------------------------------------------------------------ layout helpers

        /// <summary>Cell rectangle: index 0..11 south row (door to the north), 12..23 north row (door to the south).</summary>
        private static (float x, float z0, float z1, bool north) CellRect(int index)
        {
            var north = index >= 12;
            var column = index % 12;
            var x = T * (1 + column);
            return north ? (x, 30f, 35f, true) : (x, 17.5f, 22.5f, false);
        }

        private static Transform Group(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static GameObject Place(GameObject prefab, Transform parent, Vector3 position, float yaw, Vector3? scale = null)
        {
            if (prefab == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            if (scale.HasValue) go.transform.localScale = scale.Value;
            go.isStatic = true;
            return go;
        }

        private static readonly Dictionary<string, GameObject> PrefabCache = new Dictionary<string, GameObject>();

        private static GameObject S(string name)
        {
            if (PrefabCache.TryGetValue(name, out var cached) && cached != null) return cached;
            var prefab = SyntyPrefab(name);
            PrefabCache[name] = prefab;
            return prefab;
        }

        private static Material FindMaterial(string shaderOrName)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Synty/PolygonGeneric" }))
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (mat != null && (mat.name.Contains(shaderOrName) || (mat.shader != null && mat.shader.name.EndsWith(shaderOrName)))) return mat;
            }
            return null;
        }

        /// <summary>Edge pieces along X at grid line z (metres), from tile i0 to i1 (exclusive).</summary>
        private static void EdgeX(Transform parent, float z, int i0, int i1, Dictionary<int, Edge> overrides = null)
        {
            for (var i = i0; i < i1; i++)
            {
                var kind = overrides != null && overrides.TryGetValue(i, out var o) ? o : Edge.Wall;
                PlaceEdge(parent, kind, new Vector3((i + 1) * T, 0f, z), 0f);
            }
        }

        /// <summary>Edge pieces along Z at grid line x (metres), from tile j0 to j1 (exclusive).</summary>
        private static void EdgeZ(Transform parent, float x, int j0, int j1, Dictionary<int, Edge> overrides = null)
        {
            for (var j = j0; j < j1; j++)
            {
                var kind = overrides != null && overrides.TryGetValue(j, out var o) ? o : Edge.Wall;
                PlaceEdge(parent, kind, new Vector3(x, 0f, j * T), 90f);
            }
        }

        private static void PlaceEdge(Transform parent, Edge kind, Vector3 position, float yaw)
        {
            switch (kind)
            {
                case Edge.Wall: Place(S("SM_Bld_Base_Wall_01"), parent, position, yaw); break;
                case Edge.Window: Place(S("SM_Bld_Base_Wall_Window_01"), parent, position, yaw); break;
                case Edge.Doorway: Place(S("SM_Bld_Base_Wall_Door_01"), parent, position, yaw); break;
            }
        }

        private static Dictionary<int, Edge> Ov(params (int index, Edge edge)[] entries) => entries.ToDictionary(e => e.index, e => e.edge);

        // ------------------------------------------------------------------ geometry

        private static void BuildGround(Transform root, Materials m)
        {
            var grass = TriplanarMaterial("Ground_Grass", null);
            var dirt = TriplanarMaterial("Ground_Dirt", "Generic_Dirt");
            var concrete = TriplanarMaterial("Floor_Concrete", "Generic_Concrete");
            Primitive(PrimitiveType.Cube, "Ground", root, new Vector3(5f, -0.1f, 12.5f), new Vector3(140f, 0.2f, 110f), grass ?? m.Yard, true).isStatic = true;
            Primitive(PrimitiveType.Cube, "Yard_Ground", root, new Vector3(-15f, -0.08f, 17.5f), new Vector3(30f, 0.2f, 45f), dirt ?? m.Floor, true).isStatic = true;
            Primitive(PrimitiveType.Cube, "Building_Floor", root, new Vector3(25f, -0.07f, 17.5f), new Vector3(50f, 0.2f, 35f), concrete ?? m.Floor, true).isStatic = true;
            Primitive(PrimitiveType.Cube, "Escape_Ground", root, new Vector3(23.75f, -0.075f, -5f), new Vector3(7.5f, 0.2f, 10f), dirt ?? m.Floor, true).isStatic = true;
            Primitive(PrimitiveType.Cube, "Pen_Ground_S", root, new Vector3(-13.75f, -0.075f, -10f), new Vector3(7.5f, 0.2f, 10f), dirt ?? m.Floor, true).isStatic = true;
            Primitive(PrimitiveType.Cube, "Pen_Ground_W", root, new Vector3(-36.25f, -0.075f, 16.25f), new Vector3(12.5f, 0.2f, 7.5f), dirt ?? m.Floor, true).isStatic = true;
            var ceilings = Group(root, "Ceilings");
            for (var i = 0; i < 20; i++)
                for (var j = 0; j < 14; j++)
                {
                    var c = Place(S("SM_Bld_Base_Ceiling_01"), ceilings, new Vector3((i + 1) * T, 3f, j * T), 0f);
                    if (c != null) foreach (var r in c.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
                }
            Decal(root, "RollCall_Area", new Vector3(-14.5f, 0.03f, 16.25f), new Vector2(10f, 12.5f), m.RollCall);
            Decal(root, "Security_Floor", new Vector3(38.75f, 0.035f, 26.25f), new Vector2(7.5f, 17.5f), m.Security);
            Decal(root, "Detention_Floor", new Vector3(46.25f, 0.035f, 21.25f), new Vector2(7.5f, 7.5f), m.Danger);
            Decal(root, "Showers_Floor", new Vector3(35f, 0.035f, 6.25f), new Vector2(10f, 12.5f), m.Showers);
        }

        /// <summary>Project-owned copy of the Synty triplanar material with another top/side texture (Synty assets stay untouched).</summary>
        private static Material TriplanarMaterial(string name, string textureName)
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>("Assets/Synty/PolygonGeneric/Materials/Generic_Triplanar_Grass_01.mat");
            if (source == null) return null;
            var path = $"{MaterialDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(source);
                AssetDatabase.CreateAsset(mat, path);
            }
            else mat.CopyPropertiesFromMaterial(source);
            if (textureName != null)
            {
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Synty/PolygonGeneric/Textures/{textureName}.png");
                mat.SetTexture("_Triplanar_Texture_Top", texture);
                mat.SetTexture("_Triplanar_Texture_Side", texture);
                mat.SetTexture("_Triplanar_Texture_Bottom", texture);
                mat.SetFloat("_Enable_Triplanar_Normals", 0f);
                mat.DisableKeyword("_ENABLE_TRIPLANAR_NORMALS_ON");
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void BuildBuildingShell(Transform b, Materials m)
        {
            // Exterior
            EdgeX(b, 0f, 0, 20, Ov((1, Edge.Window), (4, Edge.Window), (9, Edge.Gap), (14, Edge.Gap), (17, Edge.Window)));
            EdgeX(b, 35f, 0, 20, Ov((16, Edge.Window), (18, Edge.Window)));
            EdgeZ(b, 0f, 0, 14, Ov((1, Edge.Window), (3, Edge.Window), (5, Edge.Gap), (6, Edge.Gap)));
            EdgeZ(b, 50f, 0, 14, Ov((1, Edge.Window), (3, Edge.Window)));
            // Maintenance door frame and vent opening in the south wall
            Place(S("SM_Bld_Base_Wall_Door_01"), b, new Vector3(10 * T, 0f, 0f), 0f);
            Block(b, "Vent_Wall_L", new Vector3(35.3f, 1.5f, 0f), new Vector3(0.6f, 3f, 0.25f), m.Wall);
            Block(b, "Vent_Wall_R", new Vector3(37.2f, 1.5f, 0f), new Vector3(0.6f, 3f, 0.25f), m.Wall);
            Block(b, "Vent_Wall_Top", new Vector3(36.25f, 2.1f, 0f), new Vector3(1.3f, 1.8f, 0.25f), m.Wall);

            // Hall boundaries
            EdgeX(b, 12.5f, 0, 20, Ov((2, Edge.Doorway), (5, Edge.Doorway), (9, Edge.Doorway), (13, Edge.Doorway), (17, Edge.Doorway)));
            EdgeX(b, 17.5f, 0, 20, Ov((0, Edge.Doorway), (13, Edge.Doorway), (14, Edge.Doorway)));
            // South wing dividers
            EdgeZ(b, 17.5f, 0, 5);
            EdgeZ(b, 30f, 0, 5);
            EdgeZ(b, 40f, 0, 5);

            // Cell block: south row fronts (j9 line, z 22.5) and north row fronts (z 30)
            var southFront = new Dictionary<int, Edge> { { 0, Edge.Gap }, { 13, Edge.Gap } };
            for (var i = 1; i <= 12; i++) southFront[i] = Edge.Doorway;
            EdgeX(b, 22.5f, 0, 14, southFront);
            var northFront = new Dictionary<int, Edge>();
            for (var i = 1; i <= 12; i++) northFront[i] = Edge.Doorway;
            EdgeX(b, 30f, 0, 14, northFront);
            for (var i = 1; i <= 13; i++)
            {
                EdgeZ(b, i * T, 7, 9);
                EdgeZ(b, i * T, 12, 14);
            }
            // Cell block / security boundary
            EdgeZ(b, 35f, 7, 14);
            // Security internals
            EdgeX(b, 25f, 17, 20);
            EdgeZ(b, 42.5f, 7, 14, Ov((8, Edge.Gap), (12, Edge.Doorway)));
            Place(S("SM_Bld_Base_Wall_Door_01"), b, new Vector3(42.5f, 0f, 8 * T), 90f);
        }

        private static void BuildYard(Transform y, Materials m)
        {
            // Perimeter wall around the yard (prison wall), towers at the outer corners.
            for (var i = -12; i < 0; i++)
            {
                if (i != -6) PlaceEdge(y, Edge.Wall, new Vector3((i + 1) * T, 0f, -5f), 0f);
                PlaceEdge(y, Edge.Wall, new Vector3((i + 1) * T, 0f, 40f), 0f);
            }
            for (var j = -2; j < 16; j++)
                if (j != 6) PlaceEdge(y, Edge.Wall, new Vector3(-30f, 0f, j * T), 90f);
            PlaceEdge(y, Edge.Wall, new Vector3(0f, 0f, -5f), 90f);
            PlaceEdge(y, Edge.Wall, new Vector3(0f, 0f, -2.5f), 90f);
            PlaceEdge(y, Edge.Wall, new Vector3(0f, 0f, 35f), 90f);
            PlaceEdge(y, Edge.Wall, new Vector3(0f, 0f, 37.5f), 90f);
            foreach (var corner in new[] { new Vector3(-30f, 0f, -5f), new Vector3(-30f, 0f, 40f) })
            {
                Place(S("SM_Bld_Prison_Tower_Bottom_01"), y, corner, 0f);
                Place(S("SM_Bld_Prison_Tower_Middle_01"), y, corner + Vector3.up * 3f, 0f);
            }
            Place(S("SM_Gen_Prop_Plinth_01"), y, new Vector3(-12f, 0f, 30f), 0f);
            for (var i = 0; i < 6; i++) Place(S("SM_Gen_Env_Bush_0" + (1 + i % 4)), y, new Vector3(-28f + i * 4.5f, 0f, 38.6f), i * 60f);
            for (var i = 0; i < 4; i++) Place(S("SM_Gen_Env_Grass_0" + (1 + i)), y, new Vector3(-26f + i * 6f, 0f, -3.5f), i * 40f);
        }

        private static void BuildEscapeAreas(Transform root, Materials m)
        {
            var e = Group(root, "EscapeAreas");
            // Vent tunnel: crouch only (ceiling at 1.2 m).
            Block(e, "Vent_Wall_W", new Vector3(35.5f, 0.7f, -6.1f), new Vector3(0.2f, 1.4f, 12.3f), m.Accent);
            Block(e, "Vent_Wall_E", new Vector3(37.0f, 0.7f, -6.1f), new Vector3(0.2f, 1.4f, 12.3f), m.Accent);
            Block(e, "Vent_Ceiling", new Vector3(36.25f, 1.3f, -6.1f), new Vector3(1.7f, 0.2f, 12.3f), m.Accent);
            Block(e, "Vent_End", new Vector3(36.25f, 0.7f, -12.35f), new Vector3(1.7f, 1.4f, 0.2f), m.Accent);
            // Maintenance yard behind the workshop door.
            for (var j = -4; j < 0; j++)
            {
                PlaceEdge(e, Edge.Wall, new Vector3(20f, 0f, j * T), 90f);
                PlaceEdge(e, Edge.Wall, new Vector3(27.5f, 0f, j * T), 90f);
            }
            for (var i = 8; i < 11; i++) PlaceEdge(e, Edge.Wall, new Vector3((i + 1) * T, 0f, -10f), 0f);
            // Pens behind the yard gate and the main gate.
            for (var j = -6; j < -2; j++)
            {
                PlaceEdge(e, Edge.Wall, new Vector3(-17.5f, 0f, j * T), 90f);
                PlaceEdge(e, Edge.Wall, new Vector3(-10f, 0f, j * T), 90f);
            }
            for (var i = -7; i < -4; i++) PlaceEdge(e, Edge.Wall, new Vector3((i + 1) * T, 0f, -15f), 0f);
            for (var i = -17; i < -12; i++)
            {
                PlaceEdge(e, Edge.Wall, new Vector3((i + 1) * T, 0f, 12.5f), 0f);
                PlaceEdge(e, Edge.Wall, new Vector3((i + 1) * T, 0f, 20f), 0f);
            }
            for (var j = 5; j < 8; j++) PlaceEdge(e, Edge.Wall, new Vector3(-42.5f, 0f, j * T), 90f);
            Place(S("SM_Gen_Env_Background_Mountain_01"), e, new Vector3(-120f, -2f, 60f), 30f);
            Place(S("SM_Gen_Env_Background_Mountain_02"), e, new Vector3(120f, -2f, 80f), 200f);
            Place(S("SM_Gen_Env_Background_Mountain_03"), e, new Vector3(20f, -2f, 160f), 100f);
        }

        private static void BuildDecor(Transform p, Materials m)
        {
            // Canteen tables and chairs
            for (var row = 0; row < 2; row++)
                for (var col = 0; col < 3; col++)
                {
                    var c = new Vector3(3f + col * 4f, 0f, 5.5f + row * 3f);
                    Place(S("SM_Gen_Prop_Table_01"), p, c, 90f);
                    Place(S("SM_Gen_Prop_Chair_01"), p, c + new Vector3(0f, 0f, -0.9f), 0f);
                    Place(S("SM_Gen_Prop_Chair_01"), p, c + new Vector3(0f, 0f, 0.9f), 180f);
                }
            // Workshop
            Place(S("SM_Gen_Prop_Shelf_01"), p, new Vector3(18.3f, 0f, 6f), 90f);
            Place(S("SM_Gen_Prop_Crate_Preset_01"), p, new Vector3(28.5f, 0f, 2f), 0f);
            Place(S("SM_Gen_Prop_Plank_01"), p, new Vector3(27f, 0f, 11f), 30f);
            Place(S("SM_Gen_Bld_Pipe_Straight_01"), p, new Vector3(24f, 2.6f, 12f), 90f);
            // Infirmary
            Place(S("SM_Gen_Prop_Shelf_02"), p, new Vector3(49f, 0f, 6f), 270f);
            Place(S("SM_Gen_Prop_Medkit_01"), p, new Vector3(49f, 1.0f, 6f), 270f);
            // Security office desks
            Place(S("SM_Gen_Prop_Table_01"), p, new Vector3(38.75f, 0f, 31.5f), 0f);
            Place(S("SM_Gen_Prop_Table_01"), p, new Vector3(38.75f, 0f, 27f), 0f);
            Place(S("SM_Gen_Prop_Chair_01"), p, new Vector3(37.4f, 0f, 31.5f), 90f);
            // Hall ceiling lights and pipes
            for (var i = 0; i < 6; i++) Place(S("SM_Gen_Prop_Light_Roof_01"), p, new Vector3(4f + i * 8.5f, 3f, 15f), 0f);
            for (var i = 0; i < 5; i++) Place(S("SM_Gen_Bld_Pipe_Straight_02"), p, new Vector3(5f + i * 9f, 2.7f, 17.2f), 90f);
            // Cells: simple low-poly bunks are interaction points (built with the interactables).
            // Execution room: chair on a plinth
            Place(S("SM_Gen_Prop_Plinth_02"), p, new Vector3(46.25f, 0f, 33f), 0f);
            Block(p, "ElectricChair_Seat", new Vector3(46.25f, 0.5f, 32.6f), new Vector3(0.9f, 0.15f, 0.9f), m.Danger);
            Block(p, "ElectricChair_Back", new Vector3(46.25f, 1.1f, 33.05f), new Vector3(0.9f, 1.2f, 0.15f), m.Danger);
        }

        private static void BuildSyntyZones(Transform parent)
        {
            Zone(parent, ZoneKind.Hall, -1, new Vector3(25f, 1.5f, 15f), new Vector3(50f, 3f, 5f));
            Zone(parent, ZoneKind.CellBlock, -1, new Vector3(17.5f, 1.5f, 26.25f), new Vector3(35f, 3f, 7.5f));
            Zone(parent, ZoneKind.CellBlock, -1, new Vector3(1.25f, 1.5f, 20f), new Vector3(2.5f, 3f, 5f));
            Zone(parent, ZoneKind.CellBlock, -1, new Vector3(33.75f, 1.5f, 20f), new Vector3(2.5f, 3f, 5f));
            for (var c = 0; c < 24; c++)
            {
                var (x, z0, z1, _) = CellRect(c);
                Zone(parent, ZoneKind.Cell, c, new Vector3(x + T * 0.5f, 1.5f, (z0 + z1) * 0.5f), new Vector3(T, 3f, z1 - z0));
            }
            Zone(parent, ZoneKind.Canteen, -1, new Vector3(8.75f, 1.5f, 6.25f), new Vector3(17.5f, 3f, 12.5f));
            Zone(parent, ZoneKind.Workshop, -1, new Vector3(23.75f, 1.5f, 6.25f), new Vector3(12.5f, 3f, 12.5f));
            Zone(parent, ZoneKind.Showers, -1, new Vector3(35f, 1.5f, 6.25f), new Vector3(10f, 3f, 12.5f));
            Zone(parent, ZoneKind.Infirmary, -1, new Vector3(45f, 1.5f, 6.25f), new Vector3(10f, 3f, 12.5f));
            Zone(parent, ZoneKind.Security, -1, new Vector3(38.75f, 1.5f, 26.25f), new Vector3(7.5f, 3f, 17.5f));
            Zone(parent, ZoneKind.Detention, -1, new Vector3(46.25f, 1.5f, 21.25f), new Vector3(7.5f, 3f, 7.5f));
            Zone(parent, ZoneKind.Execution, -1, new Vector3(46.25f, 1.5f, 30f), new Vector3(7.5f, 3f, 10f));
            Zone(parent, ZoneKind.Yard, -1, new Vector3(-15f, 1.5f, 17.5f), new Vector3(30f, 3f, 45f));
            Zone(parent, ZoneKind.RollCall, -1, new Vector3(-14.5f, 1.5f, 16.25f), new Vector3(10f, 3f, 12.5f));
            Zone(parent, ZoneKind.EscapeArea, -1, new Vector3(36.25f, 1.5f, -6.1f), new Vector3(1.6f, 3f, 12.3f));
            Zone(parent, ZoneKind.EscapeArea, -1, new Vector3(23.75f, 1.5f, -5f), new Vector3(7.5f, 3f, 10f));
            Zone(parent, ZoneKind.EscapeArea, -1, new Vector3(-13.75f, 1.5f, -10f), new Vector3(7.5f, 3f, 10f));
            Zone(parent, ZoneKind.EscapeArea, -1, new Vector3(-36.25f, 1.5f, 16.25f), new Vector3(12.5f, 3f, 7.5f));
        }

        private static void BuildSyntyInteractables(Transform parent, Materials m)
        {
            var off = new Color(0.3f, 0.3f, 0.32f);
            for (var c = 0; c < 24; c++)
            {
                var (x, z0, z1, north) = CellRect(c);
                var bedZ = north ? z1 - 1.25f : z0 + 1.25f;
                var bed = Point(parent, $"Bed_{c}", $"Bett (Zelle {c + 1})", InteractableKind.Task, TaskKind.MakeBed, new Vector3(x + 0.55f, 0.3f, bedZ), new Vector3(0.9f, 0.6f, 2f), north ? 180f : 0f, m, new Color(0.55f, 0.58f, 0.62f), new Color(0.92f, 0.92f, 0.92f), cell: c);
                var top = Primitive(PrimitiveType.Cube, "Bunk_Top", bed.transform, new Vector3(0f, 1.15f, 0f), new Vector3(0.9f, 0.14f, 2f), m.Accent, true);
                top.isStatic = true;
                foreach (var post in new[] { new Vector3(-0.42f, 0.55f, -0.95f), new Vector3(0.42f, 0.55f, -0.95f), new Vector3(-0.42f, 0.55f, 0.95f), new Vector3(0.42f, 0.55f, 0.95f) })
                    Primitive(PrimitiveType.Cube, "Post", bed.transform, post, new Vector3(0.06f, 1.4f, 0.06f), m.Door, false);
                if (c % 5 == 2) Point(parent, $"Stash_Cell_{c}", "Karton", InteractableKind.Stash, TaskKind.None, new Vector3(x + 1.9f, 0.25f, north ? z1 - 0.6f : z0 + 0.6f), new Vector3(0.6f, 0.5f, 0.5f), 0f, m, off, off, visual: "SM_Gen_Prop_Cardboard_Box_01");
            }
            for (var i = 0; i < 3; i++)
                Point(parent, $"FoodCounter_{i}", "Essensausgabe", InteractableKind.Task, TaskKind.GetFood, new Vector3(3f + 2.6f * i, 0.5f, 0.9f), new Vector3(2.2f, 1f, 0.9f), 180f, m, off, Color.white, visual: "SM_Gen_Prop_Table_01");
            for (var i = 0; i < 2; i++)
                Point(parent, $"Stove_{i}", "Herd (Küchendienst)", InteractableKind.Task, TaskKind.Kitchen, new Vector3(12f + 2.5f * i, 0.5f, 0.9f), new Vector3(1.6f, 1f, 0.9f), 180f, m, off, new Color(1f, 0.5f, 0.2f), visual: "SM_Gen_Prop_Pot_01");
            for (var i = 0; i < 3; i++)
                Point(parent, $"Workbench_{i}", "Werkbank", InteractableKind.Task, TaskKind.Workbench, new Vector3(20.5f + 3.5f * i, 0.5f, 6f), new Vector3(2.2f, 1f, 1f), 0f, m, off, new Color(0.8f, 0.7f, 0.4f), visual: "SM_Gen_Prop_Table_01");
            Point(parent, "CleanSpot_0", "Putzstelle", InteractableKind.Task, TaskKind.Clean, new Vector3(12f, 0.3f, 13.6f), new Vector3(0.6f, 0.6f, 0.6f), 0f, m, off, new Color(0.4f, 0.8f, 1f), visual: "SM_Gen_Prop_Pot_02");
            Point(parent, "CleanSpot_1", "Putzstelle", InteractableKind.Task, TaskKind.Clean, new Vector3(30f, 0.3f, 16.4f), new Vector3(0.6f, 0.6f, 0.6f), 0f, m, off, new Color(0.4f, 0.8f, 1f), visual: "SM_Gen_Prop_Pot_02");
            Point(parent, "CleanSpot_2", "Putzstelle", InteractableKind.Task, TaskKind.Clean, new Vector3(33f, 0.3f, 10.5f), new Vector3(0.6f, 0.6f, 0.6f), 0f, m, off, new Color(0.4f, 0.8f, 1f), visual: "SM_Gen_Prop_Pot_02");

            // Escape stations
            Point(parent, "VentPanel", "Wartungsklappe", InteractableKind.VentPanel, TaskKind.None, new Vector3(38.2f, 1.2f, 0.25f), new Vector3(0.6f, 0.6f, 0.2f), 0f, m, new Color(0.25f, 0.3f, 0.5f), new Color(0.2f, 0.6f, 1f), visual: "SM_Gen_Prop_Keypad_01");
            Point(parent, "MaintStation", "Wartungsstation", InteractableKind.MaintStation, TaskKind.None, new Vector3(26f, 1.2f, 0.3f), new Vector3(0.6f, 0.8f, 0.3f), 0f, m, new Color(0.45f, 0.15f, 0.15f), new Color(1f, 0.3f, 0.2f), visual: "SM_Gen_Prop_Lever_02");
            Point(parent, "CoopSwitch_A", "Schalter A", InteractableKind.CoopSwitch, TaskKind.None, new Vector3(29.7f, 1.3f, 8f), new Vector3(0.2f, 0.7f, 0.6f), 270f, m, new Color(0.4f, 0.1f, 0.1f), new Color(0.2f, 1f, 0.3f), switchIndex: 0, visual: "SM_Gen_Prop_Lever_01");
            Point(parent, "CoopSwitch_B", "Schalter B", InteractableKind.CoopSwitch, TaskKind.None, new Vector3(0.3f, 1.3f, 6f), new Vector3(0.2f, 0.7f, 0.6f), 90f, m, new Color(0.4f, 0.1f, 0.1f), new Color(0.2f, 1f, 0.3f), switchIndex: 1, visual: "SM_Gen_Prop_Lever_01");

            // Security office
            Point(parent, "RecordsTerminal", "Aktencomputer", InteractableKind.RecordsTerminal, TaskKind.None, new Vector3(38.75f, 1.05f, 31.6f), new Vector3(0.9f, 0.6f, 0.5f), 180f, m, off, new Color(0.3f, 0.8f, 1f), visual: "SM_Gen_Prop_Screen_01");
            Point(parent, "CameraTerminal", "Kameramonitor", InteractableKind.CameraTerminal, TaskKind.None, new Vector3(38.75f, 1.05f, 27.1f), new Vector3(0.9f, 0.6f, 0.5f), 180f, m, off, new Color(0.3f, 1f, 0.6f), visual: "SM_Gen_Prop_Screen_01");
            Point(parent, "SecurityConsole", "Sicherheitskonsole", InteractableKind.SecurityConsole, TaskKind.None, new Vector3(35.4f, 1.2f, 33f), new Vector3(0.3f, 0.6f, 0.6f), 90f, m, new Color(0.2f, 0.2f, 0.35f), new Color(1f, 0.3f, 0.3f), visual: "SM_Gen_Prop_Switch_01");
            Point(parent, "GateConsole_Office", "Torsteuerung", InteractableKind.GateConsole, TaskKind.None, new Vector3(35.4f, 1.2f, 29.5f), new Vector3(0.3f, 0.6f, 0.6f), 90f, m, off, new Color(1f, 0.8f, 0.2f), visual: "SM_Gen_Prop_Switch_01");
            Point(parent, "AlarmTerminal", "Alarmknopf", InteractableKind.AlarmTerminal, TaskKind.None, new Vector3(42.2f, 1.3f, 33.5f), new Vector3(0.3f, 0.4f, 0.4f), 270f, m, new Color(0.5f, 0.05f, 0.05f), new Color(1f, 0.1f, 0.1f), visual: "SM_Gen_Prop_Button_01");
            Point(parent, "FacilityPanel", "Anlagenprüfung", InteractableKind.Task, TaskKind.FacilityCheck, new Vector3(42.2f, 1.3f, 28f), new Vector3(0.3f, 0.6f, 0.6f), 270f, m, off, new Color(0.3f, 1f, 0.5f), visual: "SM_Gen_Prop_Keypad_01");
            Point(parent, "FuseBox", "Sicherungskasten", InteractableKind.FuseBox, TaskKind.None, new Vector3(42.2f, 1.3f, 24f), new Vector3(0.3f, 0.7f, 0.7f), 270f, m, off, new Color(1f, 0.9f, 0.2f), visual: "SM_Gen_Prop_Switch_01");
            Point(parent, "DoorButton_Outside", "Sicherheitstür", InteractableKind.DoorButton, TaskKind.None, new Vector3(38.2f, 1.2f, 17.2f), new Vector3(0.3f, 0.3f, 0.2f), 180f, m, off, new Color(0.3f, 1f, 0.3f), door: ServerMatch.DoorSecurity, visual: "SM_Gen_Prop_Button_02");
            Point(parent, "DoorButton_Inside", "Sicherheitstür", InteractableKind.DoorButton, TaskKind.None, new Vector3(38.2f, 1.2f, 17.8f), new Vector3(0.3f, 0.3f, 0.2f), 0f, m, off, new Color(0.3f, 1f, 0.3f), door: ServerMatch.DoorSecurity, visual: "SM_Gen_Prop_Button_02");

            // Yard
            Point(parent, "RollCallBoard", "Appelltafel", InteractableKind.RollCallBoard, TaskKind.RollCallCheck, new Vector3(-8.5f, 1.4f, 23.5f), new Vector3(1.4f, 0.9f, 0.15f), 180f, m, new Color(0.55f, 0.4f, 0.25f), new Color(1f, 0.9f, 0.3f));
            Point(parent, "GateConsole_Yard", "Torsteuerung", InteractableKind.GateConsole, TaskKind.None, new Vector3(-29.6f, 1.2f, 19.5f), new Vector3(0.3f, 0.6f, 0.6f), 90f, m, off, new Color(1f, 0.8f, 0.2f), visual: "SM_Gen_Prop_Switch_01");
            Point(parent, "Stash_Yard", "Fass", InteractableKind.Stash, TaskKind.None, new Vector3(-28.5f, 0.6f, 2f), new Vector3(0.8f, 1.2f, 0.8f), 0f, m, off, off, visual: "SM_Gen_Prop_Barrel_Wood_01");
            Point(parent, "Stash_Workshop", "Kiste", InteractableKind.Stash, TaskKind.None, new Vector3(28.7f, 0.45f, 11.5f), new Vector3(0.9f, 0.9f, 0.9f), 0f, m, off, off, visual: "SM_Gen_Prop_Crate_01");
            Point(parent, "Stash_Canteen", "Sack", InteractableKind.Stash, TaskKind.None, new Vector3(16.6f, 0.4f, 11.5f), new Vector3(0.7f, 0.8f, 0.7f), 0f, m, off, off, visual: "SM_Gen_Prop_Sack_01");

            // Notice boards: they show hints only for routes that exist this round (ESC-06).
            Point(parent, "HintBoard_Canteen", "Aushang", InteractableKind.HintBoard, TaskKind.None, new Vector3(9f, 1.6f, 12.3f), new Vector3(1.2f, 0.9f, 0.1f), 180f, m, new Color(0.55f, 0.4f, 0.25f), new Color(0.55f, 0.4f, 0.25f));
            Point(parent, "HintBoard_Hall", "Aushang", InteractableKind.HintBoard, TaskKind.None, new Vector3(28f, 1.6f, 17.3f), new Vector3(1.2f, 0.9f, 0.1f), 180f, m, new Color(0.55f, 0.4f, 0.25f), new Color(0.55f, 0.4f, 0.25f));
            Point(parent, "HintBoard_Yard", "Aushang", InteractableKind.HintBoard, TaskKind.None, new Vector3(-0.3f, 1.6f, 25f), new Vector3(0.1f, 0.9f, 1.2f), 270f, m, new Color(0.55f, 0.4f, 0.25f), new Color(0.55f, 0.4f, 0.25f));

            // Showers: clogged drain (event repair point)
            Point(parent, "Drain", "Abfluss", InteractableKind.RepairPoint, TaskKind.Repair, new Vector3(39f, 0.3f, 10.5f), new Vector3(0.8f, 0.6f, 0.8f), 0f, m, off, new Color(0.5f, 0.35f, 0.2f), visual: "SM_Gen_Prop_Barrel_Metal_01");
        }

        private static GameObject Point(Transform parent, string objectName, string displayName, InteractableKind kind, TaskKind task, Vector3 position, Vector3 size, float yaw,
            Materials m, Color off, Color on, int cell = -1, int switchIndex = 0, string door = null, string visual = null)
        {
            var root = new GameObject(objectName);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            root.AddComponent<NetworkObject>();
            var interactable = root.AddComponent<Interactable>();
            var body = Primitive(PrimitiveType.Cube, "Body", root.transform, Vector3.zero, size, m.Indicator, true);
            Renderer indicator = body.GetComponent<Renderer>();

            var prefab = visual != null ? S(visual) : null;
            if (prefab != null)
            {
                body.GetComponent<Renderer>().enabled = false;
                var v = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                v.transform.localPosition = new Vector3(0f, -size.y * 0.5f, 0f);
                v.transform.localRotation = Quaternion.identity;
                foreach (var c in v.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                // Small status light so state changes stay readable on Synty props.
                var led = Primitive(PrimitiveType.Cube, "StatusLight", root.transform, new Vector3(0f, size.y * 0.5f + 0.08f, 0f), new Vector3(0.12f, 0.06f, 0.12f), m.Indicator, false);
                indicator = led.GetComponent<Renderer>();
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
            so.FindProperty("offColor").colorValue = off;
            so.FindProperty("onColor").colorValue = on;
            so.FindProperty("interactionCollider").objectReferenceValue = body.GetComponent<Collider>();
            so.ApplyModifiedPropertiesWithoutUndo();
            return root;
        }

        private static void SyntyDoor(Transform parent, string id, Vector3 position, Vector3 size, float yaw, string visual, bool startOpen)
        {
            var root = new GameObject("Door_" + id);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            root.AddComponent<NetworkObject>();
            var door = root.AddComponent<DoorNet>();
            var blocker = root.AddComponent<BoxCollider>();
            blocker.size = size;
            var renderers = new List<Object>();
            var prefab = visual != null ? S(visual) : null;
            if (prefab != null)
            {
                var v = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                v.transform.localPosition = new Vector3(size.x > size.z ? size.x * 0.5f - 0.05f : 0f, -size.y * 0.5f, size.z > size.x ? -size.z * 0.5f + 0.05f : 0f);
                v.transform.localRotation = Quaternion.identity;
                v.transform.localScale = new Vector3(Mathf.Max(size.x, size.z) / (visual.Contains("Large") ? 2.4f : 1f), size.y / (visual.Contains("Large") ? 3f : 1.97f), 1f);
                foreach (var c in v.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                renderers.AddRange(v.GetComponentsInChildren<Renderer>());
            }
            else
            {
                var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
                panel.name = "Grate";
                panel.transform.SetParent(root.transform, false);
                panel.transform.localScale = size;
                Object.DestroyImmediate(panel.GetComponent<Collider>());
                panel.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialDir}/Graybox_Door.mat");
                renderers.Add(panel.GetComponent<Renderer>());
            }
            var so = new SerializedObject(door);
            so.FindProperty("doorId").stringValue = id;
            so.FindProperty("blocker").objectReferenceValue = blocker;
            SetArray(so.FindProperty("renderers"), renderers.ToArray());
            so.FindProperty("startOpen").boolValue = startOpen;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void TokenAnchor(Transform parent, Vector3 position, ItemKind kind)
        {
            var go = new GameObject($"TokenAnchor_{kind}_{position.x:0}_{position.z:0}");
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var anchor = go.AddComponent<ItemAnchor>();
            anchor.tokenCandidate = true;
            anchor.tokenKind = kind;
        }

        private static void SecurityCam(Transform parent, int index, string label, Vector3 position, Vector3 lookAt, Materials m)
        {
            var go = new GameObject("SecurityCamera_" + index);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.LookAt(lookAt);
            var cam = go.AddComponent<SecurityCamera>();
            cam.index = index;
            cam.label = label;
            var body = Primitive(PrimitiveType.Cube, "Body", go.transform, new Vector3(0f, 0f, -0.15f), new Vector3(0.25f, 0.2f, 0.4f), m.Door, false);
            Primitive(PrimitiveType.Cylinder, "Lens", go.transform, new Vector3(0f, 0f, 0.08f), new Vector3(0.12f, 0.05f, 0.12f), m.Visor, false).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            body.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void BuildPostProcessing()
        {
            var path = ContentDir + "/PrisonVolume.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }
            foreach (var c in profile.components.ToList())
            {
                profile.Remove(c.GetType());
                Object.DestroyImmediate(c, true);
            }
            var tonemap = profile.Add<Tonemapping>(true);
            tonemap.mode.Override(TonemappingMode.Neutral);
            var color = profile.Add<ColorAdjustments>(true);
            color.saturation.Override(12f);
            color.postExposure.Override(0.15f);
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(0.25f);
            bloom.threshold.Override(1.1f);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.18f);
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var volume = new GameObject("Global Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }
    }
}
