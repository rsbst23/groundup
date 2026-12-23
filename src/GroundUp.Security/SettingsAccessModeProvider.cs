using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using GroundUp.Core.Security;
using GroundUp.Security.Core;
using GroundUp.Security.Core.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Security;

/// <summary>
/// The mode and recompute of a secured type at a scope from its settings along the scope's chain (GU-40, G6, G8): a
/// project's own value, else its organization's, else the system's, else the setup's default. Without the settings
/// module the setup's defaults. The mode is Off for every type when no module resolves access (no auth). A change
/// counts on the next request; nothing is recomputed. Answers are kept for the rest of the request (scoped).
/// </summary>
public sealed class SettingsAccessModeProvider : IAccessModeProvider
{
    private readonly bool _securityOff;
    private readonly ISettingsService? _settings;
    private readonly IScopeChainService? _chains;
    private readonly Dictionary<(string Key, ScopeRef Scope), string?> _known = [];

    /// <summary>Initializes a new instance of the <see cref="SettingsAccessModeProvider"/> class.</summary>
    public SettingsAccessModeProvider(IRecordAccessResolver resolver, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(services);
        _securityOff = resolver is SecurityOffRecordAccessResolver;
        _settings = services.GetService<ISettingsService>();
        _chains = services.GetService<IScopeChainService>();
    }

    /// <inheritdoc />
    public async Task<AccessMode> GetModeAsync(SecuredType type, ScopeRef scope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (_securityOff)
        {
            return AccessMode.Off;
        }

        var value = await ReadAsync(SecuritySettingKeys.Mode(type), scope, cancellationToken);
        return Enum.TryParse<AccessMode>(value, ignoreCase: true, out var mode) && Enum.IsDefined(mode) ? mode : type.DefaultMode;
    }

    /// <inheritdoc />
    public async Task<RecomputeMode> GetRecomputeAsync(SecuredType type, ScopeRef scope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(type);
        var value = await ReadAsync(SecuritySettingKeys.Recompute(type), scope, cancellationToken);
        return Enum.TryParse<RecomputeMode>(value, ignoreCase: true, out var recompute) && Enum.IsDefined(recompute) ? recompute : type.DefaultRecompute;
    }

    private async Task<string?> ReadAsync(string key, ScopeRef scope, CancellationToken cancellationToken)
    {
        if (_settings is null || _chains is null)
        {
            return null;
        }

        if (_known.TryGetValue((key, scope), out var known))
        {
            return known;
        }

        string? value = null;
        if (await _chains.GetChainAsync(scope, cancellationToken) is { } chain)
        {
            var entries = chain.Nodes.Select(n => new SettingScopeEntry(n.Scope.LevelId, n.Scope.ScopeId)).ToList();
            var result = await _settings.GetAsync<string>(key, entries, cancellationToken);
            value = result.Success ? result.Data : null;
        }

        _known[(key, scope)] = value;
        return value;
    }
}
