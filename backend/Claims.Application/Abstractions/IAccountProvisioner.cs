using Claims.Application.Contracts;

namespace Claims.Application.Abstractions;

public sealed record CreatedClaimant(Guid Id, string Username, string TemporaryPassword);
public interface IAccountProvisioner
{
    // Returns null on a duplicate username; no password is stored in plaintext.
    Task<CreatedClaimant?> Create(CurrentUser officer, string username, string name, CancellationToken ct);
    Task<CreatedClaimant?> CreateOfficer(CurrentUser admin, string username, CancellationToken ct);
}
