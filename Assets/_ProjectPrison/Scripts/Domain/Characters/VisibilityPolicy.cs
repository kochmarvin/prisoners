using System.Collections.Generic;
using ProjectPrison.Domain.Lobby;

namespace ProjectPrison.Domain.Characters
{
    public readonly struct TeamEntry
    {
        public readonly ushort ActorId;
        public readonly string DisplayName;

        public TeamEntry(ushort actorId, string displayName)
        {
            ActorId = actorId;
            DisplayName = displayName;
        }
    }

    /// <summary>
    /// VisibilityPolicy (TEC-02, INF-02): computes the private data one connection may receive.
    /// The result is sent only to that connection; nothing here is replicated globally.
    /// </summary>
    public static class VisibilityPolicy
    {
        /// <summary>
        /// Active inmates see the other human inmates (INM-02 nametags).
        /// Guards see their guard teammates and never the human/NPC mapping of inmates.
        /// Anyone without an active binding receives nothing.
        /// </summary>
        public static List<TeamEntry> TeamFor(CharacterRegistry registry, ulong connectionId)
        {
            var result = new List<TeamEntry>();
            if (!registry.TryGetBinding(connectionId, out var viewer)) return result;
            if (!registry.TryGetActor(viewer.ActorId, out var viewerActor) || viewerActor.Terminal != TerminalState.None) return result;

            foreach (var binding in registry.Bindings)
            {
                if (binding.ConnectionId == connectionId) continue;
                if (binding.Role != viewer.Role) continue;
                if (!registry.TryGetActor(binding.ActorId, out var actor) || actor.Terminal != TerminalState.None) continue;
                result.Add(new TeamEntry(binding.ActorId, binding.DisplayName));
            }
            return result;
        }

        /// <summary>Connections that must receive an updated team view when <paramref name="changedActorId"/> changes state.</summary>
        public static List<ulong> AffectedTeamViewers(CharacterRegistry registry, ushort changedActorId)
        {
            var result = new List<ulong>();
            if (!registry.TryGetActor(changedActorId, out var changed) || !changed.IsHuman) return result;
            foreach (var binding in registry.Bindings)
            {
                if (binding.ActorId == changedActorId) continue;
                if (binding.Role == changed.Role) result.Add(binding.ConnectionId);
            }
            return result;
        }
    }
}
