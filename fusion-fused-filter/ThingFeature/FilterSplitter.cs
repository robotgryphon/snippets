using HotChocolate.Data.Filters;
using HotChocolate.Language;
using Things.Contracts;

namespace ThingFeature;

// Turns a FeatureThingFilterInput value into a ThingFilterInput value. Every part that only
// uses fields this subgraph owns is evaluated here and replaced by `id: { in: [...] }`;
// conditions on Things' fields are kept as they are, and `and` / `or` keep their structure.
//
//   { name: { startsWith: "A" }, featureLevel: { gte: 2 } }
//     becomes  { name: { startsWith: "A" }, and: [{ id: { in: [1, 3, 5] } }] }
//
//   { or: [{ name: { eq: "Bellows" } }, { featureLevel: { eq: 1 } }] }
//     becomes  { and: [{ id: { in: [1, 2, 3, 5] } }], or: [{ name: { eq: "Bellows" } }, { id: { in: [2] } }] }
internal sealed class FilterSplitter(FilterInputType type, Func<ObjectValueNode, ValueTask<int[]>> evaluate)
{
    public ValueTask<ObjectValueNode> RewriteAsync(IValueNode? where)
        => SplitAsync(where as ObjectValueNode ?? new ObjectValueNode(), isRoot: true);

    private async ValueTask<ObjectValueNode> SplitAsync(ObjectValueNode node, bool isRoot = false)
    {
        var own = new List<ObjectFieldNode>();
        var ownAnd = new List<IValueNode>();
        var things = new List<ObjectFieldNode>();
        var and = new List<IValueNode>();
        var or = new List<IValueNode>();

        foreach (var field in node.Fields)
        {
            switch (type.Fields[field.Name.Value])
            {
                case IAndField:
                    foreach (var item in Items(field.Value))
                    {
                        if (IsOwn(item))
                        {
                            ownAnd.Add(item);
                        }
                        else
                        {
                            and.Add(await SplitAsync(item));
                        }
                    }
                    break;

                case IOrField when Items(field.Value).All(IsOwn):
                    own.Add(field);
                    break;

                case IOrField:
                    foreach (var item in Items(field.Value))
                    {
                        or.Add(IsOwn(item) ? IdIn(await evaluate(item)) : await SplitAsync(item));
                    }
                    break;

                case var definition when IsThingsField(definition):
                    things.Add(field);
                    break;

                default:
                    own.Add(field);
                    break;
            }
        }

        if (ownAnd.Count > 0)
        {
            own.Add(new ObjectFieldNode("and", new ListValueNode(ownAnd)));
        }

        // The root always gets an id set, even without a condition of our own: featureThings
        // must never return a thing this subgraph has no record for.
        if (own.Count > 0 || isRoot)
        {
            and.Insert(0, IdIn(await evaluate(new ObjectValueNode(own))));
        }

        if (and.Count > 0)
        {
            things.Add(new ObjectFieldNode("and", new ListValueNode(and)));
        }

        if (or.Count > 0)
        {
            things.Add(new ObjectFieldNode("or", new ListValueNode(or)));
        }

        return new ObjectValueNode(things);
    }

    private bool IsOwn(ObjectValueNode node)
        => node.Fields.All(field => type.Fields[field.Name.Value] switch
        {
            IAndField or IOrField => Items(field.Value).All(IsOwn),
            var definition => !IsThingsField(definition)
        });

    private static bool IsThingsField(InputField field)
        => field is FilterField { Member: { } member }
            && typeof(IThingFilterFields).GetProperty(member.Name) is not null;

    private static IEnumerable<ObjectValueNode> Items(IValueNode value)
        => value switch
        {
            ListValueNode list => list.Items.OfType<ObjectValueNode>(),
            ObjectValueNode single => [single],
            _ => []
        };

    private static ObjectValueNode IdIn(int[] ids)
        => new(new ObjectFieldNode("id", new ObjectValueNode(
            new ObjectFieldNode("in", new ListValueNode(Array.ConvertAll(ids, IValueNode (id) => new IntValueNode(id)))))));
}
