using HotChocolate.Resolvers;
using Things.Contracts;

namespace Things;

[QueryType]
public static partial class ThingQueries
{
    [Lookup]
    public static Thing? GetThingById(int id)
        => ThingRepository.All.FirstOrDefault(t => t.Id == id);

    [UsePaging]
    [UseFiltering]
    [UseSorting]
    public static IQueryable<Thing> GetThings()
        => ThingRepository.All.AsQueryable();

    // Gateway-only entry point for the connection that ThingFeature's `featureThings` returns.
    // The token is that connection's key and holds the arguments to run `things` with, so this
    // resolves the same page `things` would, without the arguments being part of this field.
    [Lookup, Internal]
    public static async Task<FeatureThingsConnection?> GetFeatureThingsByToken(
        string token,
        IResolverContext context)
    {
        var page = await context.ReplayAsync("things", GetThings(), ThingsArguments.Unpack(token));
        return new FeatureThingsConnection(token, page);
    }
}
