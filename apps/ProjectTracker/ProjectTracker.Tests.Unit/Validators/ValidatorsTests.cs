using FluentAssertions;
using FluentValidation;
using GroundUp.Core.Results;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Validators;
using GroundUp.Services.Validation;

namespace ProjectTracker.Tests.Unit.Validators;

/// <summary>Project Tracker's validators (GU-92): one test per rule, with its field and code.</summary>
public sealed class ValidatorsTests
{
    private static IReadOnlyList<FieldError> Errors<T>(AbstractValidator<T> validator, T dto) => validator.Validate(dto).ToFieldErrors();

    private static void ShouldFail<T>(AbstractValidator<T> validator, T dto, string field, string code)
        => Errors(validator, dto).Should().ContainSingle()
            .Which.Should().Match<FieldError>(e => e.Field == field && e.Code == code);

    // Customers

    private static CustomerDto Customer() => new() { Name = "Acme", Email = "orders@acme.example", Phone = "555-0100" };

    [Fact]
    public void Customer_Valid_NoErrors() => Errors(new CustomerDtoValidator(), Customer()).Should().BeEmpty();

    [Fact]
    public void Customer_NoName_NotEmpty()
    {
        var dto = Customer();
        dto.Name = " ";
        ShouldFail(new CustomerDtoValidator(), dto, "name", "NotEmptyValidator");
    }

    [Fact]
    public void Customer_LongName_MaximumLength()
    {
        var dto = Customer();
        dto.Name = new string('a', 201);
        ShouldFail(new CustomerDtoValidator(), dto, "name", "MaximumLengthValidator");
    }

    [Fact]
    public void Customer_NoEmail_NotEmpty()
    {
        var dto = Customer();
        dto.Email = "";
        Errors(new CustomerDtoValidator(), dto).Should().Contain(e => e.Field == "email" && e.Code == "NotEmptyValidator");
    }

    [Fact]
    public void Customer_BadEmail_EmailValidator()
    {
        var dto = Customer();
        dto.Email = "not-an-email";
        ShouldFail(new CustomerDtoValidator(), dto, "email", "EmailValidator");
    }

    [Fact]
    public void Customer_LongEmail_MaximumLength()
    {
        var dto = Customer();
        dto.Email = new string('a', 190) + "@example.com";
        ShouldFail(new CustomerDtoValidator(), dto, "email", "MaximumLengthValidator");
    }

    [Fact]
    public void Customer_LongPhone_MaximumLength()
    {
        var dto = Customer();
        dto.Phone = new string('5', 51);
        ShouldFail(new CustomerDtoValidator(), dto, "phone", "MaximumLengthValidator");
    }

    // Todo items

    [Fact]
    public void TodoItem_Valid_NoErrors()
        => Errors(new TodoItemDtoValidator(), new TodoItemDto { Title = "Call Acme", Description = null }).Should().BeEmpty();

    [Fact]
    public void TodoItem_NoTitle_NotEmpty()
        => ShouldFail(new TodoItemDtoValidator(), new TodoItemDto { Title = "" }, "title", "NotEmptyValidator");

    [Fact]
    public void TodoItem_LongTitle_MaximumLength()
        => ShouldFail(new TodoItemDtoValidator(), new TodoItemDto { Title = new string('t', 201) }, "title", "MaximumLengthValidator");

    [Fact]
    public void TodoItem_LongDescription_MaximumLength()
        => ShouldFail(new TodoItemDtoValidator(), new TodoItemDto { Title = "x", Description = new string('d', 1001) }, "description", "MaximumLengthValidator");

    // Workspaces

    [Fact]
    public void Workspace_Valid_NoErrors()
        => Errors(new WorkspaceDtoValidator(), new WorkspaceDto { Name = "Case A" }).Should().BeEmpty();

    [Fact]
    public void Workspace_NoName_NotEmpty()
        => ShouldFail(new WorkspaceDtoValidator(), new WorkspaceDto { Name = "" }, "name", "NotEmptyValidator");

    [Fact]
    public void Workspace_LongName_MaximumLength()
        => ShouldFail(new WorkspaceDtoValidator(), new WorkspaceDto { Name = new string('w', 201) }, "name", "MaximumLengthValidator");

    [Fact]
    public void Workspace_LongDescription_MaximumLength()
        => ShouldFail(new WorkspaceDtoValidator(), new WorkspaceDto { Name = "x", Description = new string('d', 1001) }, "description", "MaximumLengthValidator");

    // New orders

