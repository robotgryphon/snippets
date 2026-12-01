using System.Linq.Expressions;
using HotChocolate.CostAnalysis.Types;
using HotChocolate.Data.Filters;
using HotChocolate.Data.Filters.Expressions;
using HotChocolate.Data.Sorting;
using HotChocolate.Data.Sorting.Expressions;
using HotChocolate.Language;
using HotChocolate.Resolvers;
using HotChocolate.Types;
using HotChocolate.Types.Pagination;

namespace Things;

internal static class FieldReplay
{
    // Applies the filtering, sorting and paging of a [UsePaging, UseFiltering, UseSorting] query
    // field to `source`, with the argument values taken from `arguments` instead of the request.
    // It uses what HotChocolate attached to that field, so the result is the page the field
    // itself would return for those arguments.
    public static async ValueTask<Connection<T>> ReplayAsync<T>(
        this IResolverContext context,
        string queryField,
        IQueryable<T> source,
        ObjectValueNode arguments)
    {
        var field = context.Schema.QueryType.Fields[queryField];
        var inMemory = source is EnumerableQuery;

        IValueNode Literal(string name)
            => arguments.Fields.FirstOrDefault(f => f.Name.Value == name)?.Value ?? NullValueNode.Default;

        // Coerce every value the way the field would, so whatever it would reject fails here
        // with the same error (for example a filter field this subgraph does not have).
        var parser = context.Service<InputParser>();

        foreach (var argument in field.Arguments)
        {
            parser.ParseLiteral(Literal(argument.Name), argument);
        }

        // [UseFiltering] leaves the visitor that turns a `where` literal into an expression
        // on the field as a FilterFeature; [UseSorting] does the same with a SortingFeature.
        if (field.Features.Get<FilterFeature>() is { } filter
            && Literal(filter.ArgumentName) is ObjectValueNode where)
        {
            var type = (IFilterInputType)field.Arguments[filter.ArgumentName].Type.NamedType();
            var visited = filter.ArgumentVisitor(where, type, inMemory);
            ThrowOnErrors(visited.Errors);

            if (visited.TryCreateLambda(out Expression<Func<T, bool>>? predicate))
            {
                source = source.Where(predicate);
            }
        }

        if (field.Features.Get<SortingFeature>() is { } sorting
            && Literal(sorting.ArgumentName) is { Kind: not SyntaxKind.NullValue } order)
        {
            var type = (ISortInputType)field.Arguments[sorting.ArgumentName].Type.NamedType();
            var visited = sorting.ArgumentVisitor(order as ListValueNode ?? new ListValueNode(order), type, inMemory);
            ThrowOnErrors(visited.Errors);
            source = visited.Sort(source);
        }

        // HotChocolate's cursor paging reads first/after/last/before from the resolver context,
        // so the context carries the replayed field's arguments for the duration of the call.
        var middlewareContext = (IMiddlewareContext)context;
        var original = middlewareContext.ReplaceArguments(field.Arguments.ToDictionary(
            a => a.Name,
            a => new ArgumentValue(a, Literal(a.Name).GetValueKind(), false, false, null, Literal(a.Name))));

        try
        {
            // [UsePaging] publishes its page sizes as @listSize(assumedSize: max, slicingArgumentDefaultValue: default).
            var limits = field.Directives.FirstOrDefault<ListSizeDirective>()?.ToValue<ListSizeDirective>();
            var requested = context.ArgumentValue<int?>("first") ?? context.ArgumentValue<int?>("last");

            if (requested < 0 || requested > limits?.AssumedSize)
            {
                throw new GraphQLException(ErrorBuilder.New()
                    .SetMessage("The maximum allowed items per page were exceeded.")
                    .SetCode("HC0051")
                    .SetExtension("requestedItems", requested)
                    .SetExtension("maxAllowedItems", limits?.AssumedSize)
                    .Build());
            }

            return await source.ApplyCursorPaginationAsync(context, limits?.SlicingArgumentDefaultValue);
        }
        finally
        {
            middlewareContext.ReplaceArguments(original);
        }
    }

    private static void ThrowOnErrors(IList<IError> errors)
    {
        if (errors.Count > 0)
        {
            throw new GraphQLException(errors);
        }
    }
}
