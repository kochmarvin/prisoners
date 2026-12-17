using UnityEngine;

namespace ProjectPrison.World
{
    /// <summary>
    /// Marks a box as not walkable for the baked navigation mesh (locked doors, the guard-only security door).
    /// Door leaves are too thin to cut the mesh by themselves, so NPC paths would run through them and get stuck.
    /// Bake-time data only; it has no effect on physics.
    /// </summary>
    public sealed class NavBlocker : MonoBehaviour
    {
        public Vector3 size = new Vector3(1.6f, 2.2f, 0.9f);

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.4f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawCube(Vector3.zero, size);
        }
    }
}
