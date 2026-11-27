using System.Security.Cryptography;
using Claims.Application.Authentication;
using Microsoft.AspNetCore.Identity;

namespace Claims.Infrastructure;

public sealed class PasswordSecurity(IPasswordHasher<AppUser> hasher) : IPasswordSecurity
{
    private static readonly AppUser DummyUser = new();
    private static readonly string DummyHash = new PasswordHasher<AppUser>().HashPassword(DummyUser, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
    public bool Verify(IdentityAccount? account, string password)
    {
        var identity = account is null ? DummyUser : new AppUser { Id = account.Id };
        return hasher.VerifyHashedPassword(identity, account?.PasswordHash ?? DummyHash, password) != PasswordVerificationResult.Failed && account is not null;
    }
    public string Hash(IdentityAccount account, string password) => hasher.HashPassword(new AppUser { Id = account.Id }, password);
}
