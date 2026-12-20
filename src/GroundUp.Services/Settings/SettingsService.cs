using System.Globalization;
using System.Text.RegularExpressions;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Enums;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Events;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

// ReSharper disable ConvertToPrimaryConstructor

namespace GroundUp.Services.Settings;

/// <summary>
/// Sealed, scoped implementation of <see cref="ISettingsService"/> that performs
/// cascade resolution, type-safe deserialization, transparent encryption/decryption,
/// validation, and domain event publishing. Data access goes through
/// <see cref="ISettingsRepository"/>, whose query shapes (lookups by key, scope chain walks,
/// batch value reads) fit the resolution instead of generic CRUD.
/// </summary>
public sealed class SettingsService : ISettingsService
{
    private readonly ISettingsRepository _repository;
    private readonly IEventBus _eventBus;
    private readonly ISettingEncryptionProvider? _encryptionProvider;
    private readonly ISecretResolver? _secretResolver;
    private readonly IScopeChainProvider _scopeChainProvider;
    private readonly IMemoryCache _cache;
    private readonly SettingsCacheOptions _cacheOptions;
    private readonly SettingsCacheKeyTracker _cacheKeyTracker;
    private readonly List<ISettingWriteValidator> _writeValidators;
    private readonly ISettingsAuthorizer _authorizer;
    private readonly IScopeChainService? _chains;

    private const string SecretMask = "***REDACTED***";

    /// <summary>The permission a refused read names (the auth module's settings.read).</summary>
    private const string ReadPermission = GroundUp.Core.Constants.SettingsPermissionKeys.Read;

    /// <summary>
    /// Initializes a new instance of <see cref="SettingsService"/>.
    /// </summary>
    /// <param name="repository">Data access for setting levels, definitions and values.</param>
    /// <param name="eventBus">The event bus for publishing <see cref="SettingChangedEvent"/>.</param>
    /// <param name="scopeChainProvider">The scope chain provider for convenience overloads.</param>
    /// <param name="cache">The in-memory cache for caching resolved settings.</param>
    /// <param name="cacheOptions">Configuration options for cache TTL.</param>
    /// <param name="cacheKeyTracker">Shared tracker for active cache keys.</param>
    /// <param name="authorizer">Decides whether the caller may write or delete a value.</param>
    /// <param name="encryptionProvider">
    /// Optional encryption provider. When null, the service works for non-encrypted settings
    /// and fails with a clear error only when an encrypted setting is actually accessed.
    /// </param>
    /// <param name="secretResolver">
    /// Optional secret resolver. When null, secretref:// values are returned verbatim.
    /// When registered, secretref:// values are resolved via a single-pass call.
    /// </param>
    /// <param name="writeValidators">
    /// Optional cross-value validators run by <c>SetAsync</c> after the built-in checks.
    /// </param>
    /// <param name="chains">
    /// Scope chains, to refuse a value for a scope its level does not know (GU-91). Registered with the
    /// settings module; optional for code that builds the service by hand.
    /// </param>
    public SettingsService(
        ISettingsRepository repository,
        IEventBus eventBus,
        IScopeChainProvider scopeChainProvider,
        IMemoryCache cache,
        IOptions<SettingsCacheOptions> cacheOptions,
        SettingsCacheKeyTracker cacheKeyTracker,
        ISettingsAuthorizer authorizer,
        ISettingEncryptionProvider? encryptionProvider = null,
        ISecretResolver? secretResolver = null,
        IEnumerable<ISettingWriteValidator>? writeValidators = null,
        IScopeChainService? chains = null)
    {
        _chains = chains;
        _writeValidators = writeValidators?.ToList() ?? [];
        _repository = repository;
        _eventBus = eventBus;
        _scopeChainProvider = scopeChainProvider;
        _cache = cache;
        _cacheOptions = cacheOptions.Value;
        _cacheKeyTracker = cacheKeyTracker;
        _authorizer = authorizer;
        _encryptionProvider = encryptionProvider;
        _secretResolver = secretResolver;
    }

