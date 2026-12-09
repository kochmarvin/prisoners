using System;

namespace ProjectPrison.Domain.Schedule
{
    /// <summary>RND-02 day phases. Values are part of the wire format.</summary>
    public enum DayPhase : byte
    {
        MorningRollCall = 0,
        Breakfast = 1,
        Work = 2,
        Lunch = 3,
        FreeTime = 4,
        EveningRollCall = 5,
        Night = 6,
    }

    /// <summary>
    /// A compressed prison day (RND-02). Phase lengths come from the GDD 3.2 minute table (2/3/5/3/5/3/4 of 25)
    /// and scale proportionally with the configured round length.
    /// </summary>
    public sealed class DaySchedule
    {
        public static readonly DayPhase[] Order =
        {
            DayPhase.MorningRollCall, DayPhase.Breakfast, DayPhase.Work, DayPhase.Lunch,
            DayPhase.FreeTime, DayPhase.EveningRollCall, DayPhase.Night,
        };

        private static readonly double[] DefaultWeights = { 2, 3, 5, 3, 5, 3, 4 };

        private readonly double[] _starts;
        private readonly double[] _ends;

        public double TotalSeconds { get; }
        public int Count => Order.Length;

        public DaySchedule(double totalSeconds)
        {
            if (totalSeconds <= 0) throw new ArgumentOutOfRangeException(nameof(totalSeconds));
            TotalSeconds = totalSeconds;
            var sum = 0.0;
            foreach (var w in DefaultWeights) sum += w;
            _starts = new double[Order.Length];
            _ends = new double[Order.Length];
            var t = 0.0;
            for (var i = 0; i < Order.Length; i++)
            {
                _starts[i] = t;
                t += totalSeconds * DefaultWeights[i] / sum;
                _ends[i] = i == Order.Length - 1 ? totalSeconds : t;
            }
        }

        public int IndexAt(double activeElapsed)
        {
            for (var i = 0; i < Order.Length; i++)
                if (activeElapsed < _ends[i]) return i;
            return Order.Length - 1;
        }

        public DayPhase PhaseAt(double activeElapsed) => Order[IndexAt(activeElapsed)];
        public double StartOf(int index) => _starts[index];
        public double EndOf(int index) => _ends[index];

        public static bool IsRollCall(DayPhase phase) => phase == DayPhase.MorningRollCall || phase == DayPhase.EveningRollCall;
        public static bool IsMeal(DayPhase phase) => phase == DayPhase.Breakfast || phase == DayPhase.Lunch || phase == DayPhase.EveningRollCall;

        public static string DisplayName(DayPhase phase)
        {
            switch (phase)
            {
                case DayPhase.MorningRollCall: return "Morgenappell";
                case DayPhase.Breakfast: return "Frühstück";
                case DayPhase.Work: return "Arbeitszeit";
                case DayPhase.Lunch: return "Mittagessen";
                case DayPhase.FreeTime: return "Hofgang / Freizeit";
                case DayPhase.EveningRollCall: return "Abendessen / Abendappell";
                case DayPhase.Night: return "Nachtruhe";
                default: return phase.ToString();
            }
        }
    }

    /// <summary>Active match clock (RND-01 PROPOSAL): stops while paused, e.g. during the execution sequence.</summary>
    public sealed class MatchClock
    {
        public double ActiveElapsed { get; private set; }
        public bool Paused { get; set; }

        public void Advance(double deltaSeconds)
        {
            if (!Paused && deltaSeconds > 0) ActiveElapsed += deltaSeconds;
        }

        /// <summary>Development and tests only: jump to a point of the day.</summary>
        public void SetElapsed(double seconds) => ActiveElapsed = Math.Max(0, seconds);
    }
}
