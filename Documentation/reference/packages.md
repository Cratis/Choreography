---
title: Packages and target frameworks
description: Compare the six Choreography NuGet packages and the @cratis/choreography npm package: contents, target frameworks and dependencies for choosing references.
---

Cratis Choreography ships as six NuGet packages. Reference `Cratis.Choreography` and a storage provider for most
services, and add `Cratis.Choreography.Chronicle` only when you use Cratis Chronicle, or `Cratis.Choreography.Arc` only when actions execute Cratis Arc commands.

## Packages at a glance

| Package | Contains | Target frameworks |
| --- | --- | --- |
| `Cratis.Choreography` | Jobs, workers, state machines, workflows, patching, tenancy, typed grain keys, serializers, live collaboration presence and silo hosting | `net10.0`, `net11.0` |
| `Cratis.Choreography.Storage` | The jobs and patch storage APIs and the in-memory providers | `net10.0`, `net11.0` |
| `Cratis.Choreography.Storage.MongoDB` | The MongoDB providers for jobs and patches | `net10.0`, `net11.0` |
| `Cratis.Choreography.Storage.Sql` | The SQL providers for jobs and patches, on EF Core for SQL Server, PostgreSQL and SQLite | `net11.0` |
| `Cratis.Choreography.Chronicle` | Event-sourced state machines and workflows whose runs are kept as Chronicle events, and the Append action | `net10.0`, `net11.0` |
| `Cratis.Choreography.Arc` | The Execute action, which runs a Cratis Arc command as an action of a state machine or a workflow | `net10.0`, `net11.0` |

Live collaboration presence ships inside `Cratis.Choreography`: it is not a separate package. The availability engine moved to `Cratis.Arc.Availability`; the obsolete [forwarder](../availability/index.md) stays for one release. It uses the ASP.NET Core shared framework
and the Orleans packages that `Cratis.Choreography` already references.

Five packages target `net10.0` and `net11.0`. `Cratis.Choreography.Storage.Sql` targets `net11.0` only, because it uses EF Core 11,
which supports `net11.0` only. Source builds, tools and specifications target `net11.0` and require the .NET 11 GA SDK.

## The npm package

The browser side ships separately as `@cratis/choreography` on npm. A backend needs none of it; add it to a frontend that shows
operation history with undo and redo, or live collaborators.

| Entry point | Contains | Read |
| --- | --- | --- |
| `@cratis/choreography` | The operation history client and its types | [Operations and undo/redo](../operations/index.md) |
| `@cratis/choreography/react` | The hooks `useOperationHistory`, `useUndo` and `useRedo` | [Operations in React](../operations/react.md) |
| `@cratis/choreography/collaboration` | The live collaboration client, shared store, types and geometry helpers, with no React dependency | [Show live collaborators in React](../collaboration/frontend.md) |
| `@cratis/choreography/collaboration/react` | The collaboration hooks and components | [Show live collaborators in React](../collaboration/frontend.md) |
| `@cratis/choreography/collaboration/collaboration.css` | The styles for the collaboration components | [Show live collaborators in React](../collaboration/frontend.md) |

## Which packages you need

| You want | Reference |
| --- | --- |
| Jobs, workflows or state machines with no database, for development and tests | `Cratis.Choreography` |
| Durable state in MongoDB | `Cratis.Choreography` and `Cratis.Choreography.Storage.MongoDB` |
| Durable state in SQL Server, PostgreSQL or SQLite | `Cratis.Choreography` and `Cratis.Choreography.Storage.Sql` |
| Event-sourced state machines or a Chronicle-backed workflow journal | `Cratis.Choreography`, a storage provider if you run jobs, and `Cratis.Choreography.Chronicle` |
| Actions that append events or execute Cratis Arc commands | `Cratis.Choreography`, with `Cratis.Choreography.Chronicle` for Append and `Cratis.Choreography.Arc` for Execute |

`Cratis.Choreography` references `Cratis.Choreography.Storage`, so you do not add it yourself. The storage provider
packages, the Chronicle package and the Arc package reference `Cratis.Choreography`.

## Dependencies

| Package | Notable dependencies |
| --- | --- |
| `Cratis.Choreography` | Microsoft Orleans 10 (`Sdk`, `Server`, `Reminders`, `Serialization` and `Serialization.SystemTextJson`), `Orleans.Providers.MongoDB`, `Cratis.Fundamentals`, `OneOf`, `System.Reactive` and the ASP.NET Core shared framework |
| `Cratis.Choreography.Storage` | `Microsoft.Orleans.Core.Abstractions`, `Cratis.Fundamentals`, `OneOf`, `System.Reactive` |
| `Cratis.Choreography.Storage.MongoDB` | `MongoDB.Driver`, `Cratis.Arc.MongoDB`, `System.Reactive` |
| `Cratis.Choreography.Storage.Sql` | `Cratis.Arc.EntityFrameworkCore` and the EF Core SQL Server, PostgreSQL and SQLite providers |
| `Cratis.Choreography.Chronicle` | `Microsoft.Orleans.Sdk`, `Cratis.Chronicle` |
| `Cratis.Choreography.Arc` | `Cratis.Arc.Core` |

Only `Cratis.Choreography.Chronicle` depends on Cratis Chronicle and only `Cratis.Choreography.Arc` depends on Cratis Arc. The other four packages work without either.

## One Orleans version

`Orleans.Providers.MongoDB` is built for Orleans 9 and asks for the 9.x reminders package, while the rest of the stack
runs on Orleans 10. A 9.x `Microsoft.Orleans.Reminders` against a 10.x runtime fails with a `MissingMethodException` the
moment a silo builds its grain services. `Cratis.Choreography` therefore carries a build target that reads the
resolved package graph and fails your Release build when `Microsoft.Orleans.Reminders` and `Microsoft.Orleans.Server`
resolve to different versions. The package's own release build also restores a consumer for each framework and checks
that every `Microsoft.Orleans.*` package resolves to one version.

If that error appears in your build, pin `Microsoft.Orleans.Reminders` in `Directory.Packages.props`, keep its direct
`PackageReference`, and make it resolve to the same version as `Microsoft.Orleans.Server`.
See [Hosting](../hosting/index.md) for how the co-hosted silo avoids the MongoDB reminder table.

## Where to go next

- [Run your first durable job](../getting-started/index.md) uses `Cratis.Choreography` and the MongoDB provider.
- [Storage](../storage/index.md) compares the providers.
- [Options](options.md) lists every option the packages read.
