#!/usr/bin/env python3
"""Checks the fused filter through the running gateway. Usage: python3 smoke-test.py [gateway port] [ThingFeature port]

Data: things   1 Anvil | 2 Abacus | 3 Bellows | 4 Compass | 5 Awl
      features 1 level 3 on | 2 level 1 on | 3 level 2 off | 5 level 5 on   (thing 4 has no feature record)
"""
import json
import sys
import urllib.error
import urllib.request

PORT = sys.argv[1] if len(sys.argv) > 1 else "5000"
FEATURE_PORT = sys.argv[2] if len(sys.argv) > 2 else "5002"
opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
failures = 0


def run(query, variables=None, port=PORT):
    request = urllib.request.Request(
        f"http://localhost:{port}/graphql",
        data=json.dumps({"query": query, "variables": variables}).encode(),
        headers={"Content-Type": "application/json", "Accept": "application/json"})
    try:
        with opener.open(request, timeout=60) as response:
            return json.loads(response.read())
    except urllib.error.HTTPError as error:
        return json.loads(error.read())


def check(name, actual, expected):
    global failures
    ok = actual == expected
    failures += 0 if ok else 1
    print(("PASS " if ok else "FAIL ") + name + ("" if ok else f"\n     expected {expected}\n     actual   {actual}"))


def ids(result, field="featureThings"):
    if result.get("errors"):
        return result["errors"]
    return [thing["id"] for thing in result["data"][field]]


def fused(filter_text):
    return ids(run("{ featureThings(where: %s) { id } }" % filter_text))


# --- things (Things): every match, feature fields joined in by lookup
r = run("{ things { id name featureLevel featureEnabled } }")
check("things: all things, nulls where there is no feature record", (r.get("errors"), r["data"]["things"]), (None, [
    {"id": 1, "name": "Anvil", "featureLevel": 3, "featureEnabled": True},
    {"id": 2, "name": "Abacus", "featureLevel": 1, "featureEnabled": True},
    {"id": 3, "name": "Bellows", "featureLevel": 2, "featureEnabled": False},
    {"id": 4, "name": "Compass", "featureLevel": None, "featureEnabled": None},
    {"id": 5, "name": "Awl", "featureLevel": 5, "featureEnabled": True}]))
r = run('{ things(where: { name: { contains: "a" } }) { id name featureLevel } }')
check("things: filtered by name, with a feature field", r["data"]["things"],
      [{"id": 2, "name": "Abacus", "featureLevel": 1}, {"id": 4, "name": "Compass", "featureLevel": None}])
check("things: every string operator is still there",
      ids(run('{ things(where: { name: { nendsWith: "s", ncontains: "w" } }) { id } }'), "things"), [1])

# --- featureThings (ThingFeature) with what ThingFeature can filter itself
check("featureThings: no filter", ids(run("{ featureThings { id } }")), [1, 2, 3, 5])
r = run("{ featureThings(where: { id: { in: [2, 3, 4] } }) { id name featureLevel } }")
check("featureThings: filtered by id, with a Things field", (r.get("errors"), r["data"]["featureThings"]), (None, [
    {"id": 2, "name": "Abacus", "featureLevel": 1}, {"id": 3, "name": "Bellows", "featureLevel": 2}]))
check("featureThings: id filter with and / or", fused("{ or: [{ id: { eq: 1 } }, { and: [{ id: { gt: 2 } }, { id: { lt: 5 } }] }] }"), [1, 3])

# --- featureThings with the filter of Things: the intersection
check("fused: name", fused('{ name: { contains: "a" } }'), [2])
check("fused: name prefix", fused('{ name: { startsWith: "A" } }'), [1, 2, 5])
check("fused: name and id", fused('{ name: { startsWith: "A" }, id: { gt: 1 } }'), [2, 5])
check("fused: or across name and id", fused('{ or: [{ name: { eq: "Bellows" } }, { id: { eq: 5 } }, { id: { eq: 4 } }] }'), [3, 5])
check("fused: and", fused('{ and: [{ name: { contains: "a" } }, { id: { gt: 2 } }] }'), [])
check("fused: matches only a thing without a feature record", fused('{ name: { eq: "Compass" } }'), [])
check("fused: no match in Things", fused('{ name: { eq: "Nothing" } }'), [])

r = run('{ featureThings(where: { name: { startsWith: "A" } }) { id name featureLevel featureEnabled } }')
check("fused: fields from both subgraphs", (r.get("errors"), r["data"]["featureThings"]), (None, [
    {"id": 1, "name": "Anvil", "featureLevel": 3, "featureEnabled": True},
    {"id": 2, "name": "Abacus", "featureLevel": 1, "featureEnabled": True},
    {"id": 5, "name": "Awl", "featureLevel": 5, "featureEnabled": True}]))

# --- the same through variables
query = "query($w: FeatureThingFilterInput) { featureThings(where: $w) { id } }"
check("fused: filter as a variable", ids(run(query, {"w": {"name": {"endsWith": "s"}}})), [2, 3])
check("fused: id-only filter as a variable", ids(run(query, {"w": {"id": {"gte": 3}}})), [3, 5])
check("fused: variable not given", ids(run(query)), [1, 2, 3, 5])
check("fused: variable is null", ids(run(query, {"w": None})), [1, 2, 3, 5])
check("fused: variables inside the filter",
      ids(run("query($n: String, $min: Int!) { featureThings(where: { name: { startsWith: $n }, id: { gte: $min } }) { id } }",
              {"n": "A", "min": 2})), [2, 5])
check("fused: variable with a default",
      ids(run('query($n: String = "Awl") { featureThings(where: { name: { eq: $n } }) { id } }')), [5])
