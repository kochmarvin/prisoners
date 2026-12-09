namespace ProjectPrison.Domain.Results
{
    public enum RoundOutcome : byte
    {
        None = 0,
        GuardWin = 1,
        Draw = 2,
        InmateWin = 3,
        /// <summary>NET-04: match aborted or incomplete; no win is derived from it.</summary>
        Aborted = 4,
    }

    /// <summary>WIN-01. Only escaped human inmates count; NPC escapes never change the outcome.</summary>
    public static class RoundOutcomeRules
    {
        public const int DefaultInmateWinThreshold = 2;

        public static RoundOutcome Resolve(int escapedHumanInmates, int inmateWinThreshold = DefaultInmateWinThreshold)
        {
            if (inmateWinThreshold < 2) inmateWinThreshold = 2;
            if (escapedHumanInmates <= 0) return RoundOutcome.GuardWin;
            if (escapedHumanInmates < inmateWinThreshold) return RoundOutcome.Draw;
            return RoundOutcome.InmateWin;
        }
    }
}
