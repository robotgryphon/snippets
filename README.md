# HotChocolate.TypeTracing

A diagnostic `ITypeInspector` for **Hot Chocolate 16.7.7** that finds which CLR member,
parameter or registration turns an interface into a GraphQL type. It is meant for errors like:

```
Interface `IMarker` has no fields declared. (HotChocolate.Types.InterfaceType<IMarker>)
```

## Usage

```csharp
var log = new TypeTraceLog();                    // or new TypeTraceLog(new TypeTraceOptions { ... })

builder.Services
    .AddGraphQL()
    .AddTypeTracing(log)                         // must be used instead of AddConvention, see below
    .AddQueryType<Query>();

var app = builder.Build();

try
{
    await app.Services.GetRequestExecutorAsync(); // force the schema build at startup
}
catch (Exception ex)
{
    Console.WriteLine(log.Explain(ex));           // each schema error + where its type came from
    throw;
}
```

`samples/InterfaceRepro` produces this output (shortened):

```
SCHEMA ERROR: Interface `IMarker` has no fields declared.
  graphql type : IMarker
  schema type  : HotChocolate.Types.InterfaceType<IMarker>
  introduced by 2 location(s):

[TypeTrace] IMarker  (MemberReturnType, context: Output)
    clr type : IEnumerable<IMarker!>!
    source   : Holder.Things [Property]          <-- the culprit
    requested by:
      at HotChocolate.Types.Descriptors.ObjectFieldDescriptor..ctor
      at HotChocolate.Types.Descriptors.ObjectTypeDescriptor.InferFieldsFromFieldBindingType
      ...

[TypeTrace] IMarker  (TypeRef, context: Output)
    clr type : InterfaceType<IMarker>             <-- HC inferring InterfaceType<T> as a result
```

For a live log during the build, use `.AddTypeTracing()` with no arguments (it writes to the
console), or set `TypeTraceOptions.OnTrace`.

### Options (`TypeTraceOptions`)

| Option | Default | |
|---|---|---|
| `Filter` | non-framework interfaces | `Func<Type,bool>`: which CLR types to record |
| `OnlyInterfaces("IFoo", ...)` | | restricts the filter to the given names (`IFoo`, `Foo` or the full name) |
| `OnTrace` | `null` | callback for each entry |
| `CaptureStackTrace` | `true` | records the call stack that requested the type reference |
| `HideFrameworkFrames` | `true` | leaves `System.*` and `Microsoft.*` frames out of the stack |
| `MaxStackFrames` | `25` | |
| `Deduplicate` | `true` | records one entry per (origin, context, type, member) |

### What gets traced

| `TraceOrigin` | Hook | Typical cause |
|---|---|---|
| `MemberReturnType` | `GetReturnTypeRef` (override) | a property or method returns `IFoo`, `IFoo[]`, `Task<IEnumerable<IFoo>>`, ... |
| `ArgumentType` | `GetArgumentTypeRef` (interface re-implementation) | a resolver parameter of type `IFoo` that is not a service |
| `TypeRef` | `GetTypeRef` (interface re-implementation) | `AddType<IFoo>()`, `Implements<...>()`, `InterfaceType<IFoo>` inference, union members |

If an error has **no** hits, the type was not produced by reflection-based inference. It was
probably registered explicitly (`AddType`, `AddInterfaceType`, SDL), by a source-generated type
module, or the filter excluded it.

## Why `AddConvention<ITypeInspector>` doesn't work in 16.7.7

`RequestExecutorManager.CreateSchemaAsync` reads `ConfigurationContext.DescriptorContext` first.
That builds the `DescriptorContext`, whose constructor resolves the `ITypeInspector` right away.
Only after that does it run the `ConfigureSchema` hooks, and that is where
`.AddConvention<ITypeInspector>(...)` registers the convention. So the custom inspector is
registered too late and the `DefaultTypeInspector` is used without any warning.
(Conventions that are resolved lazily, such as naming, are not affected.)

`AddTypeTracing` registers the convention in an `OnConfigureSchemaServices` hook instead. Those
hooks run before `CreateSchemaAsync`. A new inspector is created for each schema build, because
Hot Chocolate throws if a convention instance is initialized twice. The `TypeTraceLog` is shared
across builds.

## Notes

* `DefaultTypeInspector.GetTypeRef` and `GetArgumentTypeRef` are not virtual in 16.x.
  `TracingTypeInspector` re-declares `ITypeInspector` to intercept them. Hot Chocolate calls
  them through the interface. A call made inside `DefaultTypeInspector` on `this` skips the
  interception, but those calls only resolve types that were already traced.
* This is a debugging tool. Stack capture is slow, so don't leave it on in production.
