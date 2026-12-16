using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectPrison.Config;
using ProjectPrison.Diagnostics;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Items;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Infrastructure.Networking;
using ProjectPrison.Presentation.HUD;
using ProjectPrison.Presentation.Player;
using ProjectPrison.Services.Round;
using ProjectPrison.World;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ProjectPrison.EditorTools
{
    /// <summary>
    /// Reproducible content builder: configs, materials, actor and item prefabs, network prefab list,
    /// Bootstrap/MainMenu/Lobby/Prison_Prototype scenes and build settings. Re-running it overwrites only files under
    /// Assets/_ProjectPrison. The prison is a graybox (MAP-02 schematic), not a final layout.
    /// </summary>
    public static partial class PrototypeBuilder
    {
        private const string Root = "Assets/_ProjectPrison";
        private const string ContentDir = Root + "/Content/Balance";
        private const string MaterialDir = Root + "/Art/Materials";
        private const string PrefabDir = Root + "/Prefabs";
        private const string SceneDir = Root + "/Scenes";
        private const float WallHeight = 3.2f;
        private const int IgnoreRaycastLayer = 2;

        [MenuItem("Project Prison/Rebuild Content and Scenes")]
        public static void BuildAllMenu() => Debug.Log(BuildAll());

        public static string BuildAll()
        {
            if (EditorApplication.isPlaying) return "Leave Play Mode first.";
            EnsureFolders();
            var lobbyConfig = LoadOrCreate<LobbyConfig>(ContentDir + "/LobbyConfig.asset");
            var balanceConfig = LoadOrCreate<BalanceConfig>(ContentDir + "/BalanceConfig.asset");

            var mats = new Materials();
            var actorPrefab = BuildActorPrefab(mats);
            var itemPrefab = BuildItemPrefab(mats);
            var prefabList = BuildPrefabList(actorPrefab.gameObject, itemPrefab.gameObject);

            var scenes = new List<string>
            {
                BuildBootstrapScene(lobbyConfig, balanceConfig, actorPrefab, itemPrefab, prefabList),
                BuildSimpleScene("MainMenu", new Color(0.12f, 0.13f, 0.16f)),
                BuildSimpleScene("Lobby", new Color(0.16f, 0.17f, 0.2f)),
                BuildPrisonScene(mats),
            };
            EditorBuildSettings.scenes = scenes.Select(s => new EditorBuildSettingsScene(s, true)).ToArray();

            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.productName = "Project Prison";
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.allowFullscreenSwitch = true;

            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(scenes[0], OpenSceneMode.Single);
            return "Built: " + string.Join(", ", scenes);
        }

        // ------------------------------------------------------------------ assets

        private static void EnsureFolders()
        {
            foreach (var dir in new[] { ContentDir, MaterialDir, PrefabDir + "/Characters", PrefabDir + "/Interactables", PrefabDir + "/System", SceneDir })
                Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        /// <summary>Flat colours only (no textures, no third-party assets). Every room has its own floor colour.</summary>
        internal sealed class Materials
        {
            public readonly Material Floor = Mat("Graybox_Floor", new Color(0.62f, 0.62f, 0.64f));
            public readonly Material Wall = Mat("Graybox_Wall", new Color(0.9f, 0.88f, 0.84f));
            public readonly Material OuterWall = Mat("Graybox_OuterWall", new Color(0.55f, 0.56f, 0.6f));
            public readonly Material Glass = Mat("Graybox_Glass", new Color(0.55f, 0.8f, 0.95f));
            public readonly Material Accent = Mat("Graybox_Accent", new Color(0.35f, 0.38f, 0.45f));
            public readonly Material Ground = Mat("Graybox_Ground", new Color(0.36f, 0.55f, 0.3f));
            public readonly Material Yard = Mat("Graybox_Yard", new Color(0.55f, 0.72f, 0.42f));
            public readonly Material Dirt = Mat("Graybox_Dirt", new Color(0.55f, 0.42f, 0.3f));
            public readonly Material Hall = Mat("Graybox_Hall", new Color(0.78f, 0.78f, 0.8f));
            public readonly Material Cells = Mat("Graybox_Cells", new Color(0.45f, 0.55f, 0.75f));
            public readonly Material Security = Mat("Graybox_Security", new Color(0.2f, 0.35f, 0.75f));
            public readonly Material Canteen = Mat("Graybox_Canteen", new Color(0.98f, 0.6f, 0.2f));
            public readonly Material Workshop = Mat("Graybox_Workshop", new Color(0.9f, 0.78f, 0.3f));
            public readonly Material Showers = Mat("Graybox_Showers", new Color(0.35f, 0.85f, 0.9f));
            public readonly Material Infirmary = Mat("Graybox_Infirmary", new Color(0.95f, 0.65f, 0.75f));
            public readonly Material Execution = Mat("Graybox_Execution", new Color(0.45f, 0.25f, 0.55f));
            public readonly Material RollCall = Mat("Graybox_RollCall", new Color(1f, 0.88f, 0.2f));
            public readonly Material Danger = Mat("Graybox_Danger", new Color(0.8f, 0.2f, 0.2f));
            public readonly Material Door = Mat("Graybox_Door", new Color(0.25f, 0.27f, 0.3f));
            public readonly Material Furniture = Mat("Graybox_Furniture", new Color(0.6f, 0.45f, 0.3f));
            public readonly Material Character = Mat("Character_Base", Color.white);
            public readonly Material Cap = Mat("Character_Cap", new Color(0.08f, 0.1f, 0.2f));
            public readonly Material Indicator = Mat("Interactable_Indicator", Color.gray);
            public readonly Material Visor = Mat("Character_Visor", new Color(0.12f, 0.12f, 0.12f));
            public readonly Material Item = Mat("Item_Base", Color.white);
            public readonly Material Cuffs = Mat("Character_Cuffs", new Color(0.7f, 0.72f, 0.75f));

            private static Material Mat(string name, Color color)
            {
                var path = $"{MaterialDir}/{name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    AssetDatabase.CreateAsset(mat, path);
                }
                mat.SetColor("_BaseColor", color);
                mat.SetFloat("_Smoothness", 0.15f);
                EditorUtility.SetDirty(mat);
                return mat;
            }
        }

        private static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat, bool keepCollider)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        private static ActorNet BuildActorPrefab(Materials mats)
        {
            var root = new GameObject("Actor");
            var controller = root.AddComponent<CharacterController>();
            controller.height = 1.8f;
            controller.radius = 0.35f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            controller.slopeLimit = 45f;
            controller.stepOffset = 0.35f;
            controller.skinWidth = 0.04f;

            root.AddComponent<NetworkObject>();
            var transformSync = root.AddComponent<NetworkTransform>();
            transformSync.AuthorityMode = NetworkTransform.AuthorityModes.Server;
            transformSync.SyncRotAngleX = false;
            transformSync.SyncRotAngleZ = false;
            transformSync.SyncScaleX = false;
            transformSync.SyncScaleY = false;
            transformSync.SyncScaleZ = false;
            transformSync.Interpolate = true;

            root.AddComponent<ActorMotor>();
            var actor = root.AddComponent<ActorNet>();

            // Block figure: uniform (body, arms, legs), skin (head), visor showing the facing, guard cap.
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            var legs = Primitive(PrimitiveType.Cube, "Legs", visual, new Vector3(0f, 0.36f, 0f), new Vector3(0.48f, 0.72f, 0.3f), mats.Character, false);
            var torso = Primitive(PrimitiveType.Cube, "Torso", visual, new Vector3(0f, 1.08f, 0f), new Vector3(0.6f, 0.74f, 0.36f), mats.Character, false);
            var armL = Primitive(PrimitiveType.Cube, "Arm_L", visual, new Vector3(-0.39f, 1.06f, 0f), new Vector3(0.16f, 0.7f, 0.22f), mats.Character, false);
            var armR = Primitive(PrimitiveType.Cube, "Arm_R", visual, new Vector3(0.39f, 1.06f, 0f), new Vector3(0.16f, 0.7f, 0.22f), mats.Character, false);
            var head = Primitive(PrimitiveType.Cube, "Head", visual, new Vector3(0f, 1.66f, 0f), new Vector3(0.38f, 0.38f, 0.38f), mats.Character, false);
            var visor = Primitive(PrimitiveType.Cube, "Visor", visual, new Vector3(0f, 1.7f, 0.19f), new Vector3(0.3f, 0.08f, 0.02f), mats.Visor, false);
            var cap = Primitive(PrimitiveType.Cube, "Cap", visual, new Vector3(0f, 1.89f, 0f), new Vector3(0.42f, 0.1f, 0.42f), mats.Cap, false);
            var brim = Primitive(PrimitiveType.Cube, "Cap_Brim", visual, new Vector3(0f, 1.85f, 0.26f), new Vector3(0.42f, 0.04f, 0.14f), mats.Cap, false);
            var cuffs = Primitive(PrimitiveType.Cube, "Cuffs", visual, new Vector3(0f, 0.95f, 0.28f), new Vector3(0.3f, 0.08f, 0.1f), mats.Cuffs, false);
            cuffs.GetComponent<Renderer>().enabled = false;

            var so = new SerializedObject(actor);
            SetArray(so.FindProperty("bodyRenderers"), new Object[] { legs.GetComponent<Renderer>(), torso.GetComponent<Renderer>(), armL.GetComponent<Renderer>(), armR.GetComponent<Renderer>() });
            SetArray(so.FindProperty("skinRenderers"), new Object[] { head.GetComponent<Renderer>() });
            SetArray(so.FindProperty("guardRenderers"), new Object[] { cap.GetComponent<Renderer>(), brim.GetComponent<Renderer>() });
            SetArray(so.FindProperty("detailRenderers"), new Object[] { visor.GetComponent<Renderer>() });
            so.FindProperty("visualRoot").objectReferenceValue = visual;
            so.FindProperty("cuffMarker").objectReferenceValue = cuffs.GetComponent<Renderer>();
            so.ApplyModifiedPropertiesWithoutUndo();

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/Characters/Actor.prefab");
            Object.DestroyImmediate(root);
            return prefab.GetComponent<ActorNet>();
        }

        private static WorldItem BuildItemPrefab(Materials mats)
        {
            var root = new GameObject("WorldItem");
            root.AddComponent<NetworkObject>();
            var item = root.AddComponent<WorldItem>();
            var body = Primitive(PrimitiveType.Cube, "Body", root.transform, Vector3.zero, Vector3.one * 0.2f, mats.Item, true);
            var so = new SerializedObject(item);
            so.FindProperty("body").objectReferenceValue = body.GetComponent<Renderer>();
            so.ApplyModifiedPropertiesWithoutUndo();
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/Interactables/WorldItem.prefab");
            Object.DestroyImmediate(root);
            return prefab.GetComponent<WorldItem>();
        }

        private static void SetArray(SerializedProperty property, Object[] values)
        {
            property.arraySize = values.Length;
            for (var i = 0; i < values.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        private static NetworkPrefabsList BuildPrefabList(params GameObject[] prefabs)
        {
            var path = PrefabDir + "/System/NetworkPrefabs.asset";
            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(path);
            if (list == null)
            {
                list = ScriptableObject.CreateInstance<NetworkPrefabsList>();
                AssetDatabase.CreateAsset(list, path);
            }
            foreach (var prefab in prefabs)
                if (!list.Contains(prefab)) list.Add(new NetworkPrefab { Prefab = prefab });
            EditorUtility.SetDirty(list);
            return list;
        }

        // ------------------------------------------------------------------ scenes

        private static string BuildBootstrapScene(LobbyConfig lobbyConfig, BalanceConfig balanceConfig, ActorNet actorPrefab, WorldItem itemPrefab, NetworkPrefabsList prefabList)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // NewScene unloads assets no scene references yet, which left both config fields empty: load them again.
            lobbyConfig = LoadOrCreate<LobbyConfig>(ContentDir + "/LobbyConfig.asset");
            balanceConfig = LoadOrCreate<BalanceConfig>(ContentDir + "/BalanceConfig.asset");
            var session = new GameObject("Session");
            var transport = session.AddComponent<UnityTransport>();
            var network = session.AddComponent<NetworkManager>();
            network.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = transport,
                PlayerPrefab = null,
                ConnectionApproval = true,
                EnableSceneManagement = true,
                TickRate = 30,
                ForceSamePrefabs = true,
            };
            network.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(prefabList);

            var netSession = session.AddComponent<NetSession>();
            var player = session.AddComponent<LocalPlayerController>();
            var ui = session.AddComponent<GameUi>();
            var autopilot = session.AddComponent<AutoPilot>();
            var steam = session.AddComponent<ProjectPrison.Infrastructure.Steam.SteamService>();
            session.AddComponent<ProjectPrison.Presentation.Audio.VoiceService>();
            session.AddComponent<ProjectPrison.Presentation.Audio.SoundBoard>();

            Assign(netSession, "networkManager", network);
            Assign(netSession, "lobbyConfig", lobbyConfig);
            Assign(netSession, "balanceConfig", balanceConfig);
            Assign(netSession, "actorPrefab", actorPrefab);
            Assign(netSession, "itemPrefab", itemPrefab);
            Assign(netSession, "directTransport", transport);
            Assign(netSession, "steam", steam);
            Assign(ui, "player", player);
            Assign(autopilot, "player", player);

            var camera = new GameObject("Bootstrap Camera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            return Save(scene, "Bootstrap");
        }

        private static void Assign(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static string BuildSimpleScene(string name, Color background)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = background;
            return Save(scene, name);
        }

        private static string Save(Scene scene, string name)
        {
            var path = $"{SceneDir}/{name}.unity";
            EditorSceneManager.SaveScene(scene, path);
            return path;
        }

        // ------------------------------------------------------------------ prison graybox

        private static string BuildPrisonScene(Materials m) => BuildBlockPrison(m);

        private static void Zone(Transform parent, ZoneKind kind, int cell, Vector3 center, Vector3 size)
        {
            var go = new GameObject(cell >= 0 ? $"Zone_{kind}_{cell}" : $"Zone_{kind}");
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.layer = IgnoreRaycastLayer;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
            var zone = go.AddComponent<ZoneVolume>();
            zone.kind = kind;
            zone.cellIndex = cell;
        }

        private static void AddExit(Transform parent, RouteId route, Vector3 center, Vector3 size)
        {
            var go = new GameObject("Exit_" + route);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.layer = IgnoreRaycastLayer;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
            go.AddComponent<ExitTrigger>().route = route;
        }

        private static void AddSpawn(Transform parent, string name, Vector3 position, float yaw, Role role)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<SpawnPoint>().role = role;
        }

        private static void AddItemAnchor(Transform parent, string name, Vector3 position, bool token, ItemKind kind)
        {
            var go = new GameObject($"{name}_{position.x:0}_{position.z:0}");
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var anchor = go.AddComponent<ItemAnchor>();
            anchor.tokenCandidate = token;
            anchor.fixedKind = kind;
        }

        private static void AddSpot(Transform parent, NpcSpotKind kind, Vector3 position)
        {
            var go = new GameObject($"Spot_{kind}_{position.x:0}_{position.z:0}");
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.AddComponent<NpcSpot>().kind = kind;
        }

        private static Transform Anchor(Transform parent, string name, Vector3 position, float yaw)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            return go.transform;
        }

        private static void Block(Transform parent, string name, Vector3 position, Vector3 size, Material mat)
        {
            Primitive(PrimitiveType.Cube, name, parent, position, size, mat, true).isStatic = true;
        }

        private static void Decal(Transform parent, string name, Vector3 center, Vector2 size, Material mat)
        {
            var go = Primitive(PrimitiveType.Cube, name, parent, new Vector3(center.x, 0.006f + center.y, center.z), new Vector3(size.x, 0.01f, size.y), mat, false);
            go.isStatic = true;
        }
    }
}
