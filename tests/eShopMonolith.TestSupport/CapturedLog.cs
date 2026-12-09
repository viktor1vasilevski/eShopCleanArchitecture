using Microsoft.Extensions.Logging;

namespace eShopMonolith.TestSupport;

/// <summary>One log entry as the app wrote it.</summary>
public sealed record CapturedLog(string Category, LogLevel Level, string Message, Exception? Exception);
