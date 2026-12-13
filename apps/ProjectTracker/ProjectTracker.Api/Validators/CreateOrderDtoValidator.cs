using FluentValidation;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;

namespace ProjectTracker.Api.Validators;

/// <summary>
/// A new order (GU-92). That the customer is in the organization is checked by OrderService, which
/// can see it.
/// </summary>
public sealed class CreateOrderDtoValidator : AbstractValidator<CreateOrderDto>
{
    public CreateOrderDtoValidator()
    {
        RuleFor(o => o.CustomerId).NotEmpty();
        RuleFor(o => o.Total).GreaterThanOrEqualTo(0);
        RuleFor(o => o.ItemCount).GreaterThanOrEqualTo(0);
        RuleFor(o => o.ShippingWeight).GreaterThanOrEqualTo(0);
        RuleFor(o => o.TrackingNumber).GreaterThanOrEqualTo(0);
        RuleFor(o => o.DiscountPercent).InclusiveBetween(0, 100);
        RuleFor(o => o.Priority).IsEnumName(typeof(OrderPriority), caseSensitive: false);
        RuleFor(o => o.ShipDate)
            .Must((order, shipDate) => shipDate is null || shipDate.Value >= DateOnly.FromDateTime(order.OrderDate))
            .WithMessage("'Ship Date' must not be before the order date.")
            .WithErrorCode("ShipDateBeforeOrderDate");
    }
}