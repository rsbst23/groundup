namespace GroundUp.Auth.Core.Enums;

/// <summary>The outcome of a permission for a user (GU-103).</summary>
public enum EffectiveDecision
{
    /// <summary>The user holds the permission.</summary>
    Allowed = 0,

    /// <summary>An explicit Deny refuses it.</summary>
    Denied = 1,

    /// <summary>Nothing allows it (implicit deny).</summary>
    NotGranted = 2
}
