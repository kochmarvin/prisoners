using ProjectPrison.Domain.Lobby;
using UnityEngine;

namespace ProjectPrison.World
{
    /// <summary>Map spawn anchor. Inmate anchors are shared by human and NPC inmates.</summary>
    public sealed class SpawnPoint : MonoBehaviour
    {
        public Role role = Role.Inmate;

        private void OnDrawGizmos()
        {
            Gizmos.color = role == Role.Guard ? Color.blue : new Color(1f, 0.5f, 0f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.9f, 0.4f);
            Gizmos.DrawLine(transform.position + Vector3.up * 0.9f, transform.position + Vector3.up * 0.9f + transform.forward * 0.6f);
        }
    }
}
