#!/usr/bin/env bash
# Exports both source schemas and composes them into Gateway/gateway.far.
# Needs the Nitro CLI: dotnet tool install -g ChilliCream.Nitro.CommandLine
set -euo pipefail
cd "$(dirname "$0")"

dotnet run --project Things -- schema export
dotnet run --project ThingFeature -- schema export

# The fused filter: offer the filter fields of Things on featureThings(where:) as well.
# Nitro picks the extension file up because it sits next to ThingFeature's schema.
dotnet run --project Gateway -- fuse-filter \
  "$PWD/Things/schema.graphqls" "$PWD/ThingFeature/schema.graphqls" "$PWD/ThingFeature/schema-extensions.graphqls"

nitro fusion compose \
  --source-schema-file Things/schema.graphqls \
  --source-schema-file ThingFeature/schema.graphqls \
  --archive Gateway/gateway.far

# The gateway treats a list without a size hint as unbounded and rejects the query on cost.
nitro fusion settings set default-list-size 10 --archive Gateway/gateway.far
