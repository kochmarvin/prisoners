using System;

namespace ProjectPrison.Domain.Match
{
    /// <summary>Match phases (RND-01 state diagram). Values are part of the wire format.</summary>
    public enum MatchPhase : byte
    {
        Lobby = 0,
        Loading = 1,
        Playing = 2,
        Results = 3,
        /// <summary>PEN-03: shared execution sequence; active clock and all gameplay requests are paused.</summary>
        ExecutionSequence = 4,
    }

    /// <summary>
    /// Authoritative match state machine (RND-01). Lives only on the host.
    /// Every Lobby -> Loading transition opens a new round with a fresh RoundId,
    /// so requests from an older round can be recognised and rejected (NET-03).
    /// </summary>
    public sealed class MatchLifecycle
    {
        public MatchPhase Phase { get; private set; } = MatchPhase.Lobby;

        /// <summary>0 means no round has been opened yet.</summary>
        public int RoundId { get; private set; }

        public event Action<MatchPhase, MatchPhase> PhaseChanged;

        public MatchLifecycle(int lastRoundId = 0)
        {
            RoundId = lastRoundId;
        }

        public bool TryBeginLoading()
        {
            if (Phase != MatchPhase.Lobby) return false;
            RoundId++;
            SetPhase(MatchPhase.Loading);
            return true;
        }

        public bool TryBeginPlaying()
        {
            if (Phase != MatchPhase.Loading) return false;
            SetPhase(MatchPhase.Playing);
            return true;
        }

        public bool TryFailLoading()
        {
            if (Phase != MatchPhase.Loading) return false;
            SetPhase(MatchPhase.Lobby);
            return true;
        }

        public bool TryBeginExecutionSequence()
        {
            if (Phase != MatchPhase.Playing) return false;
            SetPhase(MatchPhase.ExecutionSequence);
            return true;
        }

        public bool TryEndExecutionSequence()
        {
            if (Phase != MatchPhase.ExecutionSequence) return false;
            SetPhase(MatchPhase.Playing);
            return true;
        }

        /// <summary>Playing or ExecutionSequence -> Results.</summary>
        public bool TryFinish()
        {
            if (Phase != MatchPhase.Playing && Phase != MatchPhase.ExecutionSequence) return false;
            SetPhase(MatchPhase.Results);
            return true;
        }

        /// <summary>Results -> Lobby (rematch).</summary>
        public bool TryReturnToLobby()
        {
            if (Phase != MatchPhase.Results) return false;
            SetPhase(MatchPhase.Lobby);
            return true;
        }

        /// <summary>Playing or Loading -> Lobby while the host is still available.</summary>
        public bool TryAbort()
        {
            if (Phase != MatchPhase.Playing && Phase != MatchPhase.Loading && Phase != MatchPhase.ExecutionSequence) return false;
            SetPhase(MatchPhase.Lobby);
            return true;
        }

        private void SetPhase(MatchPhase next)
        {
            var previous = Phase;
            Phase = next;
            PhaseChanged?.Invoke(previous, next);
        }
    }
}
