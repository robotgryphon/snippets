using System.Linq.Expressions;
using HotChocolate.CostAnalysis.Types;
using HotChocolate.Data.Filters;
using HotChocolate.Data.Filters.Expressions;
using HotChocolate.Data.Sorting.Expressions;
using HotChocolate.Language;
using HotChocolate.Resolvers;
using Things.Contracts;

namespace ThingFeature;

[QueryType]
public static partial class ThingQueries
{
    [Lookup, Internal]
    public static Thing? GetThingById(int id)
        => FeatureRepository.All.FirstOrDefault(t => t.Id == id);

    // One field, one filter. Conditions on this subgraph's fields are evaluated here; the rest
    // of the request (conditions on Things' fields, order, paging) travels to Things inside the
    // connection's token, and Things resolves nodes / edges / pageInfo / totalCount from it.
    // The @listSize numbers are the page sizes of Things' `things` field.
    [UseFiltering<FeatureThingFilterType>]
    [UseSorting<FeatureThingSortType>]
    [ListSize(
        AssumedSize = 50,
        SlicingArguments = ["first", "last"],
        SlicingArgumentDefaultValue = 10,
        SizedFields = ["edges", "nodes"],
        RequireOneSlicingArgument = false)]
    public static async Task<FeatureThingsConnection> GetFeatureThingsAsync(
        int? first,
        string? after,
        int? last,
        string? before,
        IResolverContext context)
    {
        // Nothing is filtered or sorted on this field's result; the arguments are only read.
        context.SetLocalState(QueryableFilterProvider.SkipFilteringKey, true);
        context.SetLocalState(QueryableSortProvider.SkipSortingKey, true);

        var field = context.Selection.Field;
        var filter = field.Features.Get<FilterFeature>()!;
        var filterType = (FilterInputType)field.Arguments[filter.ArgumentName].Type.NamedType();

        // Runs a filter that only uses this subgraph's fields and returns the matching thing ids.
        ValueTask<int[]> EvaluateAsync(ObjectValueNode own)
        {
            var rows = FeatureRepository.All.AsQueryable().Select(t => new FeatureThingFilter
            {
                Id = t.Id,
                FeatureLevel = t.FeatureLevel,
                FeatureEnabled = t.FeatureEnabled
            });

            var visited = filter.ArgumentVisitor(own, filterType, rows is EnumerableQuery);

            if (visited.Errors.Count > 0)
            {
                throw new GraphQLException(visited.Errors);
            }

            if (visited.TryCreateLambda(out Expression<Func<FeatureThingFilter, bool>>? predicate))
            {
                rows = rows.Where(predicate);
            }

            // With EF Core: await rows.Select(r => r.Id).ToArrayAsync(context.RequestAborted)
            return ValueTask.FromResult(rows.Select(r => r.Id).Order().ToArray());
        }

        var where = await new FilterSplitter(filterType, EvaluateAsync)
            .RewriteAsync(context.ArgumentLiteral<IValueNode>(filter.ArgumentName));

        // Every other argument is passed on unchanged.
        var arguments = field.Arguments
            .Where(a => a.Name != filter.ArgumentName)
            .Select(a => new ObjectFieldNode(a.Name, context.ArgumentLiteral<IValueNode>(a.Name)))
            .Prepend(new ObjectFieldNode(filter.ArgumentName, where));

        return new FeatureThingsConnection(ThingsArguments.Pack(new ObjectValueNode(arguments.ToArray())));
    }
}
