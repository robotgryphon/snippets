# One query across two Fusion subgraphs

Two subgraphs behind an unmodified HotChocolate Fusion gateway. Each has only its own data and a
plain HotChocolate API; the gateway joins them. Built and run against HotChocolate / Fusion /
Nitro CLI 16.7.8 on .NET 10.

| Subgraph | Knows | Root fields |
| --- | --- | --- |
| `Things` (5001) | `id`, `name` | `things(where: { id, name })`, `thingSet(where: { id, name })` |
| `ThingFeature` (5002) | `id`, `featureLevel`, `featureEnabled` | `featureThings(where: { id })` |

ThingFeature never sees a name. Anything that filters on `name` is a field of Things.

## Each API, with the other's fields joined in

```graphql
{ things(where: { name: { contains: "a" } }) { id name featureLevel } }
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

```graphql
{ featureThings(where: { id: { in: [2, 3, 4] } }) { id name featureLevel } }
```

```json
{ "featureThings": [
  { "id": 2, "name": "Abacus", "featureLevel": 1 },
  { "id": 3, "name": "Bellows", "featureLevel": 2 }
] }
```

The other way round: ThingFeature returns the things it has a record for, and the gateway looks
each id up in Things for `name`.

## Start from `things`, keep only the ones ThingFeature has

```graphql
{
  thingSet(where: { name: { contains: "a" } }) {
    featureThings { id name featureLevel }
  }
}
```

```json
{ "thingSet": { "featureThings": [
  { "id": 2, "name": "Abacus", "featureLevel": 1 }
] } }
```

1. Things runs the same filter as `things` and returns the matching ids as
   `ThingSet { key, ids }`. Both fields are `@inaccessible`.
2. ThingFeature resolves `ThingSet.featureThings`. Its `ids` argument is marked
   `@require(field: "ids")`, so the gateway fills it from step 1 and hides it from clients.
   ThingFeature returns the things it has a record for, in the order of the set.
3. Fields of those things that Things owns (`name`) come from its `thingById` lookup.

Send the header `Fusion-Operation-Plan: 1` to the gateway to see the three steps.

## Why the intersection goes through `thingSet`

- The gateway joins fields onto the items a subgraph returned; it never removes items. So
  `things` cannot drop the things ThingFeature does not have, and an intersection has to be
  returned by ThingFeature after it was given the ids.
- `@require` is how the gateway gives one subgraph data from another. The planner cannot satisfy
  it on a root field ("No possible plan was found"), so the root `featureThings` cannot receive
  ids from `things`. It can on a field of an object another subgraph returned, which is what
  `ThingSet.featureThings` is.

## Keep the two filter types apart

ThingFeature names its filter `FeatureThingFilterInput`. Left at the default it would also be
called `ThingFilterInput`, and Fusion merges same-named input types by intersection: the gateway
would keep only what both define (`and`, `or`, `id`), and `things(where: { name: ... })` would
stop working without any composition error.

## Run

```bash
dotnet tool install -g ChilliCream.Nitro.CommandLine   # once
./compose.sh                                            # export schemas, compose Gateway/gateway.far

dotnet run --project Things         # http://localhost:5001/graphql
dotnet run --project ThingFeature   # http://localhost:5002/graphql
dotnet run --project Gateway        # http://localhost:5000/graphql

python3 smoke-test.py               # 24 checks against the running gateway
```

## Limits

- The ids a `thingSet` filter matches cross the gateway on every request. Without a filter that
  is every thing id.
- There is no paging or sorting here. For the intersection, paging belongs on
  `ThingSet.featureThings`; paging in Things first would return short pages.
