using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Responses.Account;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>Hands out a new token per call, like Identity; a user not in <see cref="Users"/> is "gone".</summary>
internal sealed class FakeAccountEmailContent : IAccountEmailContent
{
    public Dictionary<string, (string Email, string DisplayName)> Users { get; } = [];

    public List<string> IssuedTokens { get; } = [];

    public Task<AccountEmailDetails?> GetAsync(AccountEmailKind kind, string userId, CancellationToken cancellationToken = default)
    {
        if (!Users.TryGetValue(userId, out var user))
            return Task.FromResult<AccountEmailDetails?>(null);

        var token = $"token-{IssuedTokens.Count + 1}";
        IssuedTokens.Add(token);
        var validFor = kind == AccountEmailKind.ResetPassword ? TimeSpan.FromHours(1) : TimeSpan.FromDays(3);
        return Task.FromResult<AccountEmailDetails?>(new AccountEmailDetails(user.Email, user.DisplayName, token, validFor));
    }
}
