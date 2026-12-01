using Things.Contracts;

namespace Things;

public sealed class Thing : IThingFilterFields
{
    public int Id { get; init; }

    public required string Name { get; init; }

    public required string Category { get; init; }

    public decimal Price { get; init; }
}

public static class ThingRepository
{
    public static readonly List<Thing> All =
    [
        new() { Id = 1, Name = "Anvil", Category = "Tools", Price = 120m },
        new() { Id = 2, Name = "Abacus", Category = "Office", Price = 15m },
        new() { Id = 3, Name = "Bellows", Category = "Tools", Price = 45m },
        new() { Id = 4, Name = "Compass", Category = "Office", Price = 9m },
        new() { Id = 5, Name = "Awl", Category = "Tools", Price = 7m },
    ];
}