    /// <inheritdoc />
    public async Task<OperationResult<T>> GetAsync<T>(
        string key,
        IReadOnlyList<SettingScopeEntry> scopeChain,
        CancellationToken cancellationToken = default)
    {
        var cacheKey = $"settings:get:{key}:{ComputeScopeChainHash(scopeChain)}";

        try
        {
            if (_cache.TryGetValue(cacheKey, out OperationResult<T>? cached) && cached is not null)
            {
                return cached;
            }
        }
        catch
        {
            // Cache exceptions are swallowed — fall through to DB resolution
        }

        var result = await ResolveFromDatabaseAsync<T>(key, scopeChain, cancellationToken);

        try
        {
            _cache.Set(cacheKey, result, _cacheOptions.CacheDuration);
            _cacheKeyTracker.Track(cacheKey);
        }
        catch
        {
            // Cache exceptions are swallowed — result is still returned
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<OperationResult<SettingValueDto>> SetAsync(
        string key,
        string value,
        Guid levelId,
        Guid? scopeId,
        CancellationToken cancellationToken = default)
    {
        // The level's key decides the scope: System has one scope, every other level needs one.
        // This only checks the request's shape, so it may run before authorization.
        var levelKey = await _repository.GetLevelKeyByIdAsync(levelId, cancellationToken);
        if (!TryResolveScope(levelKey, scopeId, out var effectiveScopeId, out var scopeError))
        {
            return OperationResult<SettingValueDto>.BadRequest(scopeError);
        }

        // Authorization next, so a caller without rights learns nothing about the key or its rules.
        // An empty value clears the value here (below), so it is a delete and needs the delete right, not the
        // update right (GU-118: one key per operation, nothing implied).
        var clearing = string.IsNullOrWhiteSpace(value);
        var denied = await AuthorizeAsync<SettingValueDto>(write: !clearing, key, levelId, levelKey, effectiveScopeId, cancellationToken);
        if (denied is not null)
        {
            return denied;
        }

        var definition = await _repository.GetDefinitionByKeyAsync(key, cancellationToken);

        if (definition is null)
        {
            return OperationResult<SettingValueDto>.NotFound($"Setting '{key}' not found");
        }

        // Validation: IsReadOnly
        if (definition.IsReadOnly)
        {
            return OperationResult<SettingValueDto>.BadRequest($"Setting '{key}' is read-only");
        }

        // Validation: AllowedLevels
        if (!definition.AllowedLevelIds.Contains(levelId))
        {
            return OperationResult<SettingValueDto>.BadRequest(
                $"Level '{levelId}' is not allowed for setting '{key}'");
        }

        // Scope fits level (GU-91): a scope the level's hierarchy does not know is refused
        if (levelKey != ScopeLevelKeys.System
            && _chains is not null
            && await _chains.GetChainAsync(new ScopeRef(levelId, effectiveScopeId), cancellationToken) is null)
        {
            return OperationResult<SettingValueDto>.BadRequest(
                $"There is no scope '{effectiveScopeId}' at the '{levelKey}' level for setting '{key}'");
        }

        // An empty value clears the value here, so the scope inherits again (GU-91). A required
        // setting keeps its System value: there is nothing above it to inherit.
        if (string.IsNullOrWhiteSpace(value))
        {
            if (definition.IsRequired && levelKey == ScopeLevelKeys.System)
            {
                return OperationResult<SettingValueDto>.BadRequest($"Setting '{key}' requires a value");
            }

            var removed = await _repository.DeleteValueAsync(definition.Id, levelId, effectiveScopeId, cancellationToken);
            if (removed is not null)
            {
                await PublishChangeAsync(definition, levelId, effectiveScopeId, removed.Value, null, cancellationToken);
            }

            return OperationResult<SettingValueDto>.Ok(null, $"Cleared '{key}' here; the value is inherited.");
        }

        // Validation: data type, options, multiple values (GU-91)
        if (SettingValueValidator.Validate(definition, value) is { } typeError)
        {
            return OperationResult<SettingValueDto>.BadRequest(typeError);
        }

        // Validation: MinValue / MaxValue (numeric types, only when value is not empty)
        var numericValidation = ValidateNumericRange(definition, value);
        if (numericValidation is not null)
        {
            return numericValidation;
        }

        // Validation: MinLength / MaxLength (only when value is not empty)
        if (!string.IsNullOrEmpty(value))
        {
            if (definition.MinLength.HasValue && value.Length < definition.MinLength.Value)
            {
                return OperationResult<SettingValueDto>.BadRequest(
                    $"Value must be at least {definition.MinLength.Value} characters for setting '{key}'");
            }

            if (definition.MaxLength.HasValue && value.Length > definition.MaxLength.Value)
            {
                return OperationResult<SettingValueDto>.BadRequest(
                    $"Value must be at most {definition.MaxLength.Value} characters for setting '{key}'");
            }
        }

        // Validation: RegexPattern (only when value is not empty)
        if (!string.IsNullOrEmpty(definition.RegexPattern) && !string.IsNullOrEmpty(value))
        {
            if (!Regex.IsMatch(value, definition.RegexPattern))
            {
                var message = definition.ValidationMessage
                    ?? $"Value does not match the required pattern for setting '{key}'";
                return OperationResult<SettingValueDto>.BadRequest(message);
            }
        }

        // Validation: registered cross-value validators (for example "tenant value <= System value")
        if (_writeValidators.Count > 0)
        {
            var writeContext = new SettingWriteContext(key, value, levelId, levelKey, effectiveScopeId);

            foreach (var validator in _writeValidators)
            {
                var error = await validator.ValidateAsync(writeContext, cancellationToken);
                if (error is not null)
                {
                    return OperationResult<SettingValueDto>.BadRequest(error);
                }
            }
        }

        // Encryption (an empty value never gets here: it clears the value above)
        var valueToStore = value;
        if (definition.IsEncrypted)
        {
            if (_encryptionProvider is null)
            {
                return OperationResult<SettingValueDto>.Fail(
                    $"Encryption provider required to write encrypted setting '{key}'", 500);
            }

            valueToStore = _encryptionProvider.Encrypt(value);
        }

        // Upsert: insert or update the value at this level and scope
        var change = await _repository.UpsertValueAsync(
            definition.Id, levelId, effectiveScopeId, valueToStore, cancellationToken);
        var oldValue = change.OldValue;

        await PublishChangeAsync(definition, levelId, effectiveScopeId, oldValue, value, cancellationToken);

        return OperationResult<SettingValueDto>.Ok(change.Value);
    }

    /// <inheritdoc />
    public async Task<OperationResult> DeleteValueAsync(
        Guid settingValueId,
        CancellationToken cancellationToken = default)
    {
        var found = await _repository.FindValueAsync(settingValueId, cancellationToken);

        if (found is null)
        {
            return OperationResult.NotFound($"Setting value '{settingValueId}' not found");
        }

        var settingKey = found.DefinitionKey;
        var levelId = found.Value.LevelId;
        var scopeId = found.Value.ScopeId;

        var levelKey = await _repository.GetLevelKeyByIdAsync(levelId, cancellationToken);
        var deniedDelete = await AuthorizeAsync<object>(write: false, settingKey, levelId, levelKey, scopeId, cancellationToken);
        if (deniedDelete is not null)
        {
            return deniedDelete.StatusCode == 401
                ? OperationResult.Unauthorized(deniedDelete.Message)
                : OperationResult.Forbidden(deniedDelete.Message);
        }
        var oldValue = found.Value.Value;

        if (!await _repository.DeleteValueByIdAsync(settingValueId, cancellationToken))
        {
            // Removed by someone else between the read and the delete
            return OperationResult.NotFound($"Setting value '{settingValueId}' not found");
        }

        var definition = await _repository.GetDefinitionByKeyAsync(settingKey, cancellationToken);
        await PublishChangeAsync(settingKey, definition?.IsSecret ?? false, levelId, scopeId, oldValue, null, cancellationToken);

        return OperationResult.Ok();
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<ResolvedSettingDto>>> ListAsync(FilterParams filter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var scopeChain = await _scopeChainProvider.GetScopeChainAsync(cancellationToken);
        if (await RefuseReadAsync<PaginatedData<ResolvedSettingDto>>(scopeChain, cancellationToken) is { } refused)
        {
            return refused;
        }

        // A page of definitions in SQL, then that page's values in one query (GU-91 design §6)
        var page = await _repository.GetDefinitionsPageAsync(filter, visibleOnly: true, cancellationToken);
        var items = await ResolveDefinitionsAsync(page.Items, scopeChain, cancellationToken);
        return OperationResult<PaginatedData<ResolvedSettingDto>>.Ok(new PaginatedData<ResolvedSettingDto>
        {
            Items = items,
            PageNumber = page.PageNumber,
            PageSize = page.PageSize,
            TotalRecords = page.TotalRecords
        });
    }

    /// <inheritdoc />
    public async Task<OperationResult> DeleteValuesForScopeAsync(ScopeRef scope, CancellationToken cancellationToken = default)
    {
        var keys = await _repository.DeleteValuesForScopeAsync(scope.LevelId, scope.ScopeId, cancellationToken);

        // One event per key, so the cache drops what it held for them. The old values are gone with
        // the scope; the events carry none
        foreach (var key in keys)
        {
            await PublishChangeAsync(key, isSecret: true, scope.LevelId, scope.ScopeId, null, null, cancellationToken);
        }

        return OperationResult.Ok();
    }

    /// <summary>
    /// Publishes <see cref="SettingChangedEvent"/> (fire-and-forget). A secret's values are masked
    /// (GU-91), so no handler or log sees them.
    /// </summary>
    private Task PublishChangeAsync(
        SettingDefinitionDto definition, Guid levelId, Guid scopeId, string? oldValue, string? newValue,
        CancellationToken cancellationToken)
        => PublishChangeAsync(definition.Key, definition.IsSecret, levelId, scopeId, oldValue, newValue, cancellationToken);

    private async Task PublishChangeAsync(
        string key, bool isSecret, Guid levelId, Guid scopeId, string? oldValue, string? newValue,
        CancellationToken cancellationToken)
    {
        try
        {
            await _eventBus.PublishAsync(new SettingChangedEvent
            {
                SettingKey = key,
                LevelId = levelId,
                ScopeId = scopeId,
                OldValue = isSecret ? SettingValueReader.Mask(oldValue) : oldValue,
                NewValue = isSecret ? SettingValueReader.Mask(newValue) : newValue
            }, cancellationToken);
        }
        catch
        {
            // Fire-and-forget: event publishing failures do not affect the operation result
        }
    }

    /// <summary>
    /// Runs the registered <see cref="ISettingsAuthorizer"/>. Returns <c>null</c> when the operation is allowed,
    /// otherwise a Forbidden or Unauthorized result to return to the caller. Nothing is written or published on denial.
    /// </summary>
    private async Task<OperationResult<T>?> AuthorizeAsync<T>(
        bool write, string key, Guid levelId, string? levelKey, Guid scopeId, CancellationToken cancellationToken)
    {
        var decision = write
            ? await _authorizer.AuthorizeWriteAsync(key, levelId, levelKey, scopeId, cancellationToken)
            : await _authorizer.AuthorizeDeleteAsync(key, levelId, levelKey, scopeId, cancellationToken);

        return decision switch
        {
            SettingsAuthorizationResult.Allowed => null,
            SettingsAuthorizationResult.Unauthenticated => OperationResult<T>.Unauthorized(),
            _ => OperationResult<T>.Forbidden()
        };
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<ResolvedSettingDto>>> GetAllForScopeAsync(
        IReadOnlyList<SettingScopeEntry> scopeChain,
        CancellationToken cancellationToken = default)
    {
        if (await RefuseReadAsync<IReadOnlyList<ResolvedSettingDto>>(scopeChain, cancellationToken) is { } refused)
        {
            return refused;
        }

        var cacheKey = $"settings:all:{ComputeScopeChainHash(scopeChain)}";

        try
        {
            if (_cache.TryGetValue(cacheKey, out OperationResult<IReadOnlyList<ResolvedSettingDto>>? cached) && cached is not null)
            {
                return cached;
            }
        }
        catch
        {
            // Cache exceptions are swallowed — fall through to DB resolution
        }

        var result = await ResolveAllFromDatabaseAsync(scopeChain, cancellationToken);

        try
        {
            _cache.Set(cacheKey, result, _cacheOptions.CacheDuration);
            _cacheKeyTracker.Track(cacheKey);
        }
        catch
        {
            // Cache exceptions are swallowed — result is still returned
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<ResolvedSettingDto>>> GetGroupAsync(
        string groupKey,
        IReadOnlyList<SettingScopeEntry> scopeChain,
        CancellationToken cancellationToken = default)
    {
        if (await RefuseReadAsync<IReadOnlyList<ResolvedSettingDto>>(scopeChain, cancellationToken) is { } refused)
        {
            return refused;
        }

        var cacheKey = $"settings:group:{groupKey}:{ComputeScopeChainHash(scopeChain)}";

        try
        {
            if (_cache.TryGetValue(cacheKey, out OperationResult<IReadOnlyList<ResolvedSettingDto>>? cached) && cached is not null)
            {
                return cached;
            }
        }
        catch
        {
            // Cache exceptions are swallowed — fall through to DB resolution
        }

        var result = await ResolveGroupFromDatabaseAsync(groupKey, scopeChain, cancellationToken);

        try
        {
            _cache.Set(cacheKey, result, _cacheOptions.CacheDuration);
            _cacheKeyTracker.Track(cacheKey);
        }
        catch
        {
            // Cache exceptions are swallowed — result is still returned
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<OperationResult<T>> GetAsync<T>(
        string key,
        CancellationToken cancellationToken = default)
    {
        var scopeChain = await _scopeChainProvider.GetScopeChainAsync(cancellationToken);
        return await GetAsync<T>(key, scopeChain, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<ResolvedSettingDto>>> GetAllForScopeAsync(
        CancellationToken cancellationToken = default)
    {
        var scopeChain = await _scopeChainProvider.GetScopeChainAsync(cancellationToken);
        return await GetAllForScopeAsync(scopeChain, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<ResolvedSettingDto>>> GetGroupAsync(
        string groupKey,
        CancellationToken cancellationToken = default)
    {
        var scopeChain = await _scopeChainProvider.GetScopeChainAsync(cancellationToken);
        return await GetGroupAsync(groupKey, scopeChain, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<object?>> GetTypedValueAsync(
        string key,
        CancellationToken cancellationToken = default)
    {
        // The HTTP read is checked here, not with [RequiresPermission]: a "read below" right held above
        // the request's scope counts too (GU-91)
        var scopeChain = await _scopeChainProvider.GetScopeChainAsync(cancellationToken);
        if (await RefuseReadAsync<object?>(scopeChain, cancellationToken) is { } refused)
        {
            return refused;
        }

        // Look up the definition to determine the DataType
        var definition = await _repository.GetDefinitionByKeyAsync(key, cancellationToken);

        if (definition is null)
        {
            return OperationResult<object?>.NotFound($"Setting '{key}' not found");
        }

        // Dispatch to the correct typed GetAsync based on DataType
        var typed = definition.DataType switch
        {
            SettingDataType.String => BoxResult(await GetAsync<string>(key, scopeChain, cancellationToken)),
            SettingDataType.Int => BoxResult(await GetAsync<int>(key, scopeChain, cancellationToken)),
            SettingDataType.Long => BoxResult(await GetAsync<long>(key, scopeChain, cancellationToken)),
            SettingDataType.Decimal => BoxResult(await GetAsync<decimal>(key, scopeChain, cancellationToken)),
            SettingDataType.Bool => BoxResult(await GetAsync<bool>(key, scopeChain, cancellationToken)),
            SettingDataType.DateTime => BoxResult(await GetAsync<DateTime>(key, scopeChain, cancellationToken)),
            SettingDataType.Date => BoxResult(await GetAsync<DateOnly>(key, scopeChain, cancellationToken)),
            SettingDataType.Json => BoxResult(await GetAsync<string>(key, scopeChain, cancellationToken)),
            _ => OperationResult<object?>.Fail($"Unsupported data type '{definition.DataType}' for setting '{key}'", 400)
        };

        // This is the HTTP read: a secret is masked for every caller, like the list reads. Internal
        // code that needs the value reads it with GetAsync<T>, which is not masked.
        // An empty secret is not set: masking it would say it is
        if (definition.IsSecret && typed.Success && typed.Data is not null && !(typed.Data is string text && text.Length == 0))
        {
            return OperationResult<object?>.Ok(SecretMask);
        }

        return typed;
    }

    /// <summary>
    /// Boxes a typed OperationResult into OperationResult&lt;object?&gt;.
    /// </summary>
    private static OperationResult<object?> BoxResult<T>(OperationResult<T> result)
    {
        return result.Success ? OperationResult<object?>.Ok(result.Data) : result.AsFailure<object?>();
    }

    /// <summary>
    /// A 403 PERMISSION_REQUIRED refusal when the caller may not read settings at the chain's most
    /// specific scope (<see cref="ISettingsAuthorizer.CanReadAsync"/>); null when they may, or when the
    /// chain is empty (nothing to read).
    /// </summary>
    private async Task<OperationResult<T>?> RefuseReadAsync<T>(
        IReadOnlyList<SettingScopeEntry> scopeChain, CancellationToken cancellationToken)
    {
        if (scopeChain.Count == 0
            || await _authorizer.CanReadAsync(new ScopeRef(scopeChain[0].LevelId, scopeChain[0].ScopeId), cancellationToken))
        {
            return null;
        }

        return OperationResult<T>.Fail(
            $"You need the permission {ReadPermission}.", 403, ErrorCodes.PermissionRequired, [ReadPermission]);
    }

    /// <inheritdoc />
    public async Task<OperationResult<SettingDefinitionDto>> EnsureDefinitionAsync(
        EnsureSettingDefinitionRequest request,
        CancellationToken cancellationToken = default)
    {
        // The repository creates group, definition and level links in one transaction and handles
        // a concurrent create of the same key by returning the winner.
        return await _repository.EnsureDefinitionAsync(request, cancellationToken);
    }

    #region Private Helpers

    /// <summary>
    /// The scope a value is stored under. At the System level the one System scope (a request may
    /// leave the scope empty); every other level needs a scope. An unknown level passes the scope
    /// through (empty when missing): authorization and the allowed-levels check refuse it.
    /// </summary>
    private static bool TryResolveScope(string? levelKey, Guid? scopeId, out Guid effectiveScopeId, out string error)
    {
        error = string.Empty;

        if (levelKey == ScopeLevelKeys.System)
        {
            effectiveScopeId = ScopeIds.System;
            if (scopeId is null || scopeId == ScopeIds.System)
            {
                return true;
            }

            error = "The System level has one scope; leave the scope empty.";
            return false;
        }

        effectiveScopeId = scopeId ?? Guid.Empty;
        if (levelKey is not null && (scopeId is null || scopeId == Guid.Empty || scopeId == ScopeIds.System))
        {
            error = $"A scope is required at the '{levelKey}' level.";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Resolves a single setting from the database (bypassing cache).
    /// </summary>
    private async Task<OperationResult<T>> ResolveFromDatabaseAsync<T>(
        string key,
        IReadOnlyList<SettingScopeEntry> scopeChain,
        CancellationToken cancellationToken)
    {
        var definition = await _repository.GetDefinitionByKeyAsync(key, cancellationToken);

        if (definition is null)
        {
            return OperationResult<T>.NotFound($"Setting '{key}' not found");
        }

        // The chain's values in one query (GU-91), the most specific allowed one wins
        var values = await _repository.GetValuesAsync([definition.Id], scopeChain, cancellationToken);
        var effectiveValue = ResolveEffectiveValue(definition, values, scopeChain).Value;

        // Req 3.4: short-circuit null/empty/whitespace before calling Decrypt
        if (definition.IsEncrypted && !string.IsNullOrWhiteSpace(effectiveValue))
        {
            if (_encryptionProvider is null)
            {
                return OperationResult<T>.Fail(
                    $"Encryption provider required to read encrypted setting '{key}'", 500);
            }

            effectiveValue = _encryptionProvider.Decrypt(effectiveValue);
        }

        // Req 4.2–4.8: single-pass secret reference resolution on read path
        if (effectiveValue is not null && effectiveValue.StartsWith("secretref://", StringComparison.Ordinal))
        {
            if (_secretResolver is not null)
            {
                var resolved = await _secretResolver.ResolveAsync(effectiveValue, cancellationToken);
                if (resolved is null)
                {
                    return OperationResult<T>.Fail(
                        $"Secret reference could not be resolved for setting '{key}'", 500);
                }

                // Return resolved verbatim — even if it itself begins with "secretref://" (single-pass, Req 4.8)
                effectiveValue = resolved;
            }
            // No resolver registered → literal pass-through (Req 4.3)
        }

        return SettingValueConverter.Convert<T>(effectiveValue, definition.DataType, definition.AllowMultiple, key);
    }

    /// <summary>
    /// Resolves all visible settings from the database (bypassing cache).
    /// </summary>
    private async Task<OperationResult<IReadOnlyList<ResolvedSettingDto>>> ResolveAllFromDatabaseAsync(
        IReadOnlyList<SettingScopeEntry> scopeChain,
        CancellationToken cancellationToken)
    {
        // Lists leave out hidden definitions (GU-91); a read by key still finds them
        var definitions = (await _repository.GetAllDefinitionsAsync(cancellationToken)).Where(d => d.IsVisible).ToList();
        var results = await ResolveDefinitionsAsync(definitions, scopeChain, cancellationToken);
        return OperationResult<IReadOnlyList<ResolvedSettingDto>>.Ok(results.OrderBy(r => r.Definition.DisplayOrder).ToList());
    }

    /// <summary>
    /// Resolves all visible settings in a group from the database (bypassing cache).
    /// </summary>
    private async Task<OperationResult<IReadOnlyList<ResolvedSettingDto>>> ResolveGroupFromDatabaseAsync(
        string groupKey,
        IReadOnlyList<SettingScopeEntry> scopeChain,
        CancellationToken cancellationToken)
    {
        var group = await _repository.GetGroupByKeyAsync(groupKey, cancellationToken);

        if (group is null)
        {
            return OperationResult<IReadOnlyList<ResolvedSettingDto>>.NotFound(
                $"Setting group '{groupKey}' not found");
        }

        var definitions = (await _repository.GetDefinitionsByGroupAsync(group.Id, cancellationToken)).Where(d => d.IsVisible).ToList();
        var results = await ResolveDefinitionsAsync(definitions, scopeChain, cancellationToken);
        return OperationResult<IReadOnlyList<ResolvedSettingDto>>.Ok(results.OrderBy(r => r.Definition.DisplayOrder).ToList());
    }

    /// <summary>
    /// The effective values of <paramref name="definitions"/> for the chain: one values query for all of
    /// them (GU-91), decrypted, secret references resolved, secrets masked, and where each comes from
    /// (the source scope's level key and name, from the chain; no extra query).
    /// </summary>
    private async Task<List<ResolvedSettingDto>> ResolveDefinitionsAsync(
        IReadOnlyList<SettingDefinitionDto> definitions,
        IReadOnlyList<SettingScopeEntry> scopeChain,
        CancellationToken cancellationToken)
    {
        var definitionIds = definitions.Select(d => d.Id).ToList();
        var allValues = await _repository.GetValuesAsync(definitionIds, scopeChain, cancellationToken);
        var names = await ChainNamesAsync(scopeChain, cancellationToken);

        var results = new List<ResolvedSettingDto>(definitions.Count);
        foreach (var definition in definitions)
        {
            var resolved = ResolveEffectiveValue(definition, allValues, scopeChain);
            var effectiveValue = resolved.Value;

            // Req 3.4: short-circuit null/empty/whitespace before calling Decrypt; a stored value only
            // (the definition default is stored plain)
            if (resolved.SourceLevelId is not null && definition.IsEncrypted && !string.IsNullOrWhiteSpace(effectiveValue))
            {
                // Without a provider the value cannot be read
                effectiveValue = _encryptionProvider?.Decrypt(effectiveValue);
            }

            // Req 4.2–4.8: single-pass secret reference resolution on read path
            if (effectiveValue is not null && effectiveValue.StartsWith("secretref://", StringComparison.Ordinal) && _secretResolver is not null)
            {
                effectiveValue = await _secretResolver.ResolveAsync(effectiveValue, cancellationToken);
            }

            if (definition.IsSecret)
            {
                effectiveValue = SettingValueReader.Mask(effectiveValue);
            }

            var source = resolved.SourceLevelId is { } levelId && resolved.SourceScopeId is { } scopeId
                && names.TryGetValue(new SettingScopeEntry(levelId, scopeId), out var name)
                ? name
                : default;
            results.Add(new ResolvedSettingDto(
                definition,
                effectiveValue,
                resolved.SourceLevelId,
                resolved.SourceScopeId,
                resolved.IsInherited,
                source.LevelKey,
                source.Name));
        }

        return results;
    }

    /// <summary>The chain's scopes by (level, scope): their level key and name; empty without chain support.</summary>
    private async Task<Dictionary<SettingScopeEntry, (string? LevelKey, string? Name)>> ChainNamesAsync(
        IReadOnlyList<SettingScopeEntry> scopeChain, CancellationToken cancellationToken)
    {
        var names = new Dictionary<SettingScopeEntry, (string? LevelKey, string? Name)>();
        if (_chains is null || scopeChain.Count == 0
            || await _chains.GetChainAsync(new ScopeRef(scopeChain[0].LevelId, scopeChain[0].ScopeId), cancellationToken) is not { } chain)
        {
            return names;
        }

        foreach (var node in chain.Nodes)
        {
            names[new SettingScopeEntry(node.Scope.LevelId, node.Scope.ScopeId)] = (node.LevelKey, node.Name);
        }

        return names;
    }
    /// <summary>
    /// Computes a deterministic hash from the scope chain entries for use in cache keys.
    /// Uses <see cref="HashCode.Combine"/> on ordered (LevelId, ScopeId) pairs.
    /// </summary>
    internal static int ComputeScopeChainHash(IReadOnlyList<SettingScopeEntry> scopeChain)
    {
        if (scopeChain is not { Count: > 0 })
        {
            return 0;
        }

        var hash = new HashCode();
        foreach (var entry in scopeChain)
        {
            hash.Add(entry.LevelId);
            hash.Add(entry.ScopeId);
        }

        return hash.ToHashCode();
    }

    /// <summary>
    /// Resolves the effective value for a definition by walking the scope chain.
    /// </summary>
    private static ResolvedValue ResolveEffectiveValue(
        SettingDefinitionDto definition,
        IReadOnlyList<SettingValueDto> allValues,
        IReadOnlyList<SettingScopeEntry> scopeChain)
    {
        var allowedLevelIds = definition.AllowedLevelIds.ToHashSet();

        if (scopeChain is { Count: > 0 })
        {
            for (var i = 0; i < scopeChain.Count; i++)
            {
                var entry = scopeChain[i];

                if (!allowedLevelIds.Contains(entry.LevelId))
                {
                    continue;
                }

                // A row without a value (written before empty writes deleted, GU-91) is no value
                var match = allValues.FirstOrDefault(v =>
                    v.SettingDefinitionId == definition.Id &&
                    v.LevelId == entry.LevelId &&
                    v.ScopeId == entry.ScopeId &&
                    v.Value is not null);

                if (match is not null)
                {
                    return new ResolvedValue(
                        match.Value,
                        match.LevelId,
                        match.ScopeId,
                        IsInherited: i > 0);
                }
            }
        }

        // Fall back to default
        return new ResolvedValue(
            definition.DefaultValue,
            SourceLevelId: null,
            SourceScopeId: null,
            IsInherited: true);
    }

    /// <summary>
    /// Validates numeric range constraints (MinValue/MaxValue) for numeric data types.
    /// Returns null if validation passes, or a BadRequest result if it fails.
    /// </summary>
    private static OperationResult<SettingValueDto>? ValidateNumericRange(
        SettingDefinitionDto definition,
        string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (definition.MinValue is null && definition.MaxValue is null)
        {
            return null;
        }

        if (definition.DataType is not (SettingDataType.Int or SettingDataType.Long or SettingDataType.Decimal))
        {
            return null;
        }

        if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var numericValue))
        {
            return null; // Let type conversion handle the parse failure later
        }

        if (definition.MinValue is not null)
        {
            if (decimal.TryParse(definition.MinValue, NumberStyles.Number, CultureInfo.InvariantCulture, out var min))
            {
                if (numericValue < min)
                {
                    return OperationResult<SettingValueDto>.BadRequest(
                        $"Value must be at least {definition.MinValue} for setting '{definition.Key}'");
                }
            }
        }

        if (definition.MaxValue is not null)
        {
            if (decimal.TryParse(definition.MaxValue, NumberStyles.Number, CultureInfo.InvariantCulture, out var max))
            {
                if (numericValue > max)
                {
                    return OperationResult<SettingValueDto>.BadRequest(
                        $"Value must be at most {definition.MaxValue} for setting '{definition.Key}'");
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Internal record for holding resolved value data during bulk resolution.
    /// </summary>
    private sealed record ResolvedValue(
        string? Value,
        Guid? SourceLevelId,
        Guid? SourceScopeId,
        bool IsInherited);

    #endregion
}
