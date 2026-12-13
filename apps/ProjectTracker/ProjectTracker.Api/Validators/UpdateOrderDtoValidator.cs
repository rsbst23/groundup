using FluentValidation;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;

namespace ProjectTracker.Api.Validators;

/// <summary>A change to an order (GU-92): the fields of UpdateOrderDto, and a known status.</summary>
public sealed class UpdateOrderDtoValidator : AbstractValidator<UpdateOrderDto>
{
    public UpdateOrderDtoValidator()
    {
        RuleFor(o => o.Status)
            .Must(status => OrderStatuses.All.Contains(status))
            .WithMessage($"'Status' must be one of {string.Join(", ", OrderStatuses.All)}.")
            .WithErrorCode("UnknownStatus");
        RuleFor(o => o.Total).GreaterThanOrEqualTo(0);
        RuleFor(o => o.ItemCount).GreaterThanOrEqualTo(0);
        RuleFor(o => o.ShippingWeight).GreaterThanOrEqualTo(0);
        RuleFor(o => o.TrackingNumber).GreaterThanOrEqualTo(0);
        RuleFor(o => o.DiscountPercent).InclusiveBetween(0, 100);
        RuleFor(o => o.Priority).IsEnumName(typeof(OrderPriority), caseSensitive: false);
    }
}