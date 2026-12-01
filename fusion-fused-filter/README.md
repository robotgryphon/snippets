# One combined filter across two Fusion subgraphs

`featureThings` is a root field of the ThingFeature subgraph that takes a single `where` mixing
fields of both subgraphs. Neither subgraph stores the other's data, and they do not call each other.
Built and run against HotChocolate / Fusion / Nitro CLI 16.7.8 on .NET 10.

```graphql
{
  featureThings(
    where: { name: { startsWith: "A" }, featureLevel: { gte: 2 } }   # name: Things, featureLevel: ThingFeature
    order: [{ price: DESC }]
    first: 10
  ) {
    nodes { id name price featureLevel }
    totalCount
    pageInfo { hasNextPage endCursor }
  }
}
```

`and` / `or` may mix both sides at any depth, for example
`where: { or: [{ name: { eq: "Bellows" } }, { featureLevel: { eq: 1 } }] }`.

| Project | Role |
| --- | --- |
| `Things` (5001) | Owns `Thing` (`name`, `category`, `price`), `things`, `ThingFilterInput`, `ThingSortInput`. Resolves the content of `FeatureThingsConnection`. |
| `ThingFeature` (5002) | Owns the feature data (`Thing.featureLevel`, `Thing.featureEnabled`), `featureThings`, `FeatureThingFilterInput`, `FeatureThingSortInput`. |
| `Things.Contracts` | Referenced by both: the Thing fields offered for filtering (`IThingFilterFields`) and the token format (`ThingsArguments`). |
| `Gateway` (5000) | Unmodified Fusion gateway. |

## How it works

1. ThingFeature receives the whole filter. `FilterSplitter` evaluates every part that only uses
   ThingFeature's fields and replaces it with `id: { in: [...] }`, which leaves a filter that Things
   understands:

   ```
   { name: { startsWith: "A" }, featureLevel: { gte: 2 } }
   { name: { startsWith: "A" }, and: [{ id: { in: [1, 3, 5] } }] }
   ```

   That filter, `order` and the paging arguments are packed into a token, and the field returns
   `FeatureThingsConnection { token }`. The token is `@inaccessible`.
2. The gateway resolves the rest of the connection in Things through the internal lookup
   `featureThingsByToken`. `FieldReplay` runs the filtering, sorting and cursor paging of `things`
   with the arguments from the token, using what `[UseFiltering]`, `[UseSorting]` and `[UsePaging]`
   attached to that field.
3. Feature fields of the returned things come from ThingFeature's `thingById` lookup as usual.

Send the header `Fusion-Operation-Plan: 1` to the gateway to see the three steps.

## Why it is built this way

- Fusion merges same-named input types by intersection, so the two subgraphs cannot each add fields
  to one filter type. The combined type has its own name and is declared by ThingFeature alone;
  Things' fields get into it through `IThingFilterFields`, which `Thing` also implements.
- A root field is executed by one subgraph, and the only way data reaches another subgraph is
  through what that field returns. That is why the request travels inside the connection object.
- Every argument of a lookup is treated as a key field, so the lookup in Things cannot take
  `where` or `first`. The token is the key instead.
- `@require` on a `Query` field composes but cannot be planned ("No possible plan was found").

## Where to look

| File | What it does |
| --- | --- |
| `ThingFeature/FeatureThingFilter.cs` | The combined filter shape and its input types. |
| `ThingFeature/ThingQueries.cs` | `featureThings`: evaluates its own conditions, builds the token. |
| `ThingFeature/FilterSplitter.cs` | Rewrites the filter, keeping `and` / `or` intact. |
| `Things/ThingQueries.cs` | `things` and the internal lookup. |
| `Things/FieldReplay.cs` | Replays the `things` pipeline from a token. |
| `Things/FeatureThingsConnection.cs` | `nodes`, `edges`, `pageInfo`, `totalCount`. |

## Run

```bash
dotnet tool install -g ChilliCream.Nitro.CommandLine   # once
./compose.sh                                            # export schemas, compose Gateway/gateway.far

dotnet run --project Things         # http://localhost:5001/graphql
dotnet run --project ThingFeature   # http://localhost:5002/graphql
dotnet run --project Gateway        # http://localhost:5000/graphql

python3 smoke-test.py               # 36 checks against the running gateway
```

## Limits

- `featureThings` returns a connection. A bare `[Thing!]!` is not possible this way, because the
  subgraph that resolves the root field would have to produce the final list itself.
- The ids matched by ThingFeature travel through the gateway inside the token on every request,
  including each page. A set of 50,000 ids made a 68 KB token and the query took about 150 ms
  locally with in-memory data. Without a condition on a feature field the set is every thing
  ThingFeature knows.
- Sorting works on Things' fields only, since Things does the sorting.
- `FieldReplay` and `featureThings` rely on HotChocolate.Data internals (`FilterFeature`,
  `SortingFeature`, the skip keys of the queryable providers, `IMiddlewareContext.ReplaceArguments`,
  `ApplyCursorPaginationAsync`). Run `smoke-test.py` after a HotChocolate upgrade.
- The lookup does not run authorization or other middleware declared on `things`; put the same
  attributes on it.
- The key is assumed to be an `Int` named `id` (`FilterSplitter.IdIn`).
