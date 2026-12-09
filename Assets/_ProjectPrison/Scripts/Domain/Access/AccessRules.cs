using System.Collections.Generic;
using ProjectPrison.Domain.Schedule;

namespace ProjectPrison.Domain.Access
{
    /// <summary>Map zones (MAP-01). Values are part of the wire format.</summary>
    public enum ZoneKind : byte
    {
        None = 0,
        CellBlock = 1,
        Cell = 2,
        Hall = 3,
        Canteen = 4,
        Yard = 5,
        RollCall = 6,
        Workshop = 7,
        Showers = 8,
        Security = 9,
        Detention = 10,
        Execution = 11,
        EscapeArea = 12,
        Infirmary = 13,
    }

    public enum AccessRule : byte
    {
        Allowed = 0,
        Forbidden = 1,
        /// <summary>Allowed only with the matching work assignment.</summary>
        AssignmentOnly = 2,
        /// <summary>Allowed only in the own cell.</summary>
        OwnCellOnly = 3,
    }

    public enum JobAssignment : byte
    {
        None = 0,
        Kitchen = 1,
        Workshop = 2,
        Cleaning = 3,
    }

    /// <summary>
    /// RND-03 access matrix (DEFAULT). GDD terms mapped as follows: "erlaubt" and "bei Freigabe erlaubt" = Allowed,
    /// "nur mit Zuweisung" and "eingeschränkt" for work rooms = AssignmentOnly, other "eingeschränkt" = Forbidden,
    /// "eigene Zelle" = OwnCellOnly. See DECISIONS D-022.
    /// </summary>
    public static class ZoneRuleTable
    {
        private const AccessRule A = AccessRule.Allowed;
        private const AccessRule F = AccessRule.Forbidden;
        private const AccessRule J = AccessRule.AssignmentOnly;
        private const AccessRule O = AccessRule.OwnCellOnly;

        // Columns follow DayPhase order: MorningRollCall, Breakfast, Work, Lunch, FreeTime, EveningRollCall, Night.
        private static readonly Dictionary<ZoneKind, AccessRule[]> Table = new Dictionary<ZoneKind, AccessRule[]>
        {
            { ZoneKind.CellBlock, new[] { A, A, A, A, A, A, F } },
            { ZoneKind.Cell, new[] { A, A, A, A, A, A, O } },
            { ZoneKind.Hall, new[] { A, A, A, A, A, A, F } },
            { ZoneKind.Canteen, new[] { F, A, J, A, A, A, F } },
            { ZoneKind.Yard, new[] { A, F, A, F, A, A, F } },
            { ZoneKind.RollCall, new[] { A, F, A, F, A, A, F } },
            { ZoneKind.Workshop, new[] { F, F, J, F, F, F, F } },
            { ZoneKind.Showers, new[] { A, A, A, A, A, A, F } },
            { ZoneKind.Infirmary, new[] { A, A, A, A, A, A, F } },
            { ZoneKind.Security, new[] { F, F, F, F, F, F, F } },
            { ZoneKind.Detention, new[] { F, F, F, F, F, F, F } },
            { ZoneKind.Execution, new[] { F, F, F, F, F, F, F } },
            { ZoneKind.EscapeArea, new[] { F, F, F, F, F, F, F } },
        };

        public static AccessRule Get(DayPhase phase, ZoneKind zone)
        {
            if (zone == ZoneKind.None) return AccessRule.Allowed;
            return Table.TryGetValue(zone, out var row) ? row[(int)phase] : AccessRule.Forbidden;
        }

        public static JobAssignment RequiredJob(ZoneKind zone)
        {
            switch (zone)
            {
                case ZoneKind.Canteen: return JobAssignment.Kitchen;
                case ZoneKind.Workshop: return JobAssignment.Workshop;
                default: return JobAssignment.None;
            }
        }
    }

    public static class AccessPolicy
    {
        /// <summary>Personal permission of an inmate. Physical doors and actual location are separate states (RND-03).</summary>
        public static bool IsAllowed(DayPhase phase, ZoneKind zone, int zoneCellIndex, int ownCellIndex, JobAssignment job)
        {
            switch (ZoneRuleTable.Get(phase, zone))
            {
                case AccessRule.Allowed: return true;
                case AccessRule.AssignmentOnly: return job != JobAssignment.None && job == ZoneRuleTable.RequiredJob(zone);
                case AccessRule.OwnCellOnly: return zone == ZoneKind.Cell && zoneCellIndex == ownCellIndex;
                default: return false;
            }
        }
    }
}
