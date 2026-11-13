using eShopMonolith.Application.Interfaces;

namespace eShopMonolith.Application.Tests.Fakes;

internal sealed class FakeAccountLinks : IAccountLinks
{
    public Uri ConfirmEmail(string userId, string token) => new($"https://shop.test/confirm?userId={userId}&token={token}");

    public Uri ResetPassword(string userId, string token) => new($"https://shop.test/reset?userId={userId}&token={token}");
}
