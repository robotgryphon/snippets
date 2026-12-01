# A fused filter across two Fusion subgraphs

Two subgraphs behind a HotChocolate Fusion gateway. `featureThings`, a field of the ThingFeature
subgraph, accepts the filter of `things`, a field of the Things subgraph, and returns the things
that match it and have a feature record. Built and run against HotChocolate / Fusion / Nitro CLI
16.7.8 on .NET 10.

| Subgraph | Knows | Its API |
| --- | --- | --- |
| `Things` (5001) | `id`, `name` | `things(where: { id, name }): [Thing!]!` |
| `ThingFeature` (5002) | `id`, `featureLevel`, `featureEnabled` | `featureThings(where: { id }): [Thing!]!` |

The gateway (5000) has the same two root fields and no others. The one difference is the filter
of `featureThings`: there it has the fields of both.

## The fused filter

```graphql
{ featureThings(where: { name: { contains: "a" } }) { id name featureLevel } }
```

```json
{ "featureThings": [ { "id": 2, "name": "Abacus", "featureLevel": 1 } ] }
```

Abacus and Compass contain an "a". Only Abacus has a feature record.

1. The gateway plans `featureThings` for ThingFeature, as it does without a filter.
2. Before that request leaves the gateway, `FusedFilterHandler` finds a filter field in it that
   ThingFeature does not have. It has the gateway run
   `things(where: { name: { contains: "a" } }) { id }`, which Things answers with 2 and 4.
3. ThingFeature is sent `featureThings(where: { id: { in: [2, 4] } }) { id featureLevel }` and
   returns thing 2. It never sees a name.
4. The gateway looks `name` up in Things (`thingById`), as for any field ThingFeature does not
   own.

The filter goes to Things as a whole, with its `and` and `or`. Nothing is split between the
subgraphs. A filter that uses `id` only skips step 2, because ThingFeature can evaluate it, and
a request without a filter is not touched.

## What makes it work

| Piece | Where | What it does |
| --- | --- | --- |
| Schema extension | `ThingFeature/schema-extensions.graphqls`, written by `compose.sh` | Adds the filter fields of Things to `FeatureThingFilterInput` when the gateway schema is composed, so the gateway accepts `name` on `featureThings`. |
| Named HTTP client | `"clientName"` in `ThingFeature/schema-settings.json`, registered in `Gateway/Program.cs` | Gives the gateway's requests to ThingFeature an `HttpClient` of their own. |
| `FusedFilterHandler` | `Gateway/FusedFilterHandler.cs` | A `DelegatingHandler` on that client. Steps 2 and 3. |

Both subgraphs are plain HotChocolate services. Neither has code for the fused filter, and asked
directly ThingFeature still rejects a `name` filter. The names that tie the pieces together
(`featureThings`, `things`, the two filter types, `id`) are the constants in
`Gateway/FusedFilter.cs`.

## Why this is gateway code and not a plan

The Fusion planner has no way to express it:

- It joins fields onto the items a subgraph returned and never removes items. `things` cannot
  drop the things ThingFeature has no record for, so the intersection has to come from
  ThingFeature, after it was given the ids.
- `@require` is how a plan hands one subgraph data from another. On a root field such as
  `featureThings` the planner cannot satisfy it and answers "No possible plan was found"
  (tried on 16.7.8 and 16.8.0-p.29). It works on a field of an object another subgraph
  returned, which would put a wrapper type between the root and the list.
- A filter argument is checked against the composed input type and passed on to the subgraph
  that owns the field. The planner does not evaluate it or send parts of it elsewhere.

So the plan stays what it is for any `featureThings` query, and the hand-over happens in the
transport to ThingFeature. The plan the gateway returns for the header
`Fusion-Operation-Plan: 1` shows the ThingFeature step and the `name` lookup. The `things`
request of step 2 is a gateway request of its own and is not part of it.

## The join the gateway does by itself

```graphql
{ things(where: { name: { contains: "a" } }) { id name featureLevel } }
```

```json
{ "things": [
  { "id": 2, "name": "Abacus", "featureLevel": 1 },
  { "id": 4, "name": "Compass", "featureLevel": null }
] }
```

`things` returns every match and the gateway looks the feature fields up in ThingFeature. A
thing without a feature record has `null` there, which is why those fields are nullable.

## Keep the filter types apart

ThingFeature names its filter `FeatureThingFilterInput`. Left at the default it would also be
called `ThingFilterInput`, and Fusion merges same-named input types by intersection: the gateway
would keep only what both define (`and`, `or`, `id`), and `things(where: { name: ... })` would
stop working without any composition error.

The schema extension has to respect the same rule. `name` is a `StringOperationFilterInput`,
a type ThingFeature does not have, so the extension brings it along. `compose.sh` copies it from
the exported schema of Things instead of spelling it out, because a copy with fewer operators
would take those operators away from `things` as well.

## Run

```bash
dotnet tool install -g ChilliCream.Nitro.CommandLine   # once
./compose.sh                                            # export schemas, compose Gateway/gateway.far

dotnet run --project Things         # http://localhost:5001/graphql
dotnet run --project ThingFeature   # http://localhost:5002/graphql
dotnet run --project Gateway        # http://localhost:5000/graphql

python3 smoke-test.py               # 36 checks against the running services
```

## Limits

- Every id the filter matches in Things is sent to ThingFeature, on every request. A filter
  that matches most things sends most ids.
- ThingFeature's own filter has to stay within what Things can filter, as `id` is. A field only
  ThingFeature can filter would have to be split off before step 2, which the handler does not
  do.
- The `things` request of step 2 is run by the gateway's own request executor, not received
  over HTTP. The gateway's request rules apply to it (cost limits, persisted operations only).
  State a request interceptor adds to incoming requests (the user, for example) is missing
  unless `FusedFilterHandler.ThingIdsAsync` sets it.
- If that request fails, `featureThings` fails with its errors.
- Each `featureThings` field with such a filter costs one `things` request, so three aliases
  cost three.
- There is no paging or sorting. `featureThings` returns a plain list in ThingFeature's order.
