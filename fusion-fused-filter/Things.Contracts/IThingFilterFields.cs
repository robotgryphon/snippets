namespace Things.Contracts;

// The Thing fields another subgraph may accept in a filter or a sort and pass on to Things.
// Thing implements this interface, so every member exists on ThingFilterInput and ThingSortInput
// with the same name and type.
public interface IThingFilterFields
{
    string Name { get; }

    string Category { get; }

    decimal Price { get; }
}
