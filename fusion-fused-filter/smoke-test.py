#!/usr/bin/env python3
"""Checks both fused queries through the running gateway. Usage: python3 smoke-test.py [gateway port]

Data: things   1 Anvil | 2 Abacus | 3 Bellows | 4 Compass | 5 Awl
      features 1 level 3 on | 2 level 1 on | 3 level 2 off | 5 level 5 on   (thing 4 has no feature record)
"""
import json
import sys
import urllib.error
import urllib.request

PORT = sys.argv[1] if len(sys.argv) > 1 else "5000"
opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
failures = 0


def run(query, variables=None):
    request = urllib.request.Request(
        f"http://localhost:{PORT}/graphql",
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


def feature_ids(filter_text):
    result = run("{ featureThings(where: %s) { nodes { id } } }" % filter_text)
    return [node["id"] for node in result["data"]["featureThings"]["nodes"]]


# --- things: every match, feature fields joined in by lookup
r = run("{ things { id name featureLevel featureEnabled } }")
check("things: all things, nulls where there is no feature record", (r.get("errors"), r["data"]["things"]), (None, [
    {"id": 1, "name": "Anvil", "featureLevel": 3, "featureEnabled": True},
    {"id": 2, "name": "Abacus", "featureLevel": 1, "featureEnabled": True},
    {"id": 3, "name": "Bellows", "featureLevel": 2, "featureEnabled": False},
    {"id": 4, "name": "Compass", "featureLevel": None, "featureEnabled": None},
    {"id": 5, "name": "Awl", "featureLevel": 5, "featureEnabled": True}]))
r = run('{ things(where: { name: { startsWith: "A" } }) { id featureLevel } }')
check("things: filtered, with a feature field", r["data"]["things"],
      [{"id": 1, "featureLevel": 3}, {"id": 2, "featureLevel": 1}, {"id": 5, "featureLevel": 5}])

# --- featureThings: the same filter, only things that have a feature record
r = run("{ featureThings { nodes { id } } }")
check("featureThings: no filter", [n["id"] for n in r["data"]["featureThings"]["nodes"]], [1, 2, 3, 5])
check("featureThings: name", feature_ids('{ name: { startsWith: "A" } }'), [1, 2, 5])
check("featureThings: id", feature_ids("{ id: { in: [3, 4] } }"), [3])
check("featureThings: or", feature_ids('{ or: [{ name: { eq: "Bellows" } }, { id: { eq: 5 } }, { id: { eq: 4 } }] }'), [3, 5])
check("featureThings: and", feature_ids('{ name: { contains: "a" }, id: { gt: 1 } }'), [2])
check("featureThings: matches only a thing without a record", feature_ids('{ name: { eq: "Compass" } }'), [])
check("featureThings: no match at all", feature_ids('{ name: { eq: "Nothing" } }'), [])
check("featureThings: where: null", feature_ids("null"), [1, 2, 3, 5])

r = run('{ featureThings(where: { name: { startsWith: "A" } }) { nodes { id name featureLevel featureEnabled } } }')
check("featureThings: fields from both subgraphs", (r.get("errors"), r["data"]["featureThings"]["nodes"]), (None, [
    {"id": 1, "name": "Anvil", "featureLevel": 3, "featureEnabled": True},
    {"id": 2, "name": "Abacus", "featureLevel": 1, "featureEnabled": True},
    {"id": 5, "name": "Awl", "featureLevel": 5, "featureEnabled": True}]))

r = run("query($w: ThingFilterInput) { featureThings(where: $w) { nodes { id } } }", {"w": {"name": {"endsWith": "s"}}})
check("featureThings: filter as a variable", [n["id"] for n in r["data"]["featureThings"]["nodes"]], [2, 3])

r = run('{ a: featureThings(where: { name: { startsWith: "A" } }) { nodes { id } }'
        ' b: featureThings(where: { id: { gte: 3 } }) { nodes { id name } }'
        ' none: featureThings(where: { id: { eq: 4 } }) { nodes { id } } }')
check("featureThings: three aliases in one request", r["data"], {
    "a": {"nodes": [{"id": 1}, {"id": 2}, {"id": 5}]},
    "b": {"nodes": [{"id": 3, "name": "Bellows"}, {"id": 5, "name": "Awl"}]},
    "none": {"nodes": []}})

r = run('{ things(where: { id: { lte: 2 } }) { id featureLevel } featureThings(where: { id: { gte: 4 } }) { nodes { id name } } }')
check("both root fields in one request", r["data"], {
    "things": [{"id": 1, "featureLevel": 3}, {"id": 2, "featureLevel": 1}],
    "featureThings": {"nodes": [{"id": 5, "name": "Awl"}]}})

# --- the client-facing schema
r = run("{ featureThings { key } }")
check("key is not part of the client schema", "key" in r["errors"][0]["message"], True)
r = run("{ featureThings { ids } }")
check("ids is not part of the client schema", "ids" in r["errors"][0]["message"], True)
r = run('{ featureThingsByKey(key: "x") { nodes { id } } }')
check("lookup is not part of the client schema", "featureThingsByKey" in r["errors"][0]["message"], True)

r = run('{ q: __type(name: "Query") { fields { name args { name type { name } } } }'
        ' f: __type(name: "FeatureThings") { fields { name args { name } } }'
        ' w: __type(name: "ThingFilterInput") { inputFields { name } } }')
schema = r["data"]
check("Query fields", sorted((f["name"], tuple((a["name"], a["type"]["name"]) for a in f["args"])) for f in schema["q"]["fields"]),
      [("featureThings", (("where", "ThingFilterInput"),)), ("thingById", (("id", None),)), ("things", (("where", "ThingFilterInput"),))])
check("FeatureThings fields", [(f["name"], [a["name"] for a in f["args"]]) for f in schema["f"]["fields"]], [("nodes", [])])
check("ThingFilterInput fields", sorted(f["name"] for f in schema["w"]["inputFields"]), ["and", "id", "name", "or"])

print("\n" + ("ALL PASSED" if failures == 0 else f"{failures} FAILED"))
sys.exit(1 if failures else 0)
