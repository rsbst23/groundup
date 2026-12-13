namespace ProjectTracker.Api.Entities;

/// <summary>
/// The statuses an order can have (GU-92). <see cref="Order.Status"/> is a string column; these are
/// the values the update validator accepts.
/// </summary>
public static class OrderStatuses
{
    public const string Pending = "Pending";
    public const string Processing = "Processing";
    public const string Shipped = "Shipped";
    public const string Delivered = "Delivered";
    public const string Cancelled = "Cancelled";

    /// <summary>Every status, in the order an order goes through them.</summary>
    public static readonly IReadOnlyList<string> All = [Pending, Processing, Shipped, Delivered, Cancelled];
}