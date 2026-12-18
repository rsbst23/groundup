namespace GroundUp.Auth.Services.Enterprise;

/// <summary>
/// An organization's own address (GU-69, design §6), from <c>auth.application.public-url</c>: the same scheme and port,
/// with <c>{slug}.</c> before the host (<c>http://localhost:5173</c> gives <c>http://acme.localhost:5173</c>). Used for
/// an enterprise realm's app client addresses and for the first-admin link.
/// </summary>
public static class OrganizationAddress
{
    /// <summary>
    /// The public URL as an origin, or null when it is not one: an absolute http or https address with a host, and
    /// no path, query or fragment. Its host must also be <paramref name="defaultDomain"/>, the domain the
    /// organizations' hosts and cookies hang under.
    /// </summary>
    /// <param name="publicUrl">The setting's value.</param>
    /// <param name="defaultDomain"><c>auth.application.default-domain</c>.</param>
    public static Uri? ParsePublicUrl(string? publicUrl, string? defaultDomain)
    {
        if (string.IsNullOrWhiteSpace(publicUrl)
            || !Uri.TryCreate(publicUrl.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || string.IsNullOrEmpty(uri.Host)
            || uri.AbsolutePath != "/"
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment)
            || !string.IsNullOrEmpty(uri.UserInfo))
        {
            return null;
        }

        return string.Equals(uri.Host, defaultDomain?.Trim(), StringComparison.OrdinalIgnoreCase) ? uri : null;
    }

    /// <summary>The organization's origin, <c>{scheme}://{slug}.{host}[:{port}]</c>, with no trailing slash.</summary>
    /// <param name="publicUrl">The parsed public URL (<see cref="ParsePublicUrl"/>).</param>
    /// <param name="slug">The organization's slug.</param>
    public static string OriginOf(Uri publicUrl, string slug)
        => publicUrl.IsDefaultPort
            ? $"{publicUrl.Scheme}://{slug}.{publicUrl.Host}"
            : $"{publicUrl.Scheme}://{slug}.{publicUrl.Host}:{publicUrl.Port}";

    /// <summary>The sign-in callback on the organization's host.</summary>
    /// <param name="origin">The organization's origin (<see cref="OriginOf"/>).</param>
    /// <param name="callbackPath"><c>AuthOptions.CallbackPath</c>.</param>
    public static string CallbackOf(string origin, string callbackPath)
        => origin + (callbackPath.StartsWith('/') ? callbackPath : "/" + callbackPath);

    /// <summary>Where Keycloak may return after sign-out: the organization's home.</summary>
    /// <param name="origin">The organization's origin.</param>
    public static string PostLogoutOf(string origin) => origin + "/";

    /// <summary>
    /// The invitation accept URL template for an invitation into the organization: when the template is on the public
    /// URL's origin, the same template on the organization's origin (<c>http://acme.localhost:5173/invite/{token}</c>),
    /// so the invitee signs in on the organization's host. A template on another origin is returned as it is.
    /// </summary>
    /// <param name="acceptUrlTemplate"><c>auth.invitations.accept-url</c>, with its <c>{token}</c> placeholder.</param>
    /// <param name="publicUrl">The parsed public URL.</param>
    /// <param name="slug">The organization's slug.</param>
    public static string AcceptUrlOf(string acceptUrlTemplate, Uri publicUrl, string slug)
    {
        if (!Uri.TryCreate(acceptUrlTemplate, UriKind.Absolute, out var template)
            || !string.Equals(template.GetLeftPart(UriPartial.Authority), publicUrl.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase))
        {
            return acceptUrlTemplate;
        }

        // Replace only the origin, so the {token} placeholder and the rest of the template stay as written
        var pathStart = acceptUrlTemplate.IndexOf('/', acceptUrlTemplate.IndexOf("://", StringComparison.Ordinal) + 3);
        return OriginOf(publicUrl, slug) + (pathStart < 0 ? string.Empty : acceptUrlTemplate[pathStart..]);
    }
}
