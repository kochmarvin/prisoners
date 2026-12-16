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
    /// Playable block prison (MAP-01/02): flat-coloured primitives only, no third-party assets. Every room has its own
    /// floor colour and name signs; interaction points are coloured blocks with a small label. No ceilings, so rooms
    /// stay bright and readable.
    ///
    /// Layout (metres, unchanged from the Phase 2 map so NPC spots, anchors and bot routes stay valid): building
    /// x 0..50, z 0..35. South wing: canteen, workshop, showers, infirmary. Hall z 12.5..17.5. Cell block x 0..35 with
    /// 2 x 12 cells and a corridor. East wing: security office, detention, execution room. Walled yard x -30..0 with
    /// roll-call area. Exits: vent tunnel (showers), maintenance yard (workshop), yard gate (coop), main gate (west).
    /// </summary>
    public static partial class PrototypeBuilder
    {
        private const float T = 2.5f;
        private const float WallH = 3f;
        private const float WallT = 0.25f;
        private const float DoorW = 1.4f;
        private const float DoorH = 2.3f;

        private enum Edge
        {
            Wall,
            Window,
            Doorway,
            Gap,
        }

        private static string BuildBlockPrison(Materials m)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.transform.SetPositionAndRotation(new Vector3(5f, 55f, -40f), Quaternion.Euler(52f, 0f, 0f));
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 600f;
            cam.fieldOfView = 75f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.58f, 0.78f, 0.97f);
            cam.gameObject.AddComponent<AudioListener>();
            cam.gameObject.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.2f;
            sun.color = new Color(1f, 0.96f, 0.9f);
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(55f, -35f, 0f);
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.78f, 0.82f, 0.9f);
            RenderSettings.ambientEquatorColor = new Color(0.66f, 0.66f, 0.66f);
            RenderSettings.ambientGroundColor = new Color(0.45f, 0.43f, 0.4f);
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
            BuildZones(zones);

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
            BuildInteractables(points, m);

            var doors = Group(root, "Doors");
            BlockDoor(doors, ServerMatch.DoorSecurity, new Vector3(36.25f, 1.1f, 17.5f), new Vector3(2.2f, 2.2f, 0.25f), 0f, m.Security, false);
            BlockDoor(doors, ServerMatch.DoorDetention, new Vector3(42.5f, 1.1f, 21.25f), new Vector3(0.25f, 2.2f, 2.2f), 90f, m.Danger, true);
            BlockDoor(doors, ServerMatch.DoorMaint, new Vector3(23.75f, 1.1f, 0f), new Vector3(2.2f, 2.2f, 0.25f), 0f, m.Furniture, false);
            BlockDoor(doors, ServerMatch.DoorVentGrate, new Vector3(36.25f, 0.6f, 0f), new Vector3(1.4f, 1.2f, 0.25f), 0f, m.Accent, false);
            BlockDoor(doors, ServerMatch.DoorYardGate, new Vector3(-13.75f, 1.5f, -5f), new Vector3(2.4f, 3f, 0.3f), 0f, m.Door, false);
            BlockDoor(doors, ServerMatch.DoorMainGate, new Vector3(-30f, 1.5f, 16.25f), new Vector3(0.3f, 3f, 2.4f), 90f, m.Door, false);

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
            // Raised anchors get a small shelf so the item does not float in the air.
            foreach (Transform anchor in items)
            {
                var p = anchor.position;
                if (p.y > 0.5f) Block(props, "Shelf_" + anchor.name, new Vector3(p.x, (p.y - 0.05f) * 0.5f, p.z), new Vector3(0.7f, p.y - 0.05f, 0.7f), m.Furniture);
            }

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

            BuildSigns(Group(root, "Signs"), m);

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

        /// <summary>Wall tiles along X at grid line z (metres), from tile i0 to i1 (exclusive). Tile i spans x i*T..(i+1)*T.</summary>
        private static void EdgeX(Transform parent, float z, int i0, int i1, Material mat, Dictionary<int, Edge> overrides = null)
        {
            for (var i = i0; i < i1; i++)
            {
                var kind = overrides != null && overrides.TryGetValue(i, out var o) ? o : Edge.Wall;
                WallTile(parent, kind, new Vector3((i + 0.5f) * T, 0f, z), true, mat);
            }
        }

        /// <summary>Wall tiles along Z at grid line x (metres), from tile j0 to j1 (exclusive). Tile j spans z j*T..(j+1)*T.</summary>
        private static void EdgeZ(Transform parent, float x, int j0, int j1, Material mat, Dictionary<int, Edge> overrides = null)
        {
            for (var j = j0; j < j1; j++)
            {
                var kind = overrides != null && overrides.TryGetValue(j, out var o) ? o : Edge.Wall;
                WallTile(parent, kind, new Vector3(x, 0f, (j + 0.5f) * T), false, mat);
            }
        }

        /// <summary>One 2.5 m wall tile centred at <paramref name="center"/> (ground level). Doorways leave a 1.4 m opening.</summary>
        private static void WallTile(Transform parent, Edge kind, Vector3 center, bool alongX, Material mat)
        {
            Vector3 Size(float length, float height) => alongX ? new Vector3(length, height, WallT) : new Vector3(WallT, height, length);
            Vector3 At(float along, float y) => center + (alongX ? new Vector3(along, y, 0f) : new Vector3(0f, y, along));
            switch (kind)
            {
                case Edge.Wall:
                    Block(parent, "Wall", At(0f, WallH * 0.5f), Size(T, WallH), mat);
                    break;
                case Edge.Window:
                    Block(parent, "Wall_Low", At(0f, 0.5f), Size(T, 1f), mat);
                    Block(parent, "Window", At(0f, 1.6f), Size(T, 1.2f), s_glass);
                    Block(parent, "Wall_High", At(0f, 2.6f), Size(T, 0.8f), mat);
                    break;
                case Edge.Doorway:
                    var post = (T - DoorW) * 0.5f;
                    Block(parent, "Post", At(-(DoorW + post) * 0.5f, WallH * 0.5f), Size(post, WallH), mat);
                    Block(parent, "Post", At((DoorW + post) * 0.5f, WallH * 0.5f), Size(post, WallH), mat);
                    Block(parent, "Lintel", At(0f, (DoorH + WallH) * 0.5f), Size(DoorW, WallH - DoorH), mat);
                    break;
            }
        }

        private static Material s_glass;

        private static Dictionary<int, Edge> Ov(params (int index, Edge edge)[] entries) => entries.ToDictionary(e => e.index, e => e.edge);

        // ------------------------------------------------------------------ geometry

        private static void BuildGround(Transform root, Materials m)
        {
            s_glass = m.Glass;
            Primitive(PrimitiveType.Cube, "Ground", root, new Vector3(5f, -0.1f, 12.5f), new Vector3(140f, 0.2f, 110f), m.Ground, true).isStatic = true;
            Primitive(PrimitiveType.Cube, "Yard_Ground", root, new Vector3(-15f, -0.08f, 17.5f), new Vector3(30f, 0.2f, 45f), m.Yard, true).isStatic = true;
            Primitive(PrimitiveType.Cube, "Building_Floor", root, new Vector3(25f, -0.07f, 17.5f), new Vector3(50f, 0.2f, 35f), m.Floor, true).isStatic = true;
            Primitive(PrimitiveType.Cube, "Escape_Ground", root, new Vector3(23.75f, -0.075f, -5f), new Vector3(7.5f, 0.2f, 10f), m.Dirt, true).isStatic = true;
            Primitive(PrimitiveType.Cube, "Pen_Ground_S", root, new Vector3(-13.75f, -0.075f, -10f), new Vector3(7.5f, 0.2f, 10f), m.Dirt, true).isStatic = true;
            Primitive(PrimitiveType.Cube, "Pen_Ground_W", root, new Vector3(-36.25f, -0.075f, 16.25f), new Vector3(12.5f, 0.2f, 7.5f), m.Dirt, true).isStatic = true;

            // Room floors: the colour tells where you are.
            Decal(root, "Floor_Hall", new Vector3(25f, 0.03f, 15f), new Vector2(50f, 5f), m.Hall);
            Decal(root, "Floor_Cells", new Vector3(17.5f, 0.03f, 26.25f), new Vector2(35f, 17.5f), m.Cells);
            Decal(root, "Floor_Canteen", new Vector3(8.75f, 0.03f, 6.25f), new Vector2(17.5f, 12.5f), m.Canteen);
            Decal(root, "Floor_Workshop", new Vector3(23.75f, 0.03f, 6.25f), new Vector2(12.5f, 12.5f), m.Workshop);
            Decal(root, "Floor_Showers", new Vector3(35f, 0.03f, 6.25f), new Vector2(10f, 12.5f), m.Showers);
            Decal(root, "Floor_Infirmary", new Vector3(45f, 0.03f, 6.25f), new Vector2(10f, 12.5f), m.Infirmary);
            Decal(root, "Floor_Security", new Vector3(38.75f, 0.03f, 26.25f), new Vector2(7.5f, 17.5f), m.Security);
            Decal(root, "Floor_Detention", new Vector3(46.25f, 0.03f, 21.25f), new Vector2(7.5f, 7.5f), m.Danger);
            Decal(root, "Floor_Execution", new Vector3(46.25f, 0.03f, 30f), new Vector2(7.5f, 10f), m.Execution);
            Decal(root, "Floor_RollCall", new Vector3(-14.5f, 0.02f, 16.25f), new Vector2(10f, 12.5f), m.RollCall);
        }

        private static void BuildBuildingShell(Transform b, Materials m)
        {
            var w = m.Wall;
            // Exterior (tile 9 of the south wall is the maintenance doorway, tile 14 the vent opening)
            EdgeX(b, 0f, 0, 20, w, Ov((1, Edge.Window), (4, Edge.Window), (9, Edge.Doorway), (14, Edge.Gap), (17, Edge.Window)));
            EdgeX(b, 35f, 0, 20, w, Ov((16, Edge.Window), (18, Edge.Window)));
            EdgeZ(b, 0f, 0, 14, w, Ov((1, Edge.Window), (3, Edge.Window), (5, Edge.Gap), (6, Edge.Gap)));
            EdgeZ(b, 50f, 0, 14, w, Ov((1, Edge.Window), (3, Edge.Window)));
            Block(b, "Vent_Wall_L", new Vector3(35.3f, 1.5f, 0f), new Vector3(0.6f, 3f, 0.25f), w);
            Block(b, "Vent_Wall_R", new Vector3(37.2f, 1.5f, 0f), new Vector3(0.6f, 3f, 0.25f), w);
            Block(b, "Vent_Wall_Top", new Vector3(36.25f, 2.1f, 0f), new Vector3(1.3f, 1.8f, 0.25f), w);

            // Hall boundaries
            EdgeX(b, 12.5f, 0, 20, w, Ov((2, Edge.Doorway), (5, Edge.Doorway), (9, Edge.Doorway), (13, Edge.Doorway), (17, Edge.Doorway)));
            EdgeX(b, 17.5f, 0, 20, w, Ov((0, Edge.Doorway), (13, Edge.Doorway), (14, Edge.Doorway)));
            // South wing dividers
            EdgeZ(b, 17.5f, 0, 5, w);
            EdgeZ(b, 30f, 0, 5, w);
            EdgeZ(b, 40f, 0, 5, w);

            // Cell block: south row fronts (z 22.5) and north row fronts (z 30)
            var southFront = new Dictionary<int, Edge> { { 0, Edge.Gap }, { 13, Edge.Gap } };
            for (var i = 1; i <= 12; i++) southFront[i] = Edge.Doorway;
            EdgeX(b, 22.5f, 0, 14, w, southFront);
            var northFront = new Dictionary<int, Edge>();
            for (var i = 1; i <= 12; i++) northFront[i] = Edge.Doorway;
            EdgeX(b, 30f, 0, 14, w, northFront);
            for (var i = 1; i <= 13; i++)
            {
                EdgeZ(b, i * T, 7, 9, w);
                EdgeZ(b, i * T, 12, 14, w);
            }
            // Cell block / security boundary
            EdgeZ(b, 35f, 7, 14, w);
            // Security internals (tile 8 is the detention door, tile 12 the execution room doorway)
            EdgeX(b, 25f, 17, 20, w);
            EdgeZ(b, 42.5f, 7, 14, w, Ov((8, Edge.Doorway), (12, Edge.Doorway)));
        }

        private static void BuildYard(Transform y, Materials m)
        {
            var w = m.OuterWall;
            // Perimeter wall around the yard, the gaps hold the yard gate (south) and the main gate (west).
            EdgeX(y, -5f, -12, 0, w, Ov((-6, Edge.Gap)));
            EdgeX(y, 40f, -12, 0, w);
            EdgeZ(y, -30f, -2, 16, w, Ov((6, Edge.Gap)));
            EdgeZ(y, 0f, -2, 0, w);
            EdgeZ(y, 0f, 14, 16, w);
            foreach (var corner in new[] { new Vector3(-30f, 0f, -5f), new Vector3(-30f, 0f, 40f) })
            {
                Block(y, "Tower", corner + new Vector3(0f, 3.5f, 0f), new Vector3(2.5f, 7f, 2.5f), w);
                Block(y, "Tower_Top", corner + new Vector3(0f, 7.2f, 0f), new Vector3(3f, 0.4f, 3f), m.Danger);
            }
            // A few benches so the yard is not empty.
            foreach (var p in new[] { new Vector3(-24f, 0f, 30f), new Vector3(-6f, 0f, 30f), new Vector3(-24f, 0f, 5f), new Vector3(-6f, 0f, 6f) })
                Block(y, "Bench", p + new Vector3(0f, 0.25f, 0f), new Vector3(2f, 0.5f, 0.6f), m.Furniture);
        }

        private static void BuildEscapeAreas(Transform root, Materials m)
        {
            var e = Group(root, "EscapeAreas");
            var w = m.OuterWall;
            // Vent tunnel: crouch only (ceiling at 1.2 m).
            Block(e, "Vent_Wall_W", new Vector3(35.5f, 0.7f, -6.1f), new Vector3(0.2f, 1.4f, 12.3f), m.Accent);
            Block(e, "Vent_Wall_E", new Vector3(37.0f, 0.7f, -6.1f), new Vector3(0.2f, 1.4f, 12.3f), m.Accent);
            Block(e, "Vent_Ceiling", new Vector3(36.25f, 1.3f, -6.1f), new Vector3(1.7f, 0.2f, 12.3f), m.Accent);
            Block(e, "Vent_End", new Vector3(36.25f, 0.7f, -12.35f), new Vector3(1.7f, 1.4f, 0.2f), m.Accent);
            // Maintenance yard behind the workshop door.
            EdgeZ(e, 20f, -4, 0, w);
            EdgeZ(e, 27.5f, -4, 0, w);
            EdgeX(e, -10f, 8, 11, w);
            // Pens behind the yard gate and the main gate.
            EdgeZ(e, -17.5f, -6, -2, w);
            EdgeZ(e, -10f, -6, -2, w);
            EdgeX(e, -15f, -7, -4, w);
            EdgeX(e, 12.5f, -17, -12, w);
            EdgeX(e, 20f, -17, -12, w);
            EdgeZ(e, -42.5f, 5, 8, w);
        }

        private static void BuildDecor(Transform p, Materials m)
        {
            // Canteen tables and stools
            for (var row = 0; row < 2; row++)
                for (var col = 0; col < 3; col++)
                {
                    var c = new Vector3(3f + col * 4f, 0f, 5.5f + row * 3f);
                    Block(p, "Table", c + new Vector3(0f, 0.375f, 0f), new Vector3(1.8f, 0.75f, 1f), m.Furniture);
                    Block(p, "Stool", c + new Vector3(0f, 0.22f, -0.9f), new Vector3(0.45f, 0.45f, 0.45f), m.Accent);
                    Block(p, "Stool", c + new Vector3(0f, 0.22f, 0.9f), new Vector3(0.45f, 0.45f, 0.45f), m.Accent);
                }
            // Workshop
            Block(p, "Shelf", new Vector3(18.3f, 1f, 6f), new Vector3(0.5f, 2f, 2f), m.Furniture);
            Block(p, "Crate", new Vector3(28.5f, 0.4f, 2f), new Vector3(0.8f, 0.8f, 0.8f), m.Furniture);
            // Infirmary beds
            Block(p, "SickBed", new Vector3(48.5f, 0.3f, 3f), new Vector3(1f, 0.6f, 2f), m.Wall);
            Block(p, "SickBed", new Vector3(48.5f, 0.3f, 10.5f), new Vector3(1f, 0.6f, 2f), m.Wall);
            // Security office desks
            Block(p, "Desk", new Vector3(38.75f, 0.375f, 31.5f), new Vector3(1.8f, 0.75f, 0.9f), m.Furniture);
            Block(p, "Desk", new Vector3(38.75f, 0.375f, 27f), new Vector3(1.8f, 0.75f, 0.9f), m.Furniture);
            // Execution room: chair on a plinth
            Block(p, "Plinth", new Vector3(46.25f, 0.1f, 33f), new Vector3(2f, 0.2f, 2f), m.Accent);
            Block(p, "ElectricChair_Seat", new Vector3(46.25f, 0.5f, 32.6f), new Vector3(0.9f, 0.15f, 0.9f), m.Danger);
            Block(p, "ElectricChair_Back", new Vector3(46.25f, 1.1f, 33.05f), new Vector3(0.9f, 1.2f, 0.15f), m.Danger);
        }

        private static void BuildZones(Transform parent)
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

        private static void BuildInteractables(Transform parent, Materials m)
        {
            var wood = new Color(0.62f, 0.45f, 0.28f);
            var screen = new Color(0.12f, 0.14f, 0.2f);
            var board = new Color(1f, 0.85f, 0.15f);
            for (var c = 0; c < 24; c++)
            {
                var (x, z0, z1, north) = CellRect(c);
                var bedZ = north ? z1 - 1.25f : z0 + 1.25f;
                var bedColor = new Color(0.92f, 0.92f, 0.95f);
                var bed = Point(parent, $"Bed_{c}", $"Bett (Zelle {c + 1})", InteractableKind.Task, TaskKind.MakeBed, new Vector3(x + 0.55f, 0.3f, bedZ), new Vector3(0.9f, 0.6f, 2f), north ? 180f : 0f, m, bedColor, bedColor, cell: c, label: false);
                var top = Primitive(PrimitiveType.Cube, "Bunk_Top", bed.transform, new Vector3(0f, 1.15f, 0f), new Vector3(0.9f, 0.14f, 2f), m.Accent, true);
                top.isStatic = true;
                foreach (var post in new[] { new Vector3(-0.42f, 0.55f, -0.95f), new Vector3(0.42f, 0.55f, -0.95f), new Vector3(-0.42f, 0.55f, 0.95f), new Vector3(0.42f, 0.55f, 0.95f) })
                    Primitive(PrimitiveType.Cube, "Post", bed.transform, post, new Vector3(0.06f, 1.4f, 0.06f), m.Door, false);
                if (c % 5 == 2) Point(parent, $"Stash_Cell_{c}", "Karton (Versteck)", InteractableKind.Stash, TaskKind.None, new Vector3(x + 1.9f, 0.25f, north ? z1 - 0.6f : z0 + 0.6f), new Vector3(0.6f, 0.5f, 0.5f), 0f, m, wood, wood);
            }
            for (var i = 0; i < 3; i++)
                Point(parent, $"FoodCounter_{i}", "Essensausgabe", InteractableKind.Task, TaskKind.GetFood, new Vector3(3f + 2.6f * i, 0.5f, 0.9f), new Vector3(2.2f, 1f, 0.9f), 180f, m, new Color(0.95f, 0.95f, 0.95f), Color.white);
            for (var i = 0; i < 2; i++)
                Point(parent, $"Stove_{i}", "Herd (Küchendienst)", InteractableKind.Task, TaskKind.Kitchen, new Vector3(12f + 2.5f * i, 0.5f, 0.9f), new Vector3(1.6f, 1f, 0.9f), 180f, m, new Color(0.85f, 0.2f, 0.12f), new Color(1f, 0.5f, 0.2f));
            for (var i = 0; i < 3; i++)
                Point(parent, $"Workbench_{i}", "Werkbank", InteractableKind.Task, TaskKind.Workbench, new Vector3(20.5f + 3.5f * i, 0.5f, 6f), new Vector3(2.2f, 1f, 1f), 0f, m, wood, new Color(0.8f, 0.7f, 0.4f));
            var bucket = new Color(0.2f, 0.55f, 1f);
            Point(parent, "CleanSpot_0", "Putzstelle", InteractableKind.Task, TaskKind.Clean, new Vector3(12f, 0.3f, 13.6f), new Vector3(0.6f, 0.6f, 0.6f), 0f, m, bucket, bucket);
            Point(parent, "CleanSpot_1", "Putzstelle", InteractableKind.Task, TaskKind.Clean, new Vector3(30f, 0.3f, 16.4f), new Vector3(0.6f, 0.6f, 0.6f), 0f, m, bucket, bucket);
            Point(parent, "CleanSpot_2", "Putzstelle", InteractableKind.Task, TaskKind.Clean, new Vector3(33f, 0.3f, 10.5f), new Vector3(0.6f, 0.6f, 0.6f), 0f, m, bucket, bucket);

            // Escape stations
            Point(parent, "VentPanel", "Wartungsklappe", InteractableKind.VentPanel, TaskKind.None, new Vector3(38.2f, 1.2f, 0.25f), new Vector3(0.6f, 0.6f, 0.2f), 0f, m, new Color(0.25f, 0.3f, 0.5f), new Color(0.2f, 0.6f, 1f));
            Point(parent, "MaintStation", "Wartungsstation", InteractableKind.MaintStation, TaskKind.None, new Vector3(26f, 1.2f, 0.3f), new Vector3(0.6f, 0.8f, 0.3f), 0f, m, new Color(0.45f, 0.15f, 0.15f), new Color(1f, 0.3f, 0.2f));
            Point(parent, "CoopSwitch_A", "Schalter A", InteractableKind.CoopSwitch, TaskKind.None, new Vector3(29.7f, 1.3f, 8f), new Vector3(0.2f, 0.7f, 0.6f), 270f, m, new Color(0.4f, 0.1f, 0.1f), new Color(0.2f, 1f, 0.3f), switchIndex: 0);
            Point(parent, "CoopSwitch_B", "Schalter B", InteractableKind.CoopSwitch, TaskKind.None, new Vector3(0.3f, 1.3f, 6f), new Vector3(0.2f, 0.7f, 0.6f), 90f, m, new Color(0.4f, 0.1f, 0.1f), new Color(0.2f, 1f, 0.3f), switchIndex: 1);

            // Security office
            Point(parent, "RecordsTerminal", "Aktencomputer", InteractableKind.RecordsTerminal, TaskKind.None, new Vector3(38.75f, 1.05f, 31.6f), new Vector3(0.9f, 0.6f, 0.5f), 180f, m, screen, new Color(0.3f, 0.8f, 1f));
            Point(parent, "CameraTerminal", "Kameramonitor", InteractableKind.CameraTerminal, TaskKind.None, new Vector3(38.75f, 1.05f, 27.1f), new Vector3(0.9f, 0.6f, 0.5f), 180f, m, screen, new Color(0.3f, 1f, 0.6f));
            Point(parent, "SecurityConsole", "Sicherheitskonsole", InteractableKind.SecurityConsole, TaskKind.None, new Vector3(35.4f, 1.2f, 33f), new Vector3(0.3f, 0.6f, 0.6f), 90f, m, new Color(0.2f, 0.2f, 0.35f), new Color(1f, 0.3f, 0.3f));
            Point(parent, "GateConsole_Office", "Torsteuerung", InteractableKind.GateConsole, TaskKind.None, new Vector3(35.4f, 1.2f, 29.5f), new Vector3(0.3f, 0.6f, 0.6f), 90f, m, new Color(0.5f, 0.4f, 0.1f), new Color(1f, 0.8f, 0.2f));
            Point(parent, "AlarmTerminal", "Alarmknopf", InteractableKind.AlarmTerminal, TaskKind.None, new Vector3(42.2f, 1.3f, 33.5f), new Vector3(0.3f, 0.4f, 0.4f), 270f, m, new Color(0.5f, 0.05f, 0.05f), new Color(1f, 0.1f, 0.1f));
            Point(parent, "FacilityPanel", "Anlagenprüfung", InteractableKind.Task, TaskKind.FacilityCheck, new Vector3(42.2f, 1.3f, 28f), new Vector3(0.3f, 0.6f, 0.6f), 270f, m, new Color(0.15f, 0.5f, 0.25f), new Color(0.3f, 1f, 0.5f));
            Point(parent, "FuseBox", "Sicherungskasten", InteractableKind.FuseBox, TaskKind.None, new Vector3(42.2f, 1.3f, 24f), new Vector3(0.3f, 0.7f, 0.7f), 270f, m, new Color(0.5f, 0.45f, 0.1f), new Color(1f, 0.9f, 0.2f));
            Point(parent, "DoorButton_Outside", "Sicherheitstür", InteractableKind.DoorButton, TaskKind.None, new Vector3(38.2f, 1.2f, 17.2f), new Vector3(0.3f, 0.3f, 0.2f), 180f, m, new Color(0.15f, 0.4f, 0.15f), new Color(0.3f, 1f, 0.3f), door: ServerMatch.DoorSecurity, label: false);
            Point(parent, "DoorButton_Inside", "Sicherheitstür", InteractableKind.DoorButton, TaskKind.None, new Vector3(38.2f, 1.2f, 17.8f), new Vector3(0.3f, 0.3f, 0.2f), 0f, m, new Color(0.15f, 0.4f, 0.15f), new Color(0.3f, 1f, 0.3f), door: ServerMatch.DoorSecurity, label: false);

            // Yard
            Point(parent, "RollCallBoard", "Appelltafel", InteractableKind.RollCallBoard, TaskKind.RollCallCheck, new Vector3(-8.5f, 1.4f, 23.5f), new Vector3(1.4f, 0.9f, 0.15f), 180f, m, wood, board);
            Point(parent, "GateConsole_Yard", "Torsteuerung", InteractableKind.GateConsole, TaskKind.None, new Vector3(-29.6f, 1.2f, 19.5f), new Vector3(0.3f, 0.6f, 0.6f), 90f, m, new Color(0.5f, 0.4f, 0.1f), new Color(1f, 0.8f, 0.2f));
            Point(parent, "Stash_Yard", "Fass (Versteck)", InteractableKind.Stash, TaskKind.None, new Vector3(-28.5f, 0.6f, 2f), new Vector3(0.8f, 1.2f, 0.8f), 0f, m, wood, wood);
            Point(parent, "Stash_Workshop", "Kiste (Versteck)", InteractableKind.Stash, TaskKind.None, new Vector3(28.7f, 0.45f, 11.5f), new Vector3(0.9f, 0.9f, 0.9f), 0f, m, wood, wood);
            Point(parent, "Stash_Canteen", "Sack (Versteck)", InteractableKind.Stash, TaskKind.None, new Vector3(16.6f, 0.4f, 11.5f), new Vector3(0.7f, 0.8f, 0.7f), 0f, m, wood, wood);

            // Notice boards: they show hints only for routes that exist this round (ESC-06). Bright yellow so they stand out.
            Point(parent, "HintBoard_Canteen", "Aushang", InteractableKind.HintBoard, TaskKind.None, new Vector3(9f, 1.6f, 12.3f), new Vector3(1.2f, 0.9f, 0.1f), 180f, m, board, board);
            Point(parent, "HintBoard_Hall", "Aushang", InteractableKind.HintBoard, TaskKind.None, new Vector3(28f, 1.6f, 17.3f), new Vector3(1.2f, 0.9f, 0.1f), 180f, m, board, board);
            Point(parent, "HintBoard_Yard", "Aushang", InteractableKind.HintBoard, TaskKind.None, new Vector3(-0.3f, 1.6f, 25f), new Vector3(0.1f, 0.9f, 1.2f), 270f, m, board, board);

            // Showers: clogged drain (event repair point)
            Point(parent, "Drain", "Abfluss", InteractableKind.RepairPoint, TaskKind.Repair, new Vector3(39f, 0.3f, 10.5f), new Vector3(0.8f, 0.6f, 0.8f), 0f, m, new Color(0.45f, 0.35f, 0.25f), new Color(0.5f, 0.35f, 0.2f));
        }

        private static GameObject Point(Transform parent, string objectName, string displayName, InteractableKind kind, TaskKind task, Vector3 position, Vector3 size, float yaw,
            Materials m, Color off, Color on, int cell = -1, int switchIndex = 0, string door = null, bool label = true)
        {
            var root = new GameObject(objectName);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            root.AddComponent<NetworkObject>();
            var interactable = root.AddComponent<Interactable>();
            var body = Primitive(PrimitiveType.Cube, "Body", root.transform, Vector3.zero, size, m.Indicator, true);

            var so = new SerializedObject(interactable);
            so.FindProperty("displayName").stringValue = displayName;
            so.FindProperty("kind").intValue = (int)kind;
            so.FindProperty("task").intValue = (int)task;
            so.FindProperty("cellIndex").intValue = cell;
            so.FindProperty("switchIndex").intValue = switchIndex;
            so.FindProperty("doorId").stringValue = door ?? string.Empty;
            so.FindProperty("allowedRoles").intValue = (int)RoleMask.Any;
            so.FindProperty("indicator").objectReferenceValue = body.GetComponent<Renderer>();
            so.FindProperty("offColor").colorValue = off;
            so.FindProperty("onColor").colorValue = on;
            so.FindProperty("interactionCollider").objectReferenceValue = body.GetComponent<Collider>();
            so.ApplyModifiedPropertiesWithoutUndo();

            if (label) Sign(root.transform, displayName, position + Vector3.up * (size.y * 0.5f + 0.35f), Color.white, 7f, false);
            return root;
        }

        private static void BlockDoor(Transform parent, string id, Vector3 position, Vector3 size, float yaw, Material mat, bool startOpen)
        {
            var root = new GameObject("Door_" + id);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            root.AddComponent<NetworkObject>();
            var door = root.AddComponent<DoorNet>();
            var blocker = root.AddComponent<BoxCollider>();
            blocker.size = size;
            // Slightly thicker than the wall so the panel never shares a face with the door frame.
            var panelSize = size.x < size.z ? new Vector3(size.x * 1.4f, size.y, size.z) : new Vector3(size.x, size.y, size.z * 1.4f);
            var panel = Primitive(PrimitiveType.Cube, "Panel", root.transform, Vector3.zero, panelSize, mat, false);
            var so = new SerializedObject(door);
            so.FindProperty("doorId").stringValue = id;
            so.FindProperty("blocker").objectReferenceValue = blocker;
            SetArray(so.FindProperty("renderers"), new Object[] { panel.GetComponent<Renderer>() });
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

        // ------------------------------------------------------------------ signs

        private static void BuildSigns(Transform s, Materials m)
        {
            Color C(Material mat) => mat.GetColor("_BaseColor");
            // Above the doorways, on the hall side.
            Sign(s, "Kantine", new Vector3(6.25f, 2.6f, 12.8f), C(m.Canteen));
            Sign(s, "Kantine", new Vector3(13.75f, 2.6f, 12.8f), C(m.Canteen));
            Sign(s, "Werkstatt", new Vector3(23.75f, 2.6f, 12.8f), C(m.Workshop));
            Sign(s, "Duschen", new Vector3(33.75f, 2.6f, 12.8f), C(m.Showers));
            Sign(s, "Krankenstation", new Vector3(43.75f, 2.6f, 12.8f), C(m.Infirmary));
            Sign(s, "Zellenblock", new Vector3(1.25f, 2.6f, 17.2f), C(m.Cells));
            Sign(s, "Zellenblock", new Vector3(33.75f, 2.6f, 17.2f), C(m.Cells));
            Sign(s, "Sicherheitsbüro (Wärter)", new Vector3(36.25f, 2.6f, 17.2f), C(m.Security));
            Sign(s, "Hof", new Vector3(0.35f, 2.6f, 15f), C(m.Yard));
            Sign(s, "Gebäude", new Vector3(-0.35f, 2.6f, 15f), C(m.Hall));
            // Room centres.
            Sign(s, "Kantine", new Vector3(8.75f, 2.5f, 6.25f), C(m.Canteen));
            Sign(s, "Werkstatt", new Vector3(23.75f, 2.5f, 6.25f), C(m.Workshop));
            Sign(s, "Duschen", new Vector3(35f, 2.5f, 6.25f), C(m.Showers));
            Sign(s, "Krankenstation", new Vector3(45f, 2.5f, 6.25f), C(m.Infirmary));
            Sign(s, "Flur", new Vector3(12f, 2.6f, 15f), C(m.Hall));
            Sign(s, "Flur", new Vector3(38f, 2.6f, 15f), C(m.Hall));
            Sign(s, "Zellengang", new Vector3(17.5f, 2.5f, 26.25f), C(m.Cells));
            Sign(s, "Sicherheitsbüro", new Vector3(38.75f, 2.5f, 22f), C(m.Security));
            Sign(s, "Haftzellen", new Vector3(46.25f, 2.5f, 21.25f), C(m.Danger));
            Sign(s, "Hinrichtungsraum", new Vector3(46.25f, 2.5f, 28f), C(m.Execution));
            Sign(s, "Hof", new Vector3(-15f, 3f, 32f), C(m.Yard));
            Sign(s, "Appellplatz", new Vector3(-14.5f, 2.2f, 16.25f), C(m.RollCall));
            // Cell numbers on the corridor side of every cell door.
            for (var c = 0; c < 24; c++)
            {
                var (x, _, _, north) = CellRect(c);
                Sign(s, $"Zelle {c + 1}", new Vector3(x + 1.25f, 2.5f, north ? 29.7f : 22.8f), C(m.Cells), 10f, false);
            }
            // Physical gates and openings (names only, no route state).
            Sign(s, "Wartungstor", new Vector3(23.75f, 2.5f, 0.4f), C(m.Furniture), 15f, false);
            Sign(s, "Lüftungsgitter", new Vector3(36.25f, 1.5f, 0.4f), C(m.Accent), 10f, false);
            Sign(s, "Haupttor", new Vector3(-29.6f, 3.3f, 16.25f), C(m.Door), 25f, false);
            Sign(s, "Hoftor", new Vector3(-13.75f, 3.3f, -4.6f), C(m.Door), 25f, false);
        }

        private static void Sign(Transform parent, string text, Vector3 position, Color color, float range = 35f, bool large = true)
        {
            var go = new GameObject("Sign_" + text);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var sign = go.AddComponent<RoomSign>();
            sign.text = text;
            sign.color = color;
            sign.range = range;
            sign.large = large;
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
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.15f);
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var volume = new GameObject("Global Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }
    }
}
