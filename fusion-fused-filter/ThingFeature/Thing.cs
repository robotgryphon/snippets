namespace ThingFeature;

// Entity stub: ThingFeature knows a Thing only by its key, plus the fields it contributes.
public sealed class Thing
{
    public int Id { get; init; }

    public int FeatureLevel { get; init; }

    public bool FeatureEnabled { get; init; }
}

public static class FeatureRepository
{
    // Thing 4 has no feature record.
    public static readonly List<Thing> All =
    [
        new() { Id = 1, FeatureLevel = 3, FeatureEnabled = true },
        new() { Id = 2, FeatureLevel = 1, FeatureEnabled = true },
        new() { Id = 3, FeatureLevel = 2, FeatureEnabled = false },
        new() { Id = 5, FeatureLevel = 5, FeatureEnabled = true },
    ];
}
