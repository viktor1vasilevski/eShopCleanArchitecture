namespace eShopMonolith.Infrastructure.Messaging;

/// <summary>Thrown when Azure Communication Services refuses an e-mail. Carries no address.</summary>
internal sealed class EmailSendException(string message) : Exception(message);
