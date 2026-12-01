# Fused filter across two Fusion subgraphs

Combines a filter evaluated by one subgraph with a filter evaluated by another in a single
gateway query, without the subgraphs sharing data or calling each other.
Built and run against HotChocolate / Fusion / Nitro CLI 16.7.8 on .NET 10.

| Subgraph | Owns |
| --- | --- |
| `Things` (5001) | `Thing` (`name`, `category`, `price`), `Query.things`, `ThingFilterInput`, `ThingSortInput` |
| `ThingFeature` (5002) | the feature data per thing (`Thing.featureLevel`, `Thing.featureEnabled`), `Query.featureThings`, `FeatureThingFilterInput` |

```graphql
{
  featureThings(where: { level: { gte: 2 }, enabled: { eq: true } }) {   # evaluated by ThingFeature
    things(where: { name: { startsWith: "A" } }, order: [{ price: DESC }], first: 10) {   # evaluated by Things
      nodes { id name price featureLevel }
    }
  }
}
```

## How it works

1. `ThingFeature` resolves `featureThings(where:)` to the ids that match and returns them as
   `FeatureThings { key, thingIds }`. Both fields are `@inaccessible`, so clients never see them.
2. `Things` defines `FeatureThings.things` with a `thingIds` argument marked
   `@require(field: "thingIds")`. The gateway enters `Things` through the internal lookup
   `featureThingsByKey`, fills `thingIds` from step 1, and `Things` applies the same
   `ThingFilterInput`, sorting and paging that `Query.things` uses.
3. `Thing` fields owned by `ThingFeature` are fetched through its `thingById` lookup as usual.

Send the header `Fusion-Operation-Plan: 1` to the gateway to see these three steps.

## Why not one `ThingFilterInput` with fields from both subgraphs

- Fusion merges same-named input types by intersection. If both subgraphs define
  `ThingFilterInput`, composition succeeds and the gateway keeps only the fields they both
  define, so `name`, `featureLevel` and the rest disappear from the public schema.
  That is why `ThingFeature` names its filter `FeatureThingFilterInput`.
- A field is executed by one subgraph, which receives its arguments as they are. The gateway
  does not split a `where` between subgraphs.
- `@require` on a `Query` field composes but cannot be planned ("No possible plan was found"),
  which is why the requirement sits on the `FeatureThings` type instead.

## Run

```bash
dotnet tool install -g ChilliCream.Nitro.CommandLine   # once
./compose.sh                                            # export schemas, compose Gateway/gateway.far

dotnet run --project Things         # http://localhost:5001/graphql
dotnet run --project ThingFeature   # http://localhost:5002/graphql
dotnet run --project Gateway        # http://localhost:5000/graphql
```

## Limits

- The matching ids travel through the gateway as a variable, so this suits bounded sets.
- `Things` can sort and page only by its own fields, not by feature fields.
- If one subgraph can read both data sets (shared database or a replicated copy), let that
  subgraph own a single filter type instead and skip the hand-off.
