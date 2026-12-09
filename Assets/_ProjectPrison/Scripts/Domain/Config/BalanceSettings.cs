namespace ProjectPrison.Domain.Config
{
    /// <summary>
    /// Shared body values (MOV-01, BalanceConfig in GDD 19.1). One set for every actor:
    /// guards, human inmates and NPCs move with identical numbers. All values are DEFAULT placeholders.
    /// </summary>
    public sealed class BalanceSettings
    {
        public float WalkSpeed = 3.5f;
        public float SprintSpeed = 6.0f;
        public float CrouchSpeed = 1.8f;
        public float JumpHeight = 1.0f;
        public float Gravity = -20f;
        public float StandingHeight = 1.8f;
        public float CrouchHeight = 1.1f;
        public float EyeHeightStanding = 1.6f;
        public float EyeHeightCrouched = 0.95f;

        public float InteractRange = 2.5f;
        /// <summary>Extra server-side range to absorb interpolation delay of the requesting client.</summary>
        public float InteractRangeTolerance = 0.5f;
        public float InteractCooldownSeconds = 0.5f;

        /// <summary>Pitch clamp for the first-person view.</summary>
        public float MaxPitch = 85f;
    }
}
