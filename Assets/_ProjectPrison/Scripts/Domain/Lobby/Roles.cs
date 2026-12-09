using System;

namespace ProjectPrison.Domain.Lobby
{
    public enum Role : byte
    {
        None = 0,
        Inmate = 1,
        Guard = 2,
    }

    [Flags]
    public enum RoleMask : byte
    {
        None = 0,
        Inmate = 1,
        Guard = 2,
        Any = Inmate | Guard,
    }

    public enum RolePreference : byte
    {
        None = 0,
        Inmate = 1,
        Guard = 2,
    }

    /// <summary>
    /// LOB-02. Phase 0 implements Random (recommended quota) and Preference.
    /// Free choice, rotation and manual assignment follow in Phase 3.
    /// </summary>
    public enum RoleAssignmentMode : byte
    {
        Random = 0,
        Preference = 1,
    }

    public static class RoleExtensions
    {
        public static RoleMask ToMask(this Role role)
        {
            switch (role)
            {
                case Role.Inmate: return RoleMask.Inmate;
                case Role.Guard: return RoleMask.Guard;
                default: return RoleMask.None;
            }
        }

        public static bool Allows(this RoleMask mask, Role role)
        {
            var roleMask = role.ToMask();
            return roleMask != RoleMask.None && (mask & roleMask) == roleMask;
        }
    }
}
