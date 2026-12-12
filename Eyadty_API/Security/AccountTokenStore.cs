using Eyadty_API.Data;
using Microsoft.EntityFrameworkCore;

namespace Eyadty_API.Security;

internal sealed record AccountTokenState(bool IsActive, bool EmailConfirmed, int TokenVersion);

internal interface IAccountTokenStore
{
    Task<AccountTokenState?> FindAsync(string userId, CancellationToken cancellationToken);
}

internal sealed class AccountTokenStore(ApplicationDbContext database) : IAccountTokenStore
{
    public Task<AccountTokenState?> FindAsync(string userId, CancellationToken cancellationToken) =>
        database.Users.AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => new AccountTokenState(user.IsActive, user.EmailConfirmed, user.TokenVersion))
            .SingleOrDefaultAsync(cancellationToken);
}
