using System;
using System.Collections.Generic;
using ProjectPrison.Domain.Interaction;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Match;
using ProjectPrison.Domain.Results;
using ProjectPrison.Domain.Schedule;
using Unity.Collections;
using Unity.Netcode;

namespace ProjectPrison.Infrastructure.Networking
{
    /// <summary>
    /// Custom named messages (NGO CustomMessagingManager). Server-to-client messages that carry private data
    /// are always sent to explicit recipients, never broadcast (NET-02).
    /// </summary>
    public static class NetMsg
    {
        public const string ProtocolVersion = "pp-blocks-1";

        // Server -> client
        public const string Lobby = "pp/lobby";
        public const string Match = "pp/match";
        public const string Binding = "pp/binding";
        public const string Team = "pp/team";
        public const string InteractResult = "pp/interact_result";
        public const string Notice = "pp/notice";
        public const string Self = "pp/self";
        public const string Inventory = "pp/inventory";
        public const string Control = "pp/control";
        public const string RollCall = "pp/rollcall";
        public const string Spectate = "pp/spectate";
        public const string Results = "pp/results";
        public const string Records = "pp/records";
        public const string Fx = "pp/fx";
        public const string VoiceOut = "pp/voice_out";

        // Client -> server
        public const string LobbyUpdate = "pp/lobby_update";
        public const string Input = "pp/input";
        public const string Interact = "pp/interact";
        public const string HostCommand = "pp/host_cmd";
        public const string Drop = "pp/drop";
        public const string ControlRequest = "pp/control_req";
        public const string Attack = "pp/attack";
        public const string CameraView = "pp/camview";
        public const string VoiceIn = "pp/voice_in";

        public static FastBufferWriter NewWriter() => new FastBufferWriter(256, Allocator.Temp, 64 * 1024);
    }

    public enum HostCommand : byte
    {
        None = 0,
        StartMatch = 1,
        EndRound = 2,
        Rematch = 3,
        Abort = 4,
        SetAssignmentMode = 5,
    }

    public struct LobbyMemberView
    {
        public string Name;
        public bool Ready;
        public RolePreference Preference;
        public bool IsHost;
        public bool IsYou;
    }

    /// <summary>Public lobby data. Contains no transport connection ids.</summary>
    public sealed class LobbySnapshot
    {
        public RoleAssignmentMode Mode;
        public int MinPlayers;
        public int MaxPlayers;
        public readonly List<LobbyMemberView> Members = new List<LobbyMemberView>();

        public void Write(FastBufferWriter w)
        {
            w.WriteValueSafe((byte)Mode);
            w.WriteValueSafe((byte)MinPlayers);
            w.WriteValueSafe((byte)MaxPlayers);
            w.WriteValueSafe((byte)Members.Count);
            foreach (var m in Members)
            {
                w.WriteValueSafe(m.Name ?? string.Empty);
                w.WriteValueSafe(m.Ready);
                w.WriteValueSafe((byte)m.Preference);
                w.WriteValueSafe(m.IsHost);
                w.WriteValueSafe(m.IsYou);
            }
        }

        public static LobbySnapshot Read(FastBufferReader r)
        {
            var s = new LobbySnapshot();
            r.ReadValueSafe(out byte mode);
            r.ReadValueSafe(out byte min);
            r.ReadValueSafe(out byte max);
            r.ReadValueSafe(out byte count);
            s.Mode = (RoleAssignmentMode)mode;
            s.MinPlayers = min;
            s.MaxPlayers = max;
            for (var i = 0; i < count; i++)
            {
                var m = new LobbyMemberView();
                r.ReadValueSafe(out m.Name);
                r.ReadValueSafe(out m.Ready);
                r.ReadValueSafe(out byte pref);
                m.Preference = (RolePreference)pref;
                r.ReadValueSafe(out m.IsHost);
                r.ReadValueSafe(out m.IsYou);
                s.Members.Add(m);
            }
            return s;
        }
    }

    /// <summary>Public match state, identical for every client: phase, day phase and the active clock.</summary>
    public struct MatchSnapshot
    {
        public MatchPhase Phase;
        public int RoundId;
        public double PhaseEndServerTime;
        public RoundOutcome Outcome;
        public DayPhase DayPhase;
        public double RoundTotalSeconds;
        public double ActiveElapsed;
        public double PhaseEndActive;
        public double SnapshotServerTime;
        public bool ClockPaused;
        public double SequenceEndServerTime;
        public ushort[] ExecutionNumbers;
        public bool AlarmActive;
        public float AlarmSecondsLeft;
        public byte CameraOfflineMask;
        public bool PowerOut;
        /// <summary>Public: which routes exist this round (used by notice boards; hints are public world information).</summary>
        public byte ActiveRoutesMask;

        /// <summary>Active seconds elapsed now, extrapolated from the snapshot.</summary>
        public double ActiveElapsedAt(double serverNow) => ClockPaused ? ActiveElapsed : ActiveElapsed + Math.Max(0, serverNow - SnapshotServerTime);

