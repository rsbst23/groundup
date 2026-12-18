using GroundUp.Auth.Core;
using GroundUp.Core.Abstractions;

namespace GroundUp.Auth.Services.Invitations;

/// <summary>
/// The pieces every invitation shares (GU-68, GU-69): the accept URL template from settings, the link built from it,
/// and the expiry.
/// </summary>
internal static class InvitationLinks
{
    /// <summary>
    /// <c>auth.invitations.accept-url</c>, or null when it is not set or has no <c>{token}</c> placeholder.
    /// </summary>
    public static async Task<string?> GetAcceptUrlTemplateAsync(ISettingsService settings, CancellationToken cancellationToken)
    {
        var result = await settings.GetAsync<string>(InvitationSettingKeys.AcceptUrl, cancellationToken);
        var template = result is { Success: true } ? result.Data?.Trim() : null;
        return string.IsNullOrEmpty(template) || !template.Contains(InvitationSettingKeys.TokenPlaceholder, StringComparison.Ordinal)
            ? null
            : template;
    }

    /// <summary>The link: the template with the token and the organization's slug filled in.</summary>
    public static string Build(string template, string token, string tenantSlug)
        => template
            .Replace(InvitationSettingKeys.TokenPlaceholder, Uri.EscapeDataString(token), StringComparison.Ordinal)
            .Replace(InvitationSettingKeys.TenantSlugPlaceholder, Uri.EscapeDataString(tenantSlug), StringComparison.Ordinal);

    /// <summary>
    /// Now plus the lifetime setting (clamped to its limits), or the requested expiry when that is earlier.
    /// </summary>
    public static async Task<DateTime> ComputeExpiryAsync(ISettingsService settings, DateTime? requested, CancellationToken cancellationToken)
    {
        var result = await settings.GetAsync<int>(InvitationSettingKeys.LifetimeHours, cancellationToken);
        var hours = result is { Success: true } && result.Data > 0 ? result.Data : InvitationSettingKeys.LifetimeHoursDefault;
        hours = Math.Clamp(hours, InvitationSettingKeys.LifetimeHoursMin, InvitationSettingKeys.LifetimeHoursMax);

        var latest = DateTime.UtcNow.AddHours(hours);
        return requested is { } value && value.ToUniversalTime() < latest ? value.ToUniversalTime() : latest;
    }
}
