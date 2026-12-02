using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sample.App;
using Sample.Auditing;

using var connection = new SqliteConnection("DataSource=:memory:");
connection.Open();

var options = new DbContextOptionsBuilder<AppDbContext>()
    .UseSqlite(connection)
    .UseAppDbContextModules() // <- the single generated extension
    .Options;

await using (var db = new AppDbContext(options))
{
    await db.Database.EnsureCreatedAsync();
    db.Customers.Add(new Customer { Name = "Ada" });
    await db.SaveChangesAsync();
}

await using (var db = new AppDbContext(options))
{
    foreach (var entry in await db.Set<AuditEntry>().ToListAsync())
        Console.WriteLine($"audit: {entry.State} {entry.EntityType}");

    var audited = db.Model.FindEntityType(typeof(Customer))?.FindAnnotation(AuditedAnnotationConvention.Annotation)?.Value;
    Console.WriteLine($"Customer annotated by module convention: {audited ?? false}");
}
