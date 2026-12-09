using System;
using System.Collections.Generic;
using ProjectPrison.Domain.Access;

namespace ProjectPrison.Domain.Records
{
    /// <summary>INV-01 PROPOSAL anomaly kinds. Never shown as such to anyone; only the displayed fields reveal them.</summary>
    public enum AnomalyKind : byte
    {
        None = 0,
        Benign = 1,
        IdentityClue = 2,
    }

    public struct RecordSubject
    {
        public ushort ActorId;
        public ushort PrisonerNumber;
        public int Cell;
        public JobAssignment Job;
        public byte Appearance;
        /// <summary>Host-internal input. Only used to pick clue subjects; never copied into a record.</summary>
        public bool IsHuman;
    }

    /// <summary>One fictional record as displayed at the security computer (no hidden flags inside).</summary>
    public sealed class InmateRecord
    {
        public ushort ActorId;
        public ushort PrisonerNumber;
        public string Name;
        public int DisplayedCell;
        public JobAssignment DisplayedJob;
        public string Admission;
        public string Release;
        public string Trait;
        public string Remark;
        public byte Appearance;
    }

    /// <summary>The separate register the record can be compared with (GDD 5.3 "Register und Akte").</summary>
    public sealed class RegisterEntry
    {
        public ushort PrisonerNumber;
        public int Cell;
        public string Status;
    }

    public sealed class RecordSet
    {
        public readonly List<InmateRecord> Records = new List<InmateRecord>();
        public readonly List<RegisterEntry> Register = new List<RegisterEntry>();
        public string AdministrationNote;
        /// <summary>Host-internal ground truth for tests and balancing; never sent to clients.</summary>
        public readonly Dictionary<ushort, AnomalyKind> HostAnomalies = new Dictionary<ushort, AnomalyKind>();
    }

    /// <summary>
    /// INV-01: every inmate (NPC or human) gets a fictional record. Some rounds contain no identity clue at all;
    /// otherwise 1–2 human records carry a clue that becomes unambiguous only together with the register and the
    /// administration note (two references, no hidden rule). Harmless errors appear on NPCs and humans alike.
    /// </summary>
    public static class RecordGenerator
    {
        private static readonly string[] FirstNames = { "Ben", "Mika", "Jonas", "Lea", "Timo", "Sara", "Ali", "Nina", "Paul", "Ida", "Emil", "Lina", "Finn", "Mara", "Ole", "Tara", "Yusuf", "Kim", "Lars", "Zoe", "Hugo", "Elif", "Noah", "Rosa" };
        private static readonly string[] LastNames = { "Brandt", "Kaya", "Vogel", "Hahn", "Ritter", "Wolf", "Krämer", "Lang", "Seidel", "Engel", "Busch", "Arnold", "Frank", "Pohl", "Graf", "Jung", "Lorenz", "Simon", "Kuhn", "Berger" };
        private static readonly string[] Traits = { "ruhig", "redselig", "pünktlich", "unruhig", "hilfsbereit", "streitlustig", "verschlossen", "ordentlich" };

        public const string ClueStatus = "Akte nachgereicht";
        public const string ClueRemark = "Aufnahme ohne Vorlauf";

        public static RecordSet Generate(int seed, IReadOnlyList<RecordSubject> subjects, double noClueChance = 0.35)
        {
            var rng = new Random(seed ^ 0x510e527f);
            var set = new RecordSet
            {
                AdministrationNote = $"Hinweis der Verwaltung: Bei Akten mit dem Vermerk \"{ClueRemark}\" steht im Zellenregister \"{ClueStatus}\". Nur diese Kombination betrifft die Neuaufnahmen dieser Woche.",
            };

            var humans = new List<RecordSubject>();
            foreach (var s in subjects) if (s.IsHuman) humans.Add(s);
            var clueSubjects = new HashSet<ushort>();
            if (humans.Count > 0 && rng.NextDouble() >= noClueChance)
            {
                var clues = Math.Min(humans.Count, 1 + (humans.Count >= 4 && rng.NextDouble() < 0.5 ? 1 : 0));
                Lobby.RoleAssigner.Shuffle(humans, rng);
                for (var i = 0; i < clues; i++) clueSubjects.Add(humans[i].ActorId);
            }

            foreach (var s in subjects)
            {
                var anomaly = clueSubjects.Contains(s.ActorId) ? AnomalyKind.IdentityClue : (rng.NextDouble() < 0.18 ? AnomalyKind.Benign : AnomalyKind.None);
                var year = 2018 + rng.Next(8);
                var record = new InmateRecord
                {
                    ActorId = s.ActorId,
                    PrisonerNumber = s.PrisonerNumber,
                    Name = FirstNames[rng.Next(FirstNames.Length)] + " " + LastNames[rng.Next(LastNames.Length)],
                    DisplayedCell = s.Cell,
                    DisplayedJob = s.Job,
                    Admission = $"{1 + rng.Next(28):00}.{1 + rng.Next(12):00}.{year}",
                    Release = $"{1 + rng.Next(28):00}.{1 + rng.Next(12):00}.{year + 2 + rng.Next(8)}",
                    Trait = Traits[rng.Next(Traits.Length)],
                    Remark = string.Empty,
                    Appearance = s.Appearance,
                };
                var entry = new RegisterEntry { PrisonerNumber = s.PrisonerNumber, Cell = s.Cell, Status = "regulär" };

                if (anomaly == AnomalyKind.IdentityClue)
                {
                    record.Remark = ClueRemark;
                    entry.Status = ClueStatus;
                }
                else if (anomaly == AnomalyKind.Benign)
                {
                    // Harmless errors: either a single reference matches the clue pattern half-way, or a plain typo.
                    switch (rng.Next(4))
                    {
                        case 0: record.Remark = ClueRemark; break;           // remark without the register status: no clue
                        case 1: entry.Status = ClueStatus; break;            // register status without the remark: no clue
                        case 2: record.DisplayedCell = (s.Cell + 1 + rng.Next(5)) % 24; break; // wrong cell on the record
                        default: record.Release = record.Admission; break;   // contradictory dates
                    }
                }
                set.Records.Add(record);
                set.Register.Add(entry);
                set.HostAnomalies[s.ActorId] = anomaly;
            }
            set.Records.Sort((a, b) => a.PrisonerNumber.CompareTo(b.PrisonerNumber));
            set.Register.Sort((a, b) => a.PrisonerNumber.CompareTo(b.PrisonerNumber));
            return set;
        }

        /// <summary>The documented rule a guard can apply: remark on the record AND clue status in the register.</summary>
        public static bool MatchesClue(InmateRecord record, RegisterEntry entry) =>
            record.Remark == ClueRemark && entry.Status == ClueStatus && entry.PrisonerNumber == record.PrisonerNumber;
    }
}
