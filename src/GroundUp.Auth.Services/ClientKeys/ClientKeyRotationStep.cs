namespace GroundUp.Auth.Services.ClientKeys;

/// <summary>
/// What one <see cref="ClientKeyRotator.AdvanceAsync"/> did (GU-143 design §6.3).
/// </summary>
public enum ClientKeyRotationStep
{
    /// <summary>Nothing to do.</summary>
    None = 0,

    /// <summary>A purpose with no key got its first, Active at once.</summary>
    FirstKeyCreated,

    /// <summary>(a) A New key was created.</summary>
    NewKeyCreated,

    /// <summary>(b) Every client carries the New key.</summary>
    Published,

    /// <summary>(b) Some clients do not carry the New key yet; the next run retries.</summary>
    PublishPending,

    /// <summary>(c) The New key is Active, the old one Retiring.</summary>
    Activated,

    /// <summary>(d) A Retiring key was removed from every client and Retired.</summary>
    Retired,

    /// <summary>(d) Some clients still carry a Retiring key; the next run retries.</summary>
    RetirePending,

    /// <summary>(d, provisioning) A Retiring key's private key was erased; it stays on the client until the next setup run.</summary>
    Erased,

    /// <summary>The step could not start: the provider or algorithm settings name nothing usable, or there is no publisher.</summary>
    Blocked
}
