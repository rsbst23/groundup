namespace GroundUp.Auth.Core.Enums;

/// <summary>
/// Identifies the type of OAuth authentication flow being initiated.
/// Each value corresponds to a distinct onboarding or authentication scenario.
/// </summary>
public enum FlowType
{
    /// <summary>User is creating a brand-new organization (tenant).</summary>
    NewOrganization = 0,

    /// <summary>User is accepting an invitation to join an existing tenant.</summary>
    Invitation = 1,

    /// <summary>User is joining a tenant via a public join link.</summary>
    JoinLink = 2,

    /// <summary>First admin bootstrapping an enterprise tenant.</summary>
    EnterpriseFirstAdmin = 3,

    /// <summary>Enterprise SSO auto-join for federated users.</summary>
    EnterpriseSsoAutoJoin = 4,

    /// <summary>Standard login flow with membership resolution and tenant selection.</summary>
    Login = 5,

    /// <summary>Silent token refresh flow.</summary>
    TokenRefresh = 6,

    /// <summary>Simple signup flow: user registers and auto-joins the configured default tenant.</summary>
    SimpleSignup = 7,

    /// <summary>
    /// A System Admin signs in through the shared realm on any host, including an organization's own
    /// host (GU-117), and gets a session with no organization. Anyone else is refused.
    /// </summary>
    SystemLogin = 8
}
