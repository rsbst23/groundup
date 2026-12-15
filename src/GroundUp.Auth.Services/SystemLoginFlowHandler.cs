using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Services;

/// <summary>
/// Handles the <see cref="FlowType.SystemLogin"/> callback (GU-117): the login flow's code exchange,
/// ID token checks and user resolution, then a session with no organization for a System Admin.
/// The work is <see cref="LoginFlowHandler"/>'s, which branches on the flow type.
/// </summary>
internal sealed class SystemLoginFlowHandler : IFlowHandler
{
    private readonly LoginFlowHandler _login;

    /// <summary>Initializes a new instance of the <see cref="SystemLoginFlowHandler"/> class.</summary>
    public SystemLoginFlowHandler(LoginFlowHandler login)
    {
        _login = login;
    }

    /// <inheritdoc />
    public FlowType HandledFlowType => FlowType.SystemLogin;

    /// <inheritdoc />
    public Task<FlowResult> HandleCallbackAsync(FlowCallbackContext context) => _login.HandleCallbackAsync(context);
}
