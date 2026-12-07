namespace GroundUp.Auth.Core.Enums;

/// <summary>Why a permission has its outcome for a user (GU-103).</summary>
public enum EffectiveReason
{
    /// <summary>System Admin holds everything and is never restricted.</summary>
    SuperAdmin = 0,

    /// <summary>Tenant Admin of a tenant in the chain allows everything not denied.</summary>
    TenantAdmin = 1,

    /// <summary>A policy allows or denies it.</summary>
    Policy = 2,

    /// <summary>Nothing grants it.</summary>
    None = 3
}
