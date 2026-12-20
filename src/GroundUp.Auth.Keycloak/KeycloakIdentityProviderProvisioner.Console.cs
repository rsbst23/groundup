using System.Net;
using System.Text.Json.Nodes;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Keycloak;

/// <summary>
/// The realm's administration console rights (GU-69 part 2, design §8): Keycloak's <c>realm-management</c> client roles.
/// A TenantAdmin gets <see cref="IdentityProviderRoles"/> only, so they can connect their company's identity provider
/// and cannot change the app client, its keys, the realm's login rules or its users.
/// </summary>
internal sealed partial class KeycloakIdentityProviderProvisioner
{
    /// <summary>The client whose roles are a realm's console rights.</summary>
    internal const string RealmManagementClientId = "realm-management";

    /// <summary>
    /// The console rights for identity providers: the realm read-only (the provider pages need its flows), and the
    /// providers and their mappers.
    /// </summary>
    internal static readonly IReadOnlyList<string> IdentityProviderRoles =
        ["view-realm", "view-identity-providers", "manage-identity-providers"];

    /// <summary>Most holders read per role; a realm's console users are a handful.</summary>
    private const int MaxHolders = 1000;

    /// <inheritdoc />
    public async Task<OperationResult<RealmConsoleAccess>> GetConsoleAccessAsync(
        string realmName, bool includeOtherRights, CancellationToken cancellationToken = default)
    {
        if (Refuse(realmName) is { } refused)
        {
            return refused.AsFailure<RealmConsoleAccess>();
        }

        var client = await RealmManagementAsync(realmName, cancellationToken);
        if (!client.Success)
        {
            return client.AsFailure<RealmConsoleAccess>();
        }

        var roleNames = IdentityProviderRoles.ToList();
        if (includeOtherRights)
        {
            var all = await SendAsync(HttpMethod.Get, $"admin/realms/{realmName}/clients/{client.Data}/roles", null, cancellationToken);
            if (all.Failure is { } failure)
            {
                return failure.AsFailure<RealmConsoleAccess>();
            }

            if (all.Status != HttpStatusCode.OK || all.Body is not JsonArray roles)
            {
                return Error("read the console rights of", realmName, all.Status).AsFailure<RealmConsoleAccess>();
            }

            roleNames.AddRange(roles.Select(r => r?["name"]?.GetValue<string>())
                .OfType<string>()
                .Where(n => !IdentityProviderRoles.Contains(n)));
        }

        var held = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var others = new List<RealmConsoleRight>();
        foreach (var role in roleNames)
        {
            var holders = await SendAsync(HttpMethod.Get,
                $"admin/realms/{realmName}/clients/{client.Data}/roles/{Uri.EscapeDataString(role)}/users?first=0&max={MaxHolders}",
                null, cancellationToken);
            if (holders.Failure is { } failure)
            {
                return failure.AsFailure<RealmConsoleAccess>();
            }

            if (holders.Status != HttpStatusCode.OK || holders.Body is not JsonArray users)
            {
                return Error("read the console rights of", realmName, holders.Status).AsFailure<RealmConsoleAccess>();
            }

            foreach (var userId in users.Select(u => u?["id"]?.GetValue<string>()).OfType<string>())
            {
                if (IdentityProviderRoles.Contains(role))
                {
                    (held.TryGetValue(userId, out var set) ? set : held[userId] = new HashSet<string>(StringComparer.Ordinal)).Add(role);
                }
                else
                {
                    others.Add(new RealmConsoleRight(userId, role));
                }
            }
        }

        var full = held.Where(h => h.Value.Count == IdentityProviderRoles.Count).Select(h => h.Key).ToHashSet(StringComparer.Ordinal);
        var partial = held.Keys.Where(k => !full.Contains(k)).ToHashSet(StringComparer.Ordinal);
        return OperationResult<RealmConsoleAccess>.Ok(new RealmConsoleAccess(full, partial, others));
    }

    /// <inheritdoc />
    public string? ConsoleUrl(string realmName)
    {
        var baseUrl = _options.CurrentValue.PublicBaseUrl;
        // A realm's own console: its users sign in there with their realm account
        return string.IsNullOrWhiteSpace(baseUrl) || Refuse(realmName) is not null
            ? null
            : $"{baseUrl.TrimEnd('/')}/admin/{Uri.EscapeDataString(realmName)}/console/";
    }

    /// <inheritdoc />
    public Task<OperationResult> SetIdentityProviderAdminAsync(
        string realmName, string userId, bool granted, CancellationToken cancellationToken = default)
        => MapRolesAsync(realmName, userId, IdentityProviderRoles, granted, cancellationToken);

    /// <inheritdoc />
    public Task<OperationResult> RemoveConsoleRightAsync(
        string realmName, string userId, string right, CancellationToken cancellationToken = default)
        => MapRolesAsync(realmName, userId, [right], granted: false, cancellationToken);

    /// <summary>Adds or removes <c>realm-management</c> roles on a user's role mappings.</summary>
    private async Task<OperationResult> MapRolesAsync(
        string realmName, string userId, IReadOnlyList<string> roleNames, bool granted, CancellationToken cancellationToken)
    {
        if (Refuse(realmName) is { } refused)
        {
            return refused;
        }

        var client = await RealmManagementAsync(realmName, cancellationToken);
        if (!client.Success)
        {
            return client.AsFailure();
        }

        // Role mappings name each role by id and name
        var representations = new JsonArray();
        foreach (var name in roleNames)
        {
            var role = await SendAsync(HttpMethod.Get,
                $"admin/realms/{realmName}/clients/{client.Data}/roles/{Uri.EscapeDataString(name)}", null, cancellationToken);
            if (role.Failure is { } failure)
            {
                return failure;
            }

            if (role.Status == HttpStatusCode.NotFound && !granted)
            {
                continue;
            }

            if (role.Status != HttpStatusCode.OK || role.Body?["id"]?.GetValue<string>() is not { } roleId)
            {
                return Error("read a console right of", realmName, role.Status);
            }

            representations.Add(new JsonObject { ["id"] = roleId, ["name"] = name });
        }

        if (representations.Count == 0)
        {
            return OperationResult.Ok();
        }

        var path = $"admin/realms/{realmName}/users/{Uri.EscapeDataString(userId)}/role-mappings/clients/{client.Data}";
        var response = await SendAsync(granted ? HttpMethod.Post : HttpMethod.Delete, path, representations, cancellationToken);
        if (response.Failure is { } sendFailure)
        {
            return sendFailure;
        }

        // A user who no longer exists has no rights to remove
        if (response.Status == HttpStatusCode.NotFound && !granted)
        {
            return OperationResult.Ok();
        }

        return response.Status == HttpStatusCode.NoContent
            ? OperationResult.Ok()
            : Error(granted ? "grant console rights in" : "remove console rights in", realmName, response.Status);
    }

    /// <summary>The internal id of the realm's <c>realm-management</c> client.</summary>
    private async Task<OperationResult<string>> RealmManagementAsync(string realmName, CancellationToken cancellationToken)
    {
        var response = await SendAsync(HttpMethod.Get,
            $"admin/realms/{realmName}/clients?clientId={RealmManagementClientId}", null, cancellationToken);
        if (response.Failure is { } failure)
        {
            return failure.AsFailure<string>();
        }

        return response.Status == HttpStatusCode.OK
               && response.Body is JsonArray { Count: 1 } clients
               && clients[0]?["id"]?.GetValue<string>() is { } id
            ? OperationResult<string>.Ok(id)
            : Error("find the console client of", realmName, response.Status).AsFailure<string>();
    }
}
