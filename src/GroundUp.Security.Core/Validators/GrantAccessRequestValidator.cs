using FluentValidation;
using GroundUp.Security.Core.Dtos;

namespace GroundUp.Security.Core.Validators;

/// <summary>A grant names an item type, an item, a role and a policy (GU-40).</summary>
public sealed class GrantAccessRequestValidator : AbstractValidator<GrantAccessRequest>
{
    /// <summary>Initializes a new instance of the <see cref="GrantAccessRequestValidator"/> class.</summary>
    public GrantAccessRequestValidator()
    {
        RuleFor(r => r.ItemType).NotEmpty().MaximumLength(200);
        RuleFor(r => r.ItemId).NotEmpty();
        RuleFor(r => r.RoleId).NotEmpty();
        RuleFor(r => r.PolicyId).NotEmpty();
    }
}
