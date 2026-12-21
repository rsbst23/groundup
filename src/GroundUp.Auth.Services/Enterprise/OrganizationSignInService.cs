using FluentValidation;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Services.Validation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Enterprise;

/// <summary>
/// <see cref="IOrganizationSignInService"/> over the current tenant (GU-69 part 2). The permissions are checked by the
/// authorization proxy; this checks that the organization is an enterprise one.
/// </summary>
internal sealed class OrganizationSignInService : IOrganizationSignInService
{
    private readonly ITenantContext _tenantContext;
    private readonly IEnterpriseOrganizationRepository _repository;
    private readonly IValidator<OrganizationSignInDto> _validator;
    private readonly IServiceProvider _services;
    private readonly ILogger<OrganizationSignInService> _logger;

    public OrganizationSignInService(
        ITenantContext tenantContext,
        IEnterpriseOrganizationRepository repository,
        IValidator<OrganizationSignInDto> validator,
        IServiceProvider services,
        ILogger<OrganizationSignInService> logger)
    {
        _tenantContext = tenantContext;
        _repository = repository;
        _validator = validator;
        _services = services;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<OperationResult<OrganizationSignInDto>> GetAsync(CancellationToken cancellationToken = default)
    {
        var tenant = await CurrentEnterpriseAsync(cancellationToken);
        return tenant.Success ? OperationResult<OrganizationSignInDto>.Ok(ToDto(tenant.Data!)) : tenant.AsFailure<OrganizationSignInDto>();
    }

    /// <inheritdoc />
    public async Task<OperationResult<OrganizationSignInDto>> UpdateAsync(OrganizationSignInDto request, CancellationToken cancellationToken = default)
    {
        var validation = await _validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return validation.ToFailure<OrganizationSignInDto>(validation.Errors[0].ErrorMessage);
        }

        var tenant = await CurrentEnterpriseAsync(cancellationToken);
        if (!tenant.Success)
        {
            return tenant.AsFailure<OrganizationSignInDto>();
        }

        var alias = string.IsNullOrWhiteSpace(request.IdentityProviderAlias) ? null : request.IdentityProviderAlias.Trim();
        var updated = await _repository.UpdateSignInAsync(tenant.Data!.Id, request.JoinPolicy, alias, cancellationToken);
        if (!updated.Success)
        {
            return updated.AsFailure<OrganizationSignInDto>();
        }

        _logger.LogInformation("Sign-in of tenant {TenantId} changed: {JoinPolicy}, company sign-in {HasAlias}",
            tenant.Data.Id, request.JoinPolicy, alias is not null);
        return OperationResult<OrganizationSignInDto>.Ok(ToDto(tenant.Data with { JoinPolicy = request.JoinPolicy, IdentityProviderAlias = alias }));
    }

    private async Task<OperationResult<TenantDto>> CurrentEnterpriseAsync(CancellationToken cancellationToken)
    {
        if (_tenantContext.TenantId == Guid.Empty)
        {
            return OperationResult<TenantDto>.Fail("An organization must be selected.", 403, ErrorCodes.TenantRequired);
        }

        var tenant = await _repository.GetAsync(_tenantContext.TenantId, cancellationToken);
        return tenant is { Success: true, Data.IsActive: true }
            ? tenant
            : OperationResult<TenantDto>.Fail(
                "Sign-in settings are for enterprise organizations, which sign in through their own realm.", 422, AuthErrorCodes.EnterpriseOnly);
    }

    private OrganizationSignInDto ToDto(TenantDto tenant)
    {
        // Resolved here: an application without an identity provider module that provisions has no console
        var console = tenant.RealmName is { } realm ? _services.GetService<IIdentityProviderProvisioner>()?.ConsoleUrl(realm) : null;
        return new OrganizationSignInDto(tenant.JoinPolicy, tenant.IdentityProviderAlias, console);
    }
}
