using HotChocolate.Data.Filters;
using HotChocolate.Data.Sorting;
using Things.Contracts;

namespace ThingFeature;

// The shape of featureThings(where:). Id and the feature properties are evaluated in this
// subgraph. The IThingFilterFields members are never populated here: they only put Things'
// fields into the input type, and conditions on them are evaluated by Things.
public sealed class FeatureThingFilter : IThingFilterFields
{
    public int Id { get; init; }

    public int FeatureLevel { get; init; }

    public bool FeatureEnabled { get; init; }

    public string Name { get; init; } = "";

    public string Category { get; init; } = "";

    public decimal Price { get; init; }
}

public sealed class FeatureThingFilterType : FilterInputType<FeatureThingFilter>
{
    // Its own name on purpose. Fusion merges same-named input types by intersection, so a second
    // "ThingFilterInput" here would strip the fields Things does not also define from both.
    protected override void Configure(IFilterInputTypeDescriptor<FeatureThingFilter> descriptor)
        => descriptor.Name("FeatureThingFilterInput");
}

public sealed class FeatureThingSortType : SortInputType<FeatureThingFilter>
{
    protected override void Configure(ISortInputTypeDescriptor<FeatureThingFilter> descriptor)
    {
        // Things does the sorting, so only fields it has can be sorted on.
        descriptor.Name("FeatureThingSortInput");
        descriptor.Ignore(t => t.FeatureLevel);
        descriptor.Ignore(t => t.FeatureEnabled);
    }
}
