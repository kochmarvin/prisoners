using System;
using System.Collections.Generic;
using ProjectPrison.Domain.Characters;
using ProjectPrison.Domain.Custody;
using ProjectPrison.Domain.Lobby;

namespace ProjectPrison.Domain.Escapes
{
    /// <summary>Route ids from the GDD 7.2 pool. Values are part of the wire format.</summary>
    public enum RouteId : byte
    {
        None = 0,
        Vent = 1,
        Coop = 2,
        Gate = 3,
        Maint = 4,
    }

    /// <summary>ESC-05 states. A successful escape never consumes a route (ESC-01, no usage cap).</summary>
    public enum RouteState : byte
    {
        Unavailable = 0,
        Available = 1,
        Preparing = 2,
        Ready = 3,
        TemporarilyBlocked = 4,
        PermanentlyDisabled = 5,
    }

    public enum RouteActionResult : byte
    {
        Ok = 0,
        WrongState = 1,
        Blocked = 2,
    }

    /// <summary>ESC_VENT (solo route): a blue token at the vent panel opens the vent. Same rules as <see cref="TokenRoute"/>.</summary>
    public sealed class VentRoute : TokenRoute
    {
    }

    /// <summary>
    /// Token route (ESC_VENT, ESC_MAINT): a matching token placed at the station opens the route for everyone.
    /// Guards can block the station temporarily; afterwards the installed token keeps the route ready.
    /// A route not selected for the round stays <see cref="RouteState.Unavailable"/>.
    /// </summary>
    public class TokenRoute
    {
        public RouteState State { get; private set; } = RouteState.Available;
        public bool TokenInstalled { get; private set; }

        public void MarkUnavailable() => State = RouteState.Unavailable;
        public double BlockedUntil { get; private set; }
        public double BlockedSince { get; private set; }

        public RouteActionResult TryInstall()
        {
            if (State == RouteState.TemporarilyBlocked) return RouteActionResult.Blocked;
            if (State != RouteState.Available) return RouteActionResult.WrongState;
            TokenInstalled = true;
            State = RouteState.Ready;
            return RouteActionResult.Ok;
        }

        public RouteActionResult TryBlock(double now, double seconds)
        {
            if (State != RouteState.Available && State != RouteState.Ready) return RouteActionResult.WrongState;
            BlockedSince = now;
            State = RouteState.TemporarilyBlocked;
            BlockedUntil = now + seconds;
            return RouteActionResult.Ok;
        }

        /// <summary>Returns true when the state changed.</summary>
        public bool Tick(double now)
        {
            if (State != RouteState.TemporarilyBlocked || now < BlockedUntil) return false;
            State = TokenInstalled ? RouteState.Ready : RouteState.Available;
            return true;
        }

        public bool IsOpen => State == RouteState.Ready;
    }

    /// <summary>
    /// ESC_COOP (cooperation route): two switches completed within <see cref="SyncWindowSeconds"/> of each other open the gate
    /// for <see cref="OpenSeconds"/>. Guards can reset the release; inmates can cooperate again afterwards.
    /// </summary>
    public sealed class CoopRoute
    {
        public double SyncWindowSeconds { get; set; } = 3;
        public double OpenSeconds { get; set; } = 20;

        private readonly double[] _completedAt = { double.NegativeInfinity, double.NegativeInfinity };

        public RouteState State { get; private set; } = RouteState.Available;
        public double OpenUntil { get; private set; }
        public double BlockedUntil { get; private set; }

        public void MarkUnavailable() => State = RouteState.Unavailable;

        public RouteActionResult TryActivate(int switchIndex, double now)
        {
            if (switchIndex < 0 || switchIndex > 1 || State == RouteState.Unavailable) return RouteActionResult.WrongState;
            if (State == RouteState.TemporarilyBlocked) return RouteActionResult.Blocked;
            _completedAt[switchIndex] = now;
            var other = _completedAt[1 - switchIndex];
            if (now - other <= SyncWindowSeconds)
            {
                State = RouteState.Ready;
                OpenUntil = now + OpenSeconds;
                _completedAt[0] = _completedAt[1] = double.NegativeInfinity;
            }
            else if (State == RouteState.Available)
            {
                State = RouteState.Preparing;
            }
            return RouteActionResult.Ok;
        }

        public RouteActionResult TryReset(double now, double blockSeconds)
        {
            if (State == RouteState.TemporarilyBlocked || State == RouteState.PermanentlyDisabled || State == RouteState.Unavailable) return RouteActionResult.WrongState;
            State = RouteState.TemporarilyBlocked;
            BlockedUntil = now + blockSeconds;
            _completedAt[0] = _completedAt[1] = double.NegativeInfinity;
            return RouteActionResult.Ok;
        }

