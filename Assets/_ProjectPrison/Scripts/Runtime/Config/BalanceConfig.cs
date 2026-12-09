using ProjectPrison.Domain.Config;
using UnityEngine;

namespace ProjectPrison.Config
{
    /// <summary>
    /// Static balance data (GDD 19.1 BalanceConfig). Read-only at runtime: <see cref="ToSettings"/> creates a copy,
    /// so round state never mutates the asset.
    /// </summary>
    [CreateAssetMenu(menuName = "Project Prison/Balance Config", fileName = "BalanceConfig")]
    public sealed class BalanceConfig : ScriptableObject
    {
        [Header("Body (MOV-01, identical for every role and NPCs)")]
        [Min(0.1f)] public float walkSpeed = 3.5f;
        [Min(0.1f)] public float sprintSpeed = 6.0f;
        [Min(0.1f)] public float crouchSpeed = 1.8f;
        [Min(0f)] public float jumpHeight = 1.0f;
        public float gravity = -20f;
        [Min(0.5f)] public float standingHeight = 1.8f;
        [Min(0.5f)] public float crouchHeight = 1.1f;
        [Min(0.1f)] public float eyeHeightStanding = 1.6f;
        [Min(0.1f)] public float eyeHeightCrouched = 0.95f;
        [Range(10f, 89f)] public float maxPitch = 85f;

        [Header("Interaction")]
        [Min(0.5f)] public float interactRange = 2.5f;
        [Min(0f)] public float interactRangeTolerance = 0.5f;
        [Min(0f)] public float interactCooldownSeconds = 0.5f;

        public BalanceSettings ToSettings()
        {
            return new BalanceSettings
            {
                WalkSpeed = walkSpeed,
                SprintSpeed = Mathf.Max(walkSpeed, sprintSpeed),
                CrouchSpeed = Mathf.Min(walkSpeed, crouchSpeed),
                JumpHeight = jumpHeight,
                Gravity = gravity < 0f ? gravity : -20f,
                StandingHeight = standingHeight,
                CrouchHeight = Mathf.Min(standingHeight, crouchHeight),
                EyeHeightStanding = eyeHeightStanding,
                EyeHeightCrouched = Mathf.Min(eyeHeightStanding, eyeHeightCrouched),
                MaxPitch = maxPitch,
                InteractRange = interactRange,
                InteractRangeTolerance = interactRangeTolerance,
                InteractCooldownSeconds = interactCooldownSeconds,
            };
        }
    }
}
