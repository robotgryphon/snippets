using Microsoft.EntityFrameworkCore;
using ModularContext;

namespace Sample.App;

/// <summary>
/// The consumer's context: no OnModelCreating, no module DbSets, no registry calls.
/// </summary>
[UseDbModules]
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
}

public sealed class Customer
{
    public int Id { get; set; }
    public required string Name { get; set; }
}
