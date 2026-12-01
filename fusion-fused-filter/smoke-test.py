#!/usr/bin/env python3
"""Checks the fused queries through the running gateway. Usage: python3 smoke-test.py [gateway port]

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


def intersect(filter_text):
    result = run("{ thingSet(where: %s) { featureThings { id } } }" % filter_text)
    return [thing["id"] for thing in result["data"]["thingSet"]["featureThings"]]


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

# --- featureThings (ThingFeature): knows ids only, name joined in by lookup
r = run("{ featureThings { id } }")
check("featureThings: no filter", [t["id"] for t in r["data"]["featureThings"]], [1, 2, 3, 5])
r = run("{ featureThings(where: { id: { in: [2, 3, 4] } }) { id name featureLevel } }")
check("featureThings: filtered by id, with a Things field", (r.get("errors"), r["data"]["featureThings"]), (None, [
    {"id": 2, "name": "Abacus", "featureLevel": 1}, {"id": 3, "name": "Bellows", "featureLevel": 2}]))
r = run('{ featureThings(where: { name: { contains: "a" } }) { id } }')
check("featureThings: has no name filter", "name" in r["errors"][0]["message"], True)

# --- thingSet (Things) -> featureThings (ThingFeature): the intersection
check("intersection: no filter", intersect("null"), [1, 2, 3, 5])
check("intersection: name", intersect('{ name: { contains: "a" } }'), [2])
check("intersection: name prefix", intersect('{ name: { startsWith: "A" } }'), [1, 2, 5])
check("intersection: id", intersect("{ id: { in: [3, 4] } }"), [3])
check("intersection: or", intersect('{ or: [{ name: { eq: "Bellows" } }, { id: { eq: 5 } }, { id: { eq: 4 } }] }'), [3, 5])
check("intersection: and", intersect('{ name: { contains: "a" }, id: { gt: 2 } }'), [])
check("intersection: matches only a thing without a record", intersect('{ name: { eq: "Compass" } }'), [])
check("intersection: no match at all", intersect('{ name: { eq: "Nothing" } }'), [])

r = run('{ thingSet(where: { name: { startsWith: "A" } }) { featureThings { id name featureLevel featureEnabled } } }')
check("intersection: fields from both subgraphs", (r.get("errors"), r["data"]["thingSet"]["featureThings"]), (None, [
    {"id": 1, "name": "Anvil", "featureLevel": 3, "featureEnabled": True},
    {"id": 2, "name": "Abacus", "featureLevel": 1, "featureEnabled": True},
    {"id": 5, "name": "Awl", "featureLevel": 5, "featureEnabled": True}]))

r = run("query($w: ThingFilterInput) { thingSet(where: $w) { featureThings { id } } }", {"w": {"name": {"endsWith": "s"}}})
check("intersection: filter as a variable", [t["id"] for t in r["data"]["thingSet"]["featureThings"]], [2, 3])

r = run('{ a: thingSet(where: { name: { startsWith: "A" } }) { featureThings { id } }'
        ' b: thingSet(where: { id: { gte: 3 } }) { featureThings { id name } }'
        ' none: thingSet(where: { id: { eq: 4 } }) { featureThings { id } } }')
check("intersection: three aliases in one request", r["data"], {
    "a": {"featureThings": [{"id": 1}, {"id": 2}, {"id": 5}]},
    "b": {"featureThings": [{"id": 3, "name": "Bellows"}, {"id": 5, "name": "Awl"}]},
    "none": {"featureThings": []}})

r = run('{ things(where: { id: { lte: 2 } }) { id featureLevel } featureThings(where: { id: { gte: 4 } }) { id name }'
        ' thingSet(where: { id: { gte: 4 } }) { featureThings { id name } } }')
check("all three root fields in one request", r["data"], {
    "things": [{"id": 1, "featureLevel": 3}, {"id": 2, "featureLevel": 1}],
    "featureThings": [{"id": 5, "name": "Awl"}],
    "thingSet": {"featureThings": [{"id": 5, "name": "Awl"}]}})

# --- the client-facing schema
r = run("{ thingSet { key } }")
check("key is not part of the client schema", "key" in r["errors"][0]["message"], True)
r = run("{ thingSet { ids } }")
check("ids is not part of the client schema", "ids" in r["errors"][0]["message"], True)
r = run('{ thingSetByKey(key: "x") { featureThings { id } } }')
check("lookup is not part of the client schema", "thingSetByKey" in r["errors"][0]["message"], True)

r = run('{ q: __type(name: "Query") { fields { name args { name type { name } } } }'
        ' s: __type(name: "ThingSet") { fields { name args { name } } }'
        ' t: __type(name: "ThingFilterInput") { inputFields { name } }'
        ' f: __type(name: "FeatureThingFilterInput") { inputFields { name } } }')
schema = r["data"]
check("Query fields", sorted((f["name"], tuple((a["name"], a["type"]["name"]) for a in f["args"])) for f in schema["q"]["fields"]), [
    ("featureThings", (("where", "FeatureThingFilterInput"),)),
    ("thingById", (("id", None),)),
    ("thingSet", (("where", "ThingFilterInput"),)),
    ("things", (("where", "ThingFilterInput"),))])
check("ThingSet fields", [(f["name"], [a["name"] for a in f["args"]]) for f in schema["s"]["fields"]], [("featureThings", [])])
check("ThingFilterInput fields", sorted(f["name"] for f in schema["t"]["inputFields"]), ["and", "id", "name", "or"])
check("FeatureThingFilterInput fields", sorted(f["name"] for f in schema["f"]["inputFields"]), ["and", "id", "or"])

print("\n" + ("ALL PASSED" if failures == 0 else f"{failures} FAILED"))
sys.exit(1 if failures else 0)
