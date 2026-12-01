namespace Things;

public sealed class Thing
{
    public int Id { get; init; }

    public required string Name { get; init; }
}

public static class ThingRepository
{
    public static readonly List<Thing> All =
    [
        new() { Id = 1, Name = "Anvil" },
        new() { Id = 2, Name = "Abacus" },
        new() { Id = 3, Name = "Bellows" },
        new() { Id = 4, Name = "Compass" },
        new() { Id = 5, Name = "Awl" },
    ];
}
