namespace eShopMonolith.Application.Responses.Statistics;

/// <summary>Orders placed that day, cancelled ones left out: they brought no money.</summary>
public sealed record DailySalesResponse(DateOnly Date, int OrderCount, decimal Revenue);
