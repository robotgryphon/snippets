# ModularContext

Source-generated, attribute-driven database modules for EF Core. Each module contributes entities,
conventions and interceptors through EF Core's own extension points. The consumer's `DbContext`
has no `OnModelCreating` hooks and makes no registry calls.

> Working name. Rename freely.

## Consumer experience

```csharp
[UseDbModules]
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options);

services.AddDbContext<AppDbContext>(o => o
    .UseSqlite(connectionString)
    .UseAppDbContextModules());   // the one generated extension
```

## Module author experience

```csharp
[DbModule("Auditing", Schema = "audit")]
public sealed partial class AuditingModule;

[ModuleEntity<AuditingModule>]
[EntityTypeConfiguration(typeof(AuditEntryConfiguration))]   // plain EF Core
public sealed class AuditEntry { ... }

[ModuleConvention<AuditingModule>]
public sealed class AuditedAnnotationConvention : IModelFinalizingConvention { ... }

[ModuleInterceptor<AuditingModule>]
public sealed class AuditingInterceptor : SaveChangesInterceptor { ... }
```

## Layout

```
src/
  ModularContext.Abstractions/   Attributes only. No EF dependency.
  ModularContext/                Runtime plumbing that generated code targets (+ packs the generator)
    IDbModule.cs                   Contract that generated module classes implement
    DbModulesOptionsBuilderExtensions.cs   Low-level AddDbModules(...) (the generated extension calls this)
    Internal/
      DbModulesOptionsExtension.cs   IDbContextOptionsExtension: carries modules, registers EF services
      ModuleConventionSetPlugin.cs   IConventionSetPlugin: adds module conventions
      ModuleEntityConvention.cs      IModelInitializedConvention: adds module entity types
  ModularContext.Generators/     netstandard2.0 incremental generator
    DbModuleGenerator.cs           Pipelines: modules, members, contexts, referenced manifests
    Emit/                          ModuleEmitter, ContextExtensionEmitter
    Model/                         Equatable pipeline models
samples/
  Sample.Auditing/               A module library
  Sample.App/                    A consumer with a bare DbContext
tests/
  ModularContext.Generators.Tests/  Drives the generator against in-memory compilations
```

## How it maps onto EF Core

| Concern              | Old approach              | Now                                                             |
|----------------------|---------------------------|-----------------------------------------------------------------|
| Module registration  | Feature registry          | `[DbModule]` → generated `IDbModule` + `[assembly: DbModuleManifest]` |
| Entities in model    | `ModelBuilder` hook       | `[ModuleEntity<T>]` → `ModuleEntityConvention` (model initialized) |
| Entity configuration | `ModelBuilder` hook       | EF's `[EntityTypeConfiguration]` (unchanged)                    |
| Model rules          | `ModelBuilder` hook       | `[ModuleConvention<T>]` → `IConventionSetPlugin`                |
| Runtime behaviour    | Manual `AddInterceptors`  | `[ModuleInterceptor<T>]` → `IInterceptor` in EF's internal provider |
| Wiring               | Calls in `DbContext`      | `[UseDbModules]` → one `Use{Context}Modules()` extension        |

Discovery across assemblies is metadata-only. Each module assembly carries
`[assembly: DbModuleManifest(typeof(TModule))]`. The consumer's generator reads those attributes
from referenced assemblies, so there's no runtime reflection or assembly scanning.

The module set takes part in EF's internal service-provider cache key
(`GetServiceProviderHashCode` / `ShouldUseSameServiceProvider`). Contexts with different module sets
get separate models and providers.

## Open items

- `DependsOn` validation and topological ordering (runtime `Validate` and emitted order)
- Module `Schema` as the default schema for its entities (relational-only, so it may need a `.Relational` package)
- Diagnostics MCX0002–MCX0005 (member → non-module, wrong base interface, dependency cycles)
- Narrow the referenced-manifest pipeline off `CompilationProvider`
- Services beyond interceptors (e.g. `[ModuleService<TModule, TService>]` into the internal provider)
- Ways to configure modules (options objects) without touching the `DbContext`

## Build

```
dotnet build ModularContext.slnx
dotnet test  ModularContext.slnx
dotnet run --project samples/Sample.App
```