        public bool Tick(double now)
        {
            switch (State)
            {
                case RouteState.Ready when now >= OpenUntil:
                    State = RouteState.Available;
                    return true;
                case RouteState.TemporarilyBlocked when now >= BlockedUntil:
                    State = RouteState.Available;
                    return true;
                case RouteState.Preparing when now - System.Math.Max(_completedAt[0], _completedAt[1]) > SyncWindowSeconds:
                    State = RouteState.Available;
                    return true;
                default:
                    return false;
            }
        }

        public bool IsOpen => State == RouteState.Ready;
    }

    /// <summary>
    /// ESC_GATE (solo, very risky): the main gate opens only during announced delivery windows. Guards can close it
    /// for the rest of the current window (temporary block). Reaching the exit zone while it is open is the escape.
    /// </summary>
    public sealed class GateRoute
    {
        private readonly List<(double start, double end)> _windows = new List<(double start, double end)>();
        private double _blockedWindowStart = double.NaN;

        public RouteState State { get; private set; } = RouteState.Available;
        public IReadOnlyList<(double start, double end)> Windows => _windows;

        public void MarkUnavailable() => State = RouteState.Unavailable;

        public void AddWindow(double start, double seconds) => _windows.Add((start, start + seconds));

        public bool TryCurrentWindow(double now, out (double start, double end) window)
        {
            foreach (var w in _windows)
                if (now >= w.start && now < w.end)
                {
                    window = w;
                    return true;
                }
            window = default;
            return false;
        }

        public RouteActionResult TryClose(double now)
        {
            if (State == RouteState.Unavailable) return RouteActionResult.WrongState;
            if (!TryCurrentWindow(now, out var w) || _blockedWindowStart.Equals(w.start)) return RouteActionResult.WrongState;
            _blockedWindowStart = w.start;
            State = RouteState.TemporarilyBlocked;
            return RouteActionResult.Ok;
        }

        /// <summary>Returns true when the state changed.</summary>
        public bool Tick(double now)
        {
            if (State == RouteState.Unavailable) return false;
            var open = TryCurrentWindow(now, out var w);
            var next = !open ? RouteState.Available : _blockedWindowStart.Equals(w.start) ? RouteState.TemporarilyBlocked : RouteState.Ready;
            if (next == State) return false;
            State = next;
            return true;
        }

        public bool IsOpen => State == RouteState.Ready;
    }

    /// <summary>
    /// GEN-01 route selection: the round uses a subset of the implemented routes, scaled with the lobby size,
    /// always with at least one solo route (INM-01) and never with more routes than are implemented.
    /// </summary>
    public static class RoutePlanner
    {
        public static readonly RouteId[] Pool = { RouteId.Vent, RouteId.Coop, RouteId.Gate, RouteId.Maint };

        public static bool IsSolo(RouteId route) => route != RouteId.Coop;

        public static void TargetRange(int humans, out int min, out int max)
        {
            if (humans <= 4) { min = 2; max = 3; }
            else if (humans <= 8) { min = 3; max = 4; }
            else { min = 4; max = 4; }
        }

        public static List<RouteId> Select(int seed, int humans)
        {
            var rng = new Random(seed ^ 0x3c6ef372);
            TargetRange(humans, out var min, out var max);
            max = Math.Min(max, Pool.Length);
            var count = rng.Next(min, max + 1);
            var shuffled = new List<RouteId>(Pool);
            Lobby.RoleAssigner.Shuffle(shuffled, rng);
            var chosen = shuffled.GetRange(0, Math.Min(count, shuffled.Count));
            if (!chosen.Exists(IsSolo))
            {
                var solo = shuffled.Find(IsSolo);
                chosen[chosen.Count - 1] = solo;
            }
            chosen.Sort();
            return chosen;
        }
    }

    public enum ExitResult : byte
    {
        Escaped = 0,
        NotAnInmate = 1,
        Inactive = 2,
        Restrained = 3,
        RouteClosed = 4,
    }

    /// <summary>ESC-01/ESC-05: the host decides an escape atomically at the exit trigger; there is no client escape command.</summary>
    public static class ExitRules
    {
        public static ExitResult Validate(Role role, TerminalState terminal, CustodyState custody, bool routeOpen)
        {
            if (role != Role.Inmate) return ExitResult.NotAnInmate;
            if (terminal != TerminalState.None) return ExitResult.Inactive;
            if (custody != CustodyState.Free) return ExitResult.Restrained;
            if (!routeOpen) return ExitResult.RouteClosed;
            return ExitResult.Escaped;
        }
    }
}
