#!/usr/bin/env bash
# Exports both source schemas and composes them into Gateway/gateway.far.
# Needs the Nitro CLI: dotnet tool install -g ChilliCream.Nitro.CommandLine
set -euo pipefail
cd "$(dirname "$0")"

dotnet run --project Things -- schema export
dotnet run --project ThingFeature -- schema export

nitro fusion compose \
  --source-schema-file Things/schema.graphqls \
  --source-schema-file ThingFeature/schema.graphqls \
  --archive Gateway/gateway.far

# The gateway treats a list without a size hint as unbounded and rejects the query on cost.
# The paged fields carry their own hint; this covers everything else (introspection included).
nitro fusion settings set default-list-size 10 --archive Gateway/gateway.far
