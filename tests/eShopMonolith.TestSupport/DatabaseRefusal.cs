using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;

namespace eShopMonolith.TestSupport;

/// <summary>
/// The database refuses every connection of one request, with the SQL error number in <see cref="Header"/>. A header, because
/// <see cref="DatabaseFaults"/> alone cannot reach a request that comes over the network.
/// </summary>
public sealed class DatabaseRefusal(DatabaseFaults faults) : IStartupFilter
{
    public const string Header = "X-Test-Database-Error";

    /// <summary>Azure: the free amount of the month is used up.</summary>
    public const int FreeAmountUsedUp = 42119;

    /// <summary>"Login failed": an error that is not retried and has nothing to do with the free amount.</summary>
    public const int LoginFailed = 18456;

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (HttpContext context, RequestDelegate rest) =>
        {
            if (int.TryParse(context.Request.Headers[Header], out var number))
                faults.RefuseConnections(number);
            await rest(context);
        });
        next(app);
    };

    /// <summary>SqlClient has no public way to make its exception.</summary>
    public static SqlException Error(int number)
    {
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        var constructor = typeof(SqlError).GetConstructors(Hidden).MinBy(c => c.GetParameters().Length)!;
        var error = constructor.Invoke([.. constructor.GetParameters().Select(p => p.Name switch
        {
            "infoNumber" => number,
            "errorState" => (byte)1,
            "errorClass" => (byte)20,
            "errorMessage" => $"Test: secret internals of SQL error {number}.",
            _ when p.HasDefaultValue => p.DefaultValue,
            _ when p.ParameterType == typeof(string) => "",
            _ => Activator.CreateInstance(p.ParameterType),
        })]);

        var errors = (SqlErrorCollection)Activator.CreateInstance(typeof(SqlErrorCollection), nonPublic: true)!;
        typeof(SqlErrorCollection).GetMethod("Add", Hidden)!.Invoke(errors, [error]);
        return (SqlException)typeof(SqlException)
            .GetMethod("CreateException", Hidden, [typeof(SqlErrorCollection), typeof(string)])!
            .Invoke(null, [errors, "17.0"])!;
    }
}