        public void Write(FastBufferWriter w)
        {
            w.WriteValueSafe((byte)Phase);
            w.WriteValueSafe(RoundId);
            w.WriteValueSafe(PhaseEndServerTime);
            w.WriteValueSafe((byte)Outcome);
            w.WriteValueSafe((byte)DayPhase);
            w.WriteValueSafe(RoundTotalSeconds);
            w.WriteValueSafe(ActiveElapsed);
            w.WriteValueSafe(PhaseEndActive);
            w.WriteValueSafe(SnapshotServerTime);
            w.WriteValueSafe(ClockPaused);
            w.WriteValueSafe(SequenceEndServerTime);
            var numbers = ExecutionNumbers ?? Array.Empty<ushort>();
            w.WriteValueSafe((byte)numbers.Length);
            foreach (var n in numbers) w.WriteValueSafe(n);
            w.WriteValueSafe(AlarmActive);
            w.WriteValueSafe(AlarmSecondsLeft);
            w.WriteValueSafe(CameraOfflineMask);
            w.WriteValueSafe(PowerOut);
            w.WriteValueSafe(ActiveRoutesMask);
        }

        public static MatchSnapshot Read(FastBufferReader r)
        {
            var m = new MatchSnapshot();
            r.ReadValueSafe(out byte phase);
            r.ReadValueSafe(out m.RoundId);
            r.ReadValueSafe(out m.PhaseEndServerTime);
            r.ReadValueSafe(out byte outcome);
            r.ReadValueSafe(out byte day);
            r.ReadValueSafe(out m.RoundTotalSeconds);
            r.ReadValueSafe(out m.ActiveElapsed);
            r.ReadValueSafe(out m.PhaseEndActive);
            r.ReadValueSafe(out m.SnapshotServerTime);
            r.ReadValueSafe(out m.ClockPaused);
            r.ReadValueSafe(out m.SequenceEndServerTime);
            r.ReadValueSafe(out byte count);
            m.ExecutionNumbers = new ushort[count];
            for (var i = 0; i < count; i++) r.ReadValueSafe(out m.ExecutionNumbers[i]);
            r.ReadValueSafe(out m.AlarmActive);
            r.ReadValueSafe(out m.AlarmSecondsLeft);
            r.ReadValueSafe(out m.CameraOfflineMask);
            r.ReadValueSafe(out m.PowerOut);
            r.ReadValueSafe(out m.ActiveRoutesMask);
            m.Phase = (MatchPhase)phase;
            m.Outcome = (RoundOutcome)outcome;
            m.DayPhase = (DayPhase)day;
            return m;
        }
    }

    /// <summary>Private: which actor this connection controls. ActorId 0 clears the binding.</summary>
    public struct BindingMessage
    {
        public int RoundId;
        public ushort ActorId;
        public Role Role;

        public void Write(FastBufferWriter w)
        {
            w.WriteValueSafe(RoundId);
            w.WriteValueSafe(ActorId);
            w.WriteValueSafe((byte)Role);
        }

        public static BindingMessage Read(FastBufferReader r)
        {
            r.ReadValueSafe(out int roundId);
            r.ReadValueSafe(out ushort actorId);
            r.ReadValueSafe(out byte role);
            return new BindingMessage { RoundId = roundId, ActorId = actorId, Role = (Role)role };
        }
    }

    public struct InputMessage
    {
        public const byte FlagSprint = 1;
        public const byte FlagCrouch = 2;

        public int RoundId;
        public uint Sequence;
        public float MoveX;
        public float MoveZ;
        public float Yaw;
        public float Pitch;
        public byte Flags;
        public byte JumpCounter;

        public void Write(FastBufferWriter w)
        {
            w.WriteValueSafe(RoundId);
            w.WriteValueSafe(Sequence);
            w.WriteValueSafe(MoveX);
            w.WriteValueSafe(MoveZ);
            w.WriteValueSafe(Yaw);
            w.WriteValueSafe(Pitch);
            w.WriteValueSafe(Flags);
            w.WriteValueSafe(JumpCounter);
        }

        public static InputMessage Read(FastBufferReader r)
        {
            var m = new InputMessage();
            r.ReadValueSafe(out m.RoundId);
            r.ReadValueSafe(out m.Sequence);
            r.ReadValueSafe(out m.MoveX);
            r.ReadValueSafe(out m.MoveZ);
            r.ReadValueSafe(out m.Yaw);
            r.ReadValueSafe(out m.Pitch);
            r.ReadValueSafe(out m.Flags);
            r.ReadValueSafe(out m.JumpCounter);
            return m;
        }
    }

    /// <summary>RequestInteract(roundId, requestId, targetId, actionId) from GDD 19.3.</summary>
    public struct InteractRequest
    {
        public int RoundId;
        public uint RequestId;
        public ulong TargetNetworkObjectId;
        public byte ActionId;

        public void Write(FastBufferWriter w)
        {
            w.WriteValueSafe(RoundId);
            w.WriteValueSafe(RequestId);
            w.WriteValueSafe(TargetNetworkObjectId);
            w.WriteValueSafe(ActionId);
        }

        public static InteractRequest Read(FastBufferReader r)
        {
            var m = new InteractRequest();
            r.ReadValueSafe(out m.RoundId);
            r.ReadValueSafe(out m.RequestId);
            r.ReadValueSafe(out m.TargetNetworkObjectId);
            r.ReadValueSafe(out m.ActionId);
            return m;
        }
    }

    public struct InteractResultMessage
    {
        public uint RequestId;
        public InteractionResult Result;

        public void Write(FastBufferWriter w)
        {
            w.WriteValueSafe(RequestId);
            w.WriteValueSafe((byte)Result);
        }

        public static InteractResultMessage Read(FastBufferReader r)
        {
            r.ReadValueSafe(out uint id);
            r.ReadValueSafe(out byte result);
            return new InteractResultMessage { RequestId = id, Result = (InteractionResult)result };
        }
    }
}
