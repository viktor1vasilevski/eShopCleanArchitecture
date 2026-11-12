namespace eShopMonolith.Application.Responses.Order;

public sealed record BasketResponse(IReadOnlyList<BasketLineResponse> Lines)
{
    public static BasketResponse Empty { get; } = new([]);

    public bool IsEmpty => Lines.Count == 0;
    public int ItemCount => Lines.Sum(l => l.Quantity);
    public decimal Total => Lines.Where(l => l.Problem is null).Sum(l => l.LineTotal);

    /// <summary>The lines that can be ordered, at list prices.</summary>
    public decimal Subtotal => Lines.Where(l => l.Problem is null).Sum(l => l.ListLineTotal);

    /// <summary>How much the discounts save on the lines that can be ordered.</summary>
    public decimal Savings => Subtotal - Total;
    public bool CanCheckout => !IsEmpty && Lines.All(l => l.Problem is null);
}
