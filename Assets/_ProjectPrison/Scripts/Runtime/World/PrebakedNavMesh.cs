using UnityEngine;
using UnityEngine.AI;

namespace ProjectPrison.World
{
    /// <summary>
    /// Navigation data baked by the editor builder. Synty meshes are not CPU-readable, so a runtime bake would only
    /// work inside the editor; players load this asset instead.
    /// </summary>
    public sealed class PrebakedNavMesh : MonoBehaviour
    {
        public NavMeshData data;
    }
}
