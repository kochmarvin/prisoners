using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace ProjectPrison.World
{
    /// <summary>
    /// Navigation mesh of the loaded map (MAP-02 "Navigationsdaten"). The editor builder bakes it from the physics
    /// colliders into a <see cref="PrebakedNavMesh"/> asset; a runtime bake is only the fallback for maps without one.
    /// The host needs it for NPCs; development bots use the same data on clients. Doors, actors and items are ignored,
    /// so a closed door does not cut the graph; the physical door still blocks movement.
    /// </summary>
    public static class NavMeshBaker
    {
        private static NavMeshDataInstance s_instance;
        private static NavMeshBuildSettings s_settings;
        private static bool s_settingsCreated;
        private static Scene s_bakedScene;

        public static int AgentTypeId => s_settings.agentTypeID;
        public static bool IsReady => s_instance.valid && s_bakedScene == SceneManager.GetActiveScene();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_instance = default;
            s_settingsCreated = false;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            UnityEngine.Application.quitting -= Remove;
            UnityEngine.Application.quitting += Remove;
        }

        private static void OnSceneUnloaded(Scene scene)
        {
            if (scene == s_bakedScene) Remove();
        }

        private static void Remove()
        {
            if (s_instance.valid) s_instance.Remove();
            s_instance = default;
        }

        public static void EnsureBaked()
        {
            var scene = SceneManager.GetActiveScene();
            if (s_instance.valid && s_bakedScene == scene) return;
            if (s_instance.valid) s_instance.Remove();
            EnsureSettings();

            var prebaked = Object.FindAnyObjectByType<PrebakedNavMesh>();
            var data = prebaked != null && prebaked.data != null ? prebaked.data : BuildData();
            s_instance = NavMesh.AddNavMeshData(data);
            s_bakedScene = scene;
        }

        private static void EnsureSettings()
        {
            if (s_settingsCreated) return;
            // Agent type 0 so baked data stays valid across sessions. Matches the actor CharacterController; low agent
            // height so the crouch-only vent tunnel is part of the graph.
            s_settings = NavMesh.GetSettingsByID(0);
            s_settings.agentRadius = 0.35f;
            s_settings.agentHeight = 1.0f;
            s_settings.agentClimb = 0.35f;
            s_settings.agentSlope = 45f;
            s_settingsCreated = true;
        }

        /// <summary>Bakes the active scene. In the editor this also reads non-readable meshes.</summary>
        public static NavMeshData BuildData()
        {
            EnsureSettings();
            var markups = new List<NavMeshBuildMarkup>();
            foreach (var door in Object.FindObjectsByType<DoorNet>(FindObjectsInactive.Include))
            {
                markups.Add(new NavMeshBuildMarkup { root = door.transform, ignoreFromBuild = true, overrideIgnore = true, applyToChildren = true });
                foreach (var leaf in door.Leaves)
                    if (leaf != null) markups.Add(new NavMeshBuildMarkup { root = leaf, ignoreFromBuild = true, overrideIgnore = true, applyToChildren = true });
            }
            foreach (var door in Object.FindObjectsByType<AutoDoor>(FindObjectsInactive.Include))
                markups.Add(new NavMeshBuildMarkup { root = door.transform, ignoreFromBuild = true, overrideIgnore = true, applyToChildren = true });
            foreach (var actor in Object.FindObjectsByType<ActorNet>(FindObjectsInactive.Include))
                markups.Add(new NavMeshBuildMarkup { root = actor.transform, ignoreFromBuild = true, overrideIgnore = true, applyToChildren = true });
            foreach (var item in Object.FindObjectsByType<WorldItem>(FindObjectsInactive.Include))
                markups.Add(new NavMeshBuildMarkup { root = item.transform, ignoreFromBuild = true, overrideIgnore = true, applyToChildren = true });

            var bounds = MapBounds();
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(bounds, 1 << 0, NavMeshCollectGeometry.PhysicsColliders, 0, markups, sources);
            foreach (var blocker in Object.FindObjectsByType<NavBlocker>(FindObjectsInactive.Exclude))
            {
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.ModifierBox,
                    transform = Matrix4x4.TRS(blocker.transform.position, blocker.transform.rotation, Vector3.one),
                    size = blocker.size,
                    area = 1, // Not Walkable
                });
            }
            return NavMeshBuilder.BuildNavMeshData(s_settings, sources, bounds, Vector3.zero, Quaternion.identity);
        }

        /// <summary>
        /// Area to bake: all zone volumes of the map plus a margin (they cover every walkable room, yard and escape
        /// area). Falls back to the original block-prison area for maps without zones.
        /// </summary>
        public static Bounds MapBounds()
        {
            var zones = Object.FindObjectsByType<ZoneVolume>(FindObjectsInactive.Exclude);
            var has = false;
            var bounds = default(Bounds);
            foreach (var zone in zones)
            {
                var box = zone.GetComponent<BoxCollider>();
                if (box == null) continue;
                var b = box.bounds;
                if (has) bounds.Encapsulate(b);
                else bounds = b;
                has = true;
            }
            if (!has) return new Bounds(new Vector3(5f, 0f, 12.5f), new Vector3(120f, 14f, 85f));
            bounds.Expand(new Vector3(4f, 6f, 4f));
            return bounds;
        }

        public static bool TryPath(Vector3 from, Vector3 to, List<Vector3> corners)
        {
            corners.Clear();
            if (!IsReady) return false;
            var filter = new NavMeshQueryFilter { agentTypeID = AgentTypeId, areaMask = NavMesh.AllAreas };
            if (!NavMesh.SamplePosition(from, out var start, 2f, filter)) return false;
            if (!NavMesh.SamplePosition(to, out var end, 2f, filter)) return false;
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(start.position, end.position, filter, path) || path.status == NavMeshPathStatus.PathInvalid) return false;
            corners.AddRange(path.corners);
            return corners.Count > 0;
        }
    }
}
