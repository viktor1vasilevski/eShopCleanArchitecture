using Microsoft.Data.SqlClient;

namespace eShopMonolith.Infrastructure.Context;

/// <summary>The database in Azure is free up to a monthly amount; past it, Azure pauses it until the 1st of the next month.</summary>
public static class FreeDatabase
{
    // The number, not the text of the message: Microsoft may reword the text.
    private const int MonthlyAmountUsedUp = 42119;

    /// <summary>Also when EF Core or a use case wrapped the error in another one.</summary>
    public static bool IsUsedUp(Exception? exception) => exception switch
    {
        null => false,
        SqlException { Number: MonthlyAmountUsedUp } => true,
        AggregateException several => several.InnerExceptions.Any(IsUsedUp),
        _ => IsUsedUp(exception.InnerException),
    };
}
