using Claims.Application.Contracts;

namespace Claims.Application.Abstractions;

public sealed record CreatedClaimant(Guid Id, string Username, string TemporaryPassword);
public interface IClaimantProvisioner
{
    // Returns null on a duplicate username; no password is stored in plaintext.
    Task<CreatedClaimant?> Create(CurrentUser officer, string username, string name, CancellationToken ct);
}