    private static CreateOrderDto NewOrder() => new()
    {
        CustomerId = Guid.NewGuid(),
        OrderDate = new DateTime(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc),
        Total = 10,
        ItemCount = 1,
        Priority = "High",
        ShippingWeight = 1.5,
        TrackingNumber = 42,
        ShipDate = new DateOnly(2026, 3, 1),
        DiscountPercent = 10,
    };

    [Fact]
    public void CreateOrder_Valid_NoErrors() => Errors(new CreateOrderDtoValidator(), NewOrder()).Should().BeEmpty();

    [Fact]
    public void CreateOrder_PriorityAnyCase_Valid()
    {
        var dto = NewOrder();
        dto.Priority = "critical";
        Errors(new CreateOrderDtoValidator(), dto).Should().BeEmpty();
    }

    [Fact]
    public void CreateOrder_NoCustomer_NotEmpty()
    {
        var dto = NewOrder();
        dto.CustomerId = Guid.Empty;
        ShouldFail(new CreateOrderDtoValidator(), dto, "customerId", "NotEmptyValidator");
    }

    [Theory]
    [InlineData("total")]
    [InlineData("itemCount")]
    [InlineData("shippingWeight")]
    [InlineData("trackingNumber")]
    public void CreateOrder_Negative_GreaterThanOrEqual(string field)
    {
        var dto = NewOrder();
        switch (field)
        {
            case "total": dto.Total = -1; break;
            case "itemCount": dto.ItemCount = -1; break;
            case "shippingWeight": dto.ShippingWeight = -0.1; break;
            default: dto.TrackingNumber = -1; break;
        }

        ShouldFail(new CreateOrderDtoValidator(), dto, field, "GreaterThanOrEqualValidator");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void CreateOrder_DiscountOutOfRange_InclusiveBetween(int discount)
    {
        var dto = NewOrder();
        dto.DiscountPercent = discount;
        ShouldFail(new CreateOrderDtoValidator(), dto, "discountPercent", "InclusiveBetweenValidator");
    }

    [Fact]
    public void CreateOrder_NoDiscountOrShipDate_Valid()
    {
        var dto = NewOrder();
        dto.DiscountPercent = null;
        dto.ShipDate = null;
        Errors(new CreateOrderDtoValidator(), dto).Should().BeEmpty();
    }

    [Fact]
    public void CreateOrder_UnknownPriority_EnumName()
    {
        var dto = NewOrder();
        dto.Priority = "Urgent";
        ShouldFail(new CreateOrderDtoValidator(), dto, "priority", "StringEnumValidator");
    }

    [Fact]
    public void CreateOrder_ShipDateBeforeOrderDate_CustomCode()
    {
        var dto = NewOrder();
        dto.ShipDate = new DateOnly(2026, 2, 28);
        ShouldFail(new CreateOrderDtoValidator(), dto, "shipDate", "ShipDateBeforeOrderDate");
    }

    // Order changes

    private static UpdateOrderDto Change() => new()
    {
        Status = OrderStatuses.Shipped,
        Total = 10,
        ItemCount = 1,
        Priority = "Normal",
        ShippingWeight = 1,
        TrackingNumber = 7,
        DiscountPercent = 0,
    };

    [Fact]
    public void UpdateOrder_EveryStatus_Valid()
    {
        foreach (var status in OrderStatuses.All)
        {
            var dto = Change();
            dto.Status = status;
            Errors(new UpdateOrderDtoValidator(), dto).Should().BeEmpty(status);
        }
    }

    [Fact]
    public void UpdateOrder_UnknownStatus_CustomCode()
    {
        var dto = Change();
        dto.Status = "Lost";
        ShouldFail(new UpdateOrderDtoValidator(), dto, "status", "UnknownStatus");
    }

    [Fact]
    public void UpdateOrder_NegativeTotal_GreaterThanOrEqual()
    {
        var dto = Change();
        dto.Total = -5;
        ShouldFail(new UpdateOrderDtoValidator(), dto, "total", "GreaterThanOrEqualValidator");
    }

    [Fact]
    public void UpdateOrder_DiscountOutOfRange_InclusiveBetween()
    {
        var dto = Change();
        dto.DiscountPercent = 150;
        ShouldFail(new UpdateOrderDtoValidator(), dto, "discountPercent", "InclusiveBetweenValidator");
    }

    [Fact]
    public void UpdateOrder_UnknownPriority_EnumName()
    {
        var dto = Change();
        dto.Priority = "Whenever";
        ShouldFail(new UpdateOrderDtoValidator(), dto, "priority", "StringEnumValidator");
    }
}
