using Claims.Application.Authentication;
using Claims.Application.Contracts;

namespace Claims.Tests;

public sealed class AuthenticationHandlerTests
{
    private static IdentityAccount Account() => new(Guid.NewGuid(), Guid.NewGuid(), "Claimant", "hash", true, 3);

    [Fact]
    public async Task UnknownUserStillPerformsPasswordVerification()
    {
        var store = new FakeIdentityStore(); var passwords = new FakePasswords();
        var result = await new LoginHandler(store, passwords, new FakeTokenIssuer()).Handle(new(new("my", "missing", "password")), default);
        Assert.Equal(OutcomeCode.Unauthorized, result.Code);
        Assert.True(passwords.Verified);
    }

    [Fact]
    public async Task ConcurrentPasswordChangeReturnsConflict()
    {
        var account = Account(); var store = new FakeIdentityStore { Account = account, UpdateSucceeds = false };
        var result = await new ChangePasswordHandler(store, new FakePasswords()).Handle(new(new(account.Id, account.TenantId, account.Role), new("old-password", "new-password-long")), default);
        Assert.Equal(OutcomeCode.Conflict, result.Code);
    }

    [Fact]
    public async Task ShortPasswordIsRejectedBeforeReadingAccount()
    {
        var store = new FakeIdentityStore();
        var result = await new ChangePasswordHandler(store, new FakePasswords()).Handle(new(new(Guid.NewGuid(), Guid.NewGuid(), "Claimant"), new("old-password", "short")), default);
        Assert.Equal(OutcomeCode.Invalid, result.Code);
        Assert.False(store.Read);
    }

    private sealed class FakeIdentityStore : IIdentityStore
    {
        public IdentityAccount? Account { get; init; }
        public bool UpdateSucceeds { get; init; }
        public bool Read { get; private set; }
        public Task<IdentityAccount?> FindByLogin(string country, string normalizedUsername, CancellationToken ct) { Read = true; return Task.FromResult(Account); }
        public Task<IdentityAccount?> FindActive(Guid userId, Guid tenantId, CancellationToken ct) { Read = true; return Task.FromResult(Account); }
        public Task<bool> ChangePassword(IdentityAccount account, string newHash, CancellationToken ct) => Task.FromResult(UpdateSucceeds);
    }
    private sealed class FakePasswords : IPasswordSecurity
    {
        public bool Verified { get; private set; }
        public bool Verify(IdentityAccount? account, string password) { Verified = true; return account is not null; }
        public string Hash(IdentityAccount account, string password) => "new-hash";
    }
    private sealed class FakeTokenIssuer : ITokenIssuer { public IssuedToken Issue(IdentityAccount account) => new("token", DateTime.UtcNow, account.MustChangePassword); }
}
