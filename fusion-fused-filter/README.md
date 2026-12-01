# One query across two Fusion subgraphs

Two subgraphs behind an unmodified HotChocolate Fusion gateway. Each has only its own data and a
plain HotChocolate API; the gateway joins them. Built and run against HotChocolate / Fusion /
Nitro CLI 16.7.8 on .NET 10.

| Subgraph | Owns |
| --- | --- |
| `Things` (5001) | `Thing.id`, `Thing.name`, `things(where:)`, `ThingFilterInput` |
| `ThingFeature` (5002) | `Thing.featureLevel` and `Thing.featureEnabled`, for the things it has a record for |

## Things, with their feature fields

```graphql
{
  things(where: { name: { contains: "a" } }) {
    id
    name
    featureLevel      # from ThingFeature
  }
}
```

```json
{ "things": [
  { "id": 2, "name": "Abacus", "featureLevel": 1 },
  { "id": 4, "name": "Compass", "featureLevel": null }
] }
```

The gateway runs `things` in Things, then looks each id up in ThingFeature (`thingById`) for the
feature fields. Every thing the filter matches is returned. One without a feature record has
`null` in those fields, which is why they are nullable.

## Only the things that have a feature record

```graphql
{
  featureThings(where: { name: { contains: "a" } }) {
    nodes { id name featureLevel }
  }
}
```

```json
{ "featureThings": { "nodes": [
  { "id": 2, "name": "Abacus", "featureLevel": 1 }
] } }
```

1. Things runs the same filter as `things` and returns the matching ids as
   `FeatureThings { key, ids }`. Both fields are `@inaccessible`.
2. ThingFeature resolves `FeatureThings.nodes`. Its `ids` argument is marked
   `@require(field: "ids")`, so the gateway fills it from step 1 and hides it from clients.
   ThingFeature returns the things it has a record for, in the order Things matched them.
3. Fields of those things that Things owns (`name`) come from its `thingById` lookup.

Send the header `Fusion-Operation-Plan: 1` to the gateway to see the three steps.

## Why `featureThings` has a `nodes` level

- The gateway joins fields onto the items a subgraph returned; it never removes items. An
  intersection therefore has to be returned by a subgraph that was given the ids.
- `@require` is how the gateway gives one subgraph data from another, and the planner cannot
  satisfy it on a root field ("No possible plan was found"). It can on a field of an object
  another subgraph returned, so the list sits one level below `featureThings`.

## Run

```bash
dotnet tool install -g ChilliCream.Nitro.CommandLine   # once
./compose.sh                                            # export schemas, compose Gateway/gateway.far

dotnet run --project Things         # http://localhost:5001/graphql
dotnet run --project ThingFeature   # http://localhost:5002/graphql
dotnet run --project Gateway        # http://localhost:5000/graphql

python3 smoke-test.py               # 20 checks against the running gateway
```

## Limits

- The ids the Things filter matches cross the gateway on every `featureThings` request. Without
  a filter that is every thing id.
- `featureThings` filters on Things' fields only. A condition on a feature field would be an
  argument of `nodes`, evaluated by ThingFeature.
- There is no paging or sorting here. Paging belongs on `nodes`, after the intersection;
  paging in Things first would return short pages.
