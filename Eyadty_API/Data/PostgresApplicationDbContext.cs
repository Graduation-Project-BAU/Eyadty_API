using Microsoft.EntityFrameworkCore;

namespace Eyadty_API.Data;

// A separate context type keeps PostgreSQL migrations independent of the existing SQL Server history.
public sealed class PostgresApplicationDbContext(DbContextOptions<PostgresApplicationDbContext> options)
    : ApplicationDbContext(options);
