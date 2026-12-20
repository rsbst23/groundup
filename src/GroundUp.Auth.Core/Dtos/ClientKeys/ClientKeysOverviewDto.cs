namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// The API's sign-in keys and how the rotation stands (GU-143 design §8).
/// </summary>
/// <param name="Keys">Every key, newest first, Retired ones included (the audit trail).</param>
/// <param name="RotationInProgress">True while a New key exists: Rotate now and Import are refused until it is Active.</param>
/// <param name="LastVerifiedAt">When the last check found which clients carry the published keys; null before one.</param>
/// <param name="TargetsBehind">How many clients did not carry them at that check.</param>
/// <param name="WarningDays">How many days before its date a key that needs a person is flagged.</param>
public sealed record ClientKeysOverviewDto(
    IReadOnlyList<ClientKeyDto> Keys,
    bool RotationInProgress,
    DateTime? LastVerifiedAt,
    int? TargetsBehind,
    int WarningDays);
