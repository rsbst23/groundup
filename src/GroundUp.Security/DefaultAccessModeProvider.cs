using GroundUp.Core.Scopes;
using GroundUp.Core.Security;
using GroundUp.Security.Core;
using GroundUp.Security.Core.Configuration;

namespace GroundUp.Security;

/// <summary>
/// The secured type's mode from setup at every scope; Off for every type when no module resolves access (no auth
/// module). Per-scope modes through settings replace it in GU-40 task 4.
/// </summary>
public sealed class DefaultAccessModeProvider : IAccessModeProvider
{
    private readonly bool _securityOff;

    /// <summary>Initializes a new instance of the <see cref="DefaultAccessModeProvider"/> class.</summary>
    public DefaultAccessModeProvider(IRecordAccessResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        _securityOff = resolver is SecurityOffRecordAccessResolver;
    }

    /// <inheritdoc />
    public Task<AccessMode> GetModeAsync(SecuredType type, ScopeRef scope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(type);
        return Task.FromResult(_securityOff ? AccessMode.Off : type.DefaultMode);
    }
}
