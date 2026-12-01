#!/usr/bin/env python3
"""Checks featureThings through the running gateway. Usage: python3 smoke-test.py [gateway port]

Data: things   1 Anvil Tools 120 | 2 Abacus Office 15 | 3 Bellows Tools 45 | 4 Compass Office 9 | 5 Awl Tools 7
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


def ids(result, alias="featureThings"):
    return [node["id"] for node in result["data"][alias]["nodes"]]


def check(name, actual, expected):
    global failures
    ok = actual == expected
    failures += 0 if ok else 1
    print(("PASS " if ok else "FAIL ") + name + ("" if ok else f"\n     expected {expected}\n     actual   {actual}"))


def where(filter_text):
    return ids(run("{ featureThings(where: %s) { nodes { id } } }" % filter_text))


# --- the combined filter
check("no filter: only things with a feature record", ids(run("{ featureThings { nodes { id } } }")), [1, 2, 3, 5])
check("feature field only", where('{ featureEnabled: { eq: false } }'), [3])
check("thing field only (Compass has no record)", where('{ category: { eq: "Office" } }'), [2])
check("both sides, implicit AND", where('{ name: { startsWith: "A" }, featureLevel: { gte: 2 } }'), [1, 5])
check("OR across subgraphs", where('{ or: [{ name: { eq: "Bellows" } }, { featureLevel: { eq: 1 } }] }'), [2, 3])
check("nested and/or across subgraphs", where(
    '{ and: [{ or: [{ featureLevel: { gte: 5 } }, { category: { eq: "Office" } }] }, { price: { lt: 100 } }],'
    ' featureEnabled: { eq: true } }'), [2, 5])
check("or with mixed branches", where(
    '{ or: [{ featureLevel: { eq: 2 }, category: { eq: "Tools" } },'
    ' { featureLevel: { eq: 1 }, category: { eq: "Tools" } }, { price: { gt: 100 } }] }'), [1, 3])
check("pure-feature or plus a thing field", where(
    '{ or: [{ featureLevel: { eq: 1 } }, { featureLevel: { eq: 5 } }], name: { contains: "w" } }'), [5])
check("id (the join key) plus a thing field", where('{ id: { in: [1, 2, 4] }, name: { contains: "a" } }'), [2])
check("and given as a single object, or: null", where(
    '{ and: { featureLevel: { gt: 1 } }, or: null, category: { eq: "Tools" } }'), [1, 3, 5])
check("where: null", where("null"), [1, 2, 3, 5])
check("no match", where('{ featureLevel: { gt: 99 }, name: { eq: "Anvil" } }'), [])

r = run('{ featureThings(where: { name: null }) { nodes { id } } }')
check("null for a Things field fails like things does", r["errors"][0].get("extensions", {}).get("code"), "HC0026")
r = run('{ featureThings(where: { featureLevel: null }) { nodes { id } } }')
check("null for a feature field fails the same way", r["errors"][0].get("extensions", {}).get("code"), "HC0026")

# --- order and paging
check("order by a Things field", ids(run("{ featureThings(order: [{ price: DESC }]) { nodes { id } } }")), [1, 3, 2, 5])
check("order by two keys", ids(run("{ featureThings(order: [{ category: ASC }, { name: DESC }]) { nodes { id } } }")), [2, 3, 5, 1])

r = run("{ featureThings(order: { name: ASC }, first: 2)"
        " { nodes { id } totalCount pageInfo { hasNextPage hasPreviousPage endCursor } } }")
page = r["data"]["featureThings"]
check("first page", (ids(r), page["totalCount"], page["pageInfo"]["hasNextPage"], page["pageInfo"]["hasPreviousPage"]),
      ([2, 1], 4, True, False))

r = run("query($c: String) { featureThings(order: { name: ASC }, first: 2, after: $c)"
        " { edges { cursor node { id } } pageInfo { hasNextPage hasPreviousPage startCursor } } }",
        {"c": page["pageInfo"]["endCursor"]})
page = r["data"]["featureThings"]
check("second page via after", ([e["node"]["id"] for e in page["edges"]], page["pageInfo"]["hasNextPage"],
                                page["pageInfo"]["hasPreviousPage"]), ([5, 3], False, True))

r = run("query($c: String) { featureThings(order: { name: ASC }, last: 1, before: $c)"
        " { nodes { id } pageInfo { hasNextPage hasPreviousPage } } }", {"c": page["pageInfo"]["startCursor"]})
page = r["data"]["featureThings"]
check("backward via last/before", (ids(r), page["pageInfo"]["hasNextPage"], page["pageInfo"]["hasPreviousPage"]),
      ([1], True, True))

r = run("{ featureThings(first: 51) { nodes { id } } }")
check("page size over the limit of things", (r["errors"][0]["message"], r["errors"][0].get("extensions", {}).get("code")),
      ("The maximum allowed items per page were exceeded.", "HC0051"))

# --- variables, aliases, fragments, partial selections
r = run("query($w: FeatureThingFilterInput, $o: [FeatureThingSortInput!], $n: Int)"
        " { featureThings(where: $w, order: $o, first: $n) { nodes { id } } }",
        {"w": {"featureLevel": {"gte": 2}, "price": {"gt": 5}}, "o": [{"price": "ASC"}], "n": 2})
check("where/order/first as variables", ids(r), [5, 3])

r = run("query($name: String!, $level: Int!) { featureThings(where:"
        " { name: { startsWith: $name }, featureLevel: { gte: $level } }) { nodes { id } } }", {"name": "A", "level": 2})
check("variables nested inside the filter literal", ids(r), [1, 5])

r = run("query($s: String) { featureThings(where: { name: { neq: $s } }) { totalCount } }",
        {"s": 'quote " backslash \\ newline \n unicode é世\U0001F600 brace }'})
check("a string that needs escaping survives the round trip", r.get("data", {}).get("featureThings"), {"totalCount": 4})

r = run('{ tools: featureThings(where: { category: { eq: "Tools" }, featureEnabled: { eq: true } }) { nodes { id } }'
        ' cheap: featureThings(where: { price: { lt: 20 } }) { totalCount nodes { id } }'
        ' none: featureThings(where: { featureLevel: { gt: 99 } }) { totalCount } }')
check("three aliases in one request",
      (ids(r, "tools"), ids(r, "cheap"), r["data"]["cheap"]["totalCount"], r["data"]["none"]["totalCount"]),
      ([1, 5], [2, 5], 2, 0))

r = run('{ a: featureThings(where: { name: { startsWith: "A" } }) { totalCount }'
        ' b: featureThings(first: 1) { pageInfo { hasNextPage } } }')
check("totalCount only / pageInfo only", r["data"], {"a": {"totalCount": 3}, "b": {"pageInfo": {"hasNextPage": True}}})

r = run('{ featureThings(where: { name: { startsWith: "A" }, featureLevel: { gte: 2 } })'
        ' { nodes { id name category price featureLevel featureEnabled } } }')
check("fields from both subgraphs on the result", r["data"]["featureThings"]["nodes"], [
    {"id": 1, "name": "Anvil", "category": "Tools", "price": 120, "featureLevel": 3, "featureEnabled": True},
    {"id": 5, "name": "Awl", "category": "Tools", "price": 7, "featureLevel": 5, "featureEnabled": True}])

r = run("fragment T on Thing { id name featureLevel }"
        " { featureThings(where: { featureLevel: { lte: 2 } }, order: { id: ASC }) { ...C } }"
        " fragment C on FeatureThingsConnection { nodes { ...T } }")
check("fragments", r["data"]["featureThings"]["nodes"],
      [{"id": 2, "name": "Abacus", "featureLevel": 1}, {"id": 3, "name": "Bellows", "featureLevel": 2}])

# --- the client-facing schema
r = run("{ featureThings(order: { featureLevel: ASC }) { nodes { id } } }")
check("sorting by a feature field is rejected by the schema", "featureLevel" in r["errors"][0]["message"], True)
r = run("{ featureThings { token } }")
check("token is not part of the client schema", "token" in r["errors"][0]["message"], True)
r = run('{ featureThingsByToken(token: "x") { totalCount } }')
check("lookup is not part of the client schema", "featureThingsByToken" in r["errors"][0]["message"], True)

r = run('{ q: __type(name: "Query") { fields { name args { name } } }'
        ' c: __type(name: "FeatureThingsConnection") { fields { name } }'
        ' f: __type(name: "FeatureThingFilterInput") { inputFields { name } }'
        ' t: __type(name: "ThingFilterInput") { inputFields { name } }'
        ' s: __type(name: "StringOperationFilterInput") { inputFields { name } } }')
schema = r["data"]
paged = ("after", "before", "first", "last", "order", "where")
check("Query fields", sorted((f["name"], tuple(sorted(a["name"] for a in f["args"]))) for f in schema["q"]["fields"]),
      [("featureThings", paged), ("thingById", ("id",)), ("things", paged)])
check("connection fields", sorted(f["name"] for f in schema["c"]["fields"]), ["edges", "nodes", "pageInfo", "totalCount"])
check("combined filter fields", sorted(f["name"] for f in schema["f"]["inputFields"]),
      ["and", "category", "featureEnabled", "featureLevel", "id", "name", "or", "price"])
check("ThingFilterInput untouched", sorted(f["name"] for f in schema["t"]["inputFields"]),
      ["and", "category", "id", "name", "or", "price"])
check("shared operation type kept whole", len(schema["s"]["inputFields"]), 12)

r = run('{ things(where: { name: { startsWith: "A" } }, order: { price: DESC }) { nodes { id featureLevel } } }')
check("things still works with its own filter", r["data"]["things"]["nodes"],
      [{"id": 1, "featureLevel": 3}, {"id": 2, "featureLevel": 1}, {"id": 5, "featureLevel": 5}])

print("\n" + ("ALL PASSED" if failures == 0 else f"{failures} FAILED"))
sys.exit(1 if failures else 0)