check("fused: variable inside the filter not given",
      ids(run("query($n: StringOperationFilterInput, $min: Int!) { featureThings(where: { name: $n, id: { gte: $min } }) { id } }",
              {"min": 3})), [3, 5])
check("fused: variable also used elsewhere",
      run("query($n: String!, $on: Boolean!) { featureThings(where: { name: { eq: $n } }) { id name @include(if: $on) }"
          " things(where: { name: { eq: $n } }) { id featureLevel @skip(if: $on) } }", {"n": "Bellows", "on": True})["data"],
      {"featureThings": [{"id": 3, "name": "Bellows"}], "things": [{"id": 3}]})

# --- several in one request
r = run('{ a: featureThings(where: { name: { startsWith: "A" } }) { id }'
        ' b: featureThings(where: { name: { endsWith: "s" } }) { id name }'
        ' c: featureThings(where: { id: { eq: 5 } }) { id featureLevel }'
        ' none: featureThings(where: { name: { eq: "Compass" } }) { id }'
        ' all: featureThings { id } }')
check("fused: five aliases in one request", (r.get("errors"), r.get("data")), (None, {
    "a": [{"id": 1}, {"id": 2}, {"id": 5}],
    "b": [{"id": 2, "name": "Abacus"}, {"id": 3, "name": "Bellows"}],
    "c": [{"id": 5, "featureLevel": 5}],
    "none": [],
    "all": [{"id": 1}, {"id": 2}, {"id": 3}, {"id": 5}]}))

r = run('{ things(where: { id: { lte: 2 } }) { id featureLevel } featureThings(where: { name: { contains: "w" } }) { id name } }')
check("both root fields in one request", (r.get("errors"), r.get("data")), (None, {
    "things": [{"id": 1, "featureLevel": 3}, {"id": 2, "featureLevel": 1}],
    "featureThings": [{"id": 3, "name": "Bellows"}, {"id": 5, "name": "Awl"}]}))

r = run('query { ...Fused } fragment Fused on Query { featureThings(where: { name: { contains: "v" } }) { ...Fields } }'
        " fragment Fields on Thing { id name featureLevel }")
check("fused: through fragments", (r.get("errors"), r.get("data")), (None, {
    "featureThings": [{"id": 1, "name": "Anvil", "featureLevel": 3}]}))

# --- what the filter does not allow
r = run('{ featureThings(where: { featureLevel: { gt: 1 } }) { id } }')
check("fused: only filter fields of Things and ThingFeature", "featureLevel" in r["errors"][0]["message"], True)
r = run('{ featureThings(where: { name: { contains: 5 } }) { id } }')
check("fused: values are validated by the gateway", "errors" in r and "data" not in r, True)
expected = [("HC0026", "The provided value for filter `name` of type StringOperationFilterInput is invalid. Null values are not supported.")]
r = run("{ things(where: { name: null }) { id } }")
check("things: a filter it rejects while running", [(e["extensions"]["code"], e["message"]) for e in r["errors"]], expected)
r = run("{ rejected: featureThings(where: { name: null }) { id } }")
check("fused: the same error, on featureThings",
      [(e["path"], e["extensions"]["code"], e["message"]) for e in r["errors"]], [(["rejected"],) + expected[0]])

# --- ThingFeature itself, without the gateway: still ids only
r = run('{ featureThings(where: { name: { contains: "a" } }) { id } }', port=FEATURE_PORT)
check("ThingFeature: has no name filter", "`name` does not exist" in r["errors"][0]["message"], True)
r = run('{ __type(name: "FeatureThingFilterInput") { inputFields { name } } }', port=FEATURE_PORT)
check("ThingFeature: filter fields", sorted(f["name"] for f in r["data"]["__type"]["inputFields"]), ["and", "id", "or"])

# --- the client-facing schema
r = run('{ q: __type(name: "Query") { fields { name args { name type { name } } type { kind ofType { kind ofType { kind ofType { name } } } } } }'
        ' t: __type(name: "ThingFilterInput") { inputFields { name type { name } } }'
        ' f: __type(name: "FeatureThingFilterInput") { inputFields { name type { name } } }'
        ' s: __type(name: "StringOperationFilterInput") { inputFields { name } } }')
schema = r["data"]
check("Query has the two root fields and nothing else",
      sorted((f["name"], tuple((a["name"], a["type"]["name"]) for a in f["args"])) for f in schema["q"]["fields"]), [
          ("featureThings", (("where", "FeatureThingFilterInput"),)),
          ("things", (("where", "ThingFilterInput"),))])
check("both return a plain list of Thing", [
    (f["type"]["kind"], f["type"]["ofType"]["kind"], f["type"]["ofType"]["ofType"]["kind"], f["type"]["ofType"]["ofType"]["ofType"]["name"])
    for f in schema["q"]["fields"]], [("NON_NULL", "LIST", "NON_NULL", "Thing")] * 2)
fields = lambda t: sorted((f["name"], f["type"]["name"]) for f in schema[t]["inputFields"])
check("ThingFilterInput fields", [name for name, _ in fields("t")], ["and", "id", "name", "or"])
check("FeatureThingFilterInput has the same data fields",
      [f for f in fields("f") if f[0] not in ("and", "or")], [f for f in fields("t") if f[0] not in ("and", "or")])
check("StringOperationFilterInput is complete", sorted(f["name"] for f in schema["s"]["inputFields"]), sorted([
    "and", "or", "eq", "neq", "contains", "ncontains", "in", "nin", "startsWith", "nstartsWith", "endsWith", "nendsWith"]))

print("\n" + ("ALL PASSED" if failures == 0 else f"{failures} FAILED"))
sys.exit(1 if failures else 0)
