namespace eShopMonolith.Application.Messaging;

/// <summary>An e-mail to send. <see cref="ToString"/> leaves the address out.</summary>
public sealed record EmailMessage(string To, string Subject, string Body)
{
    public override string ToString() => Subject;
}
