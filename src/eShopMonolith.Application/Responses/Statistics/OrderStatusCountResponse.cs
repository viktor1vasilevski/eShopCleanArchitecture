using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Responses.Statistics;

public sealed record OrderStatusCountResponse(OrderStatus Status, int Count);
