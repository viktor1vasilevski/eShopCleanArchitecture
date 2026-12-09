using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Primitives;
using eShopMonolith.Domain.Services;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Entities;

/// <summary>
/// An order. It owns its lines and keeps a snapshot of each product's name and price at the moment it was placed,
/// so later catalog changes never change what the customer bought. The total is always computed here.
/// <para>
/// Plain monolith: the lines point to the real <see cref="Product"/>, so placing an order <b>takes the stock</b> and
/// cancelling it <b>gives the stock back</b> – in the same unit of work as the order itself. No reservation, no compensation.
/// </para>
/// <code>
/// Placed ──Ship──► Shipped ──Deliver──► Delivered
///   │
///   └──Cancel──► Cancelled
/// </code>
/// </summary>
public sealed class Order : Entity
{
    public const int NumberMaxLength = 20;

    /// <summary>
    /// How many orders a customer may have waiting to be shipped. Pay on delivery means an order costs nothing until
    /// it arrives, yet it takes the stock at once: without a limit, one account could block the whole stock with orders
    /// nobody pays for. A rule over many orders needs the database, so the checkout checks it (like a unique name).
    /// </summary>
    public const int MaxPlacedOrdersPerCustomer = 3;

    private readonly List<OrderLine> _lines = [];

    /// <summary>Readable number for people, e.g. "2026-001042". The id stays the technical key.</summary>
    public string Number { get; private set; } = null!;

    /// <summary><c>null</c> once the customer deleted their account (see <see cref="Anonymise"/>).</summary>
    public Guid? CustomerId { get; private set; }
    public Customer? Customer { get; private set; }

    public DeliveryAddress DeliveryAddress { get; private set; } = null!;
    public OrderStatus Status { get; private set; }

    /// <summary>What the customer pays: the sum of the lines after discounts. Stored, so lists can show it without the lines.</summary>
    public decimal Total { get; private set; }

    public IReadOnlyList<OrderLine> Lines => _lines.AsReadOnly();

    /// <summary>The sum of the lines at list prices (before discounts). Needs the lines loaded.</summary>
    public decimal Subtotal => LoadedLines.Sum(l => l.ListLineTotal);

    /// <summary>How much the customer saved with discounts. Needs the lines loaded.</summary>
    public decimal DiscountTotal => Subtotal - Total;

    // An order is never placed without lines, so none means "loaded without them" (e.g. GetByIdAsync). Without this
    // check the subtotal would be 0 and the discount a negative amount – wrong numbers instead of a clear error.
    private List<OrderLine> LoadedLines => _lines.Count > 0
        ? _lines
        : throw new InvalidOperationException("Load the order with its lines before asking for its subtotal.");

    public bool CanBeCancelled => Status == OrderStatus.Placed;

    /// <summary>Not yet delivered or cancelled: the shop still has work to do.</summary>
    public bool IsOpen => Status is OrderStatus.Placed or OrderStatus.Shipped;

    // For EF Core only.
    private Order() { }

    /// <summary>
    /// Places an order for the given products and quantities at the given prices (with their discounts), freezing the
    /// names and prices and taking the stock. Fails if a product is hidden, there is not enough stock or a price no
    /// longer matches the product's list price – nothing is changed then.
    /// </summary>
    public static Order Place(
        string number, Customer customer, DeliveryAddress deliveryAddress,
        IReadOnlyCollection<(Product Product, int Quantity, PriceQuote Price)> items)
    {
        if (string.IsNullOrWhiteSpace(number) || number.Length > NumberMaxLength)
            throw new DomainException(DomainErrorCodes.OrderNumberRequired, "Order number is required.");
        if (customer is null)
            throw new DomainException(DomainErrorCodes.OrderCustomerRequired, "Customer is required.");
        ArgumentNullException.ThrowIfNull(deliveryAddress);
        if (items.Count == 0)
            throw new DomainException(DomainErrorCodes.OrderEmpty, "An order needs at least one product.");
        // Before anything reads a product (DistinctBy below): a missing one is a broken rule, not a NullReferenceException.
        if (items.Any(i => i.Product is null))
            throw new DomainException(DomainErrorCodes.OrderLineInvalid, "Every order line needs a product.");
        if (items.DistinctBy(i => i.Product.Id).Count() != items.Count)
            throw new DomainException(DomainErrorCodes.OrderLineInvalid, "Each product can appear only once in an order.");

        // Check everything before changing anything, so a failure leaves every product untouched.
        foreach (var (product, quantity, price) in items)
        {
            if (price is null || price.ListPrice != product.Price.Value || price.FinalPrice <= 0 || price.FinalPrice > price.ListPrice)
                throw new DomainException(DomainErrorCodes.OrderLineInvalid, $"The price of \"{product.Name}\" changed. Please try again.");
            if (!product.IsActive)
                throw new DomainException(DomainErrorCodes.OrderProductNotAvailable, $"\"{product.Name}\" is no longer available.");
            if (Quantity.Create(quantity).Value > product.Stock.Value)
                throw new DomainException(DomainErrorCodes.StockInsufficient,
                    product.Stock.IsZero
                        ? $"\"{product.Name}\" is out of stock."
                        : $"Only {product.Stock.Value} of \"{product.Name}\" left in stock.");
        }

        var order = new Order
        {
            Number = number,
            Customer = customer,
            CustomerId = customer.Id,
            DeliveryAddress = deliveryAddress,
            Status = OrderStatus.Placed,
        };

        foreach (var (product, quantity, price) in items)
        {
            product.DecreaseStock(quantity);
            order._lines.Add(new OrderLine(product, Quantity.Create(quantity), price));
        }

        order.Total = order._lines.Sum(l => l.LineTotal);
        return order;
    }

    public void Ship() => MoveTo(OrderStatus.Shipped, from: OrderStatus.Placed, "Only a placed order can be shipped.");

    public void Deliver() => MoveTo(OrderStatus.Delivered, from: OrderStatus.Shipped, "Only a shipped order can be delivered.");

    /// <summary>Cancels a placed order and gives the stock back. The lines must be loaded with their products.</summary>
    public void Cancel()
    {
        // Check first, then change (like Place): a failed call leaves the order and every product untouched. An order
        // always has lines, so none means "loaded without them" – cancelling it would give no stock back.
        if (_lines.Count == 0 || _lines.Any(l => l.Product is null))
            throw new InvalidOperationException("Load the order lines with their products before cancelling.");

        MoveTo(OrderStatus.Cancelled, from: OrderStatus.Placed, "Only an order that has not been shipped can be cancelled.");

        foreach (var line in _lines)
            line.Product.IncreaseStock(line.Quantity.Value);
    }

    /// <summary>
    /// Removes the link to the customer and their address, keeping the order for the shop's bookkeeping.
    /// Only for finished orders: an open order still needs the address to be delivered.
    /// </summary>
    public void Anonymise()
    {
        if (IsOpen)
            throw new DomainException(DomainErrorCodes.OrderStillOpen, "An order that is not delivered or cancelled yet cannot be anonymised.");

        Customer = null;
        CustomerId = null;
        DeliveryAddress = DeliveryAddress.Anonymised();
    }

    private void MoveTo(OrderStatus to, OrderStatus from, string message)
    {
        if (Status != from)
            throw new DomainException(DomainErrorCodes.OrderInvalidTransition, message);

        Status = to;
    }
}
