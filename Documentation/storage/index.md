---
title: Storage in Cratis Choreography
description: How Choreography finds the database for job state and patch records, which providers exist, and what is scoped versus store-wide.
---

Choreography keeps two kinds of durable facts, and they find their database in different ways. Mixing them up is the usual
source of "my jobs are in one database and my patches in another" surprises, so the split comes first.

| Facts | Resolved by | Scoped by | Providers |
| --- | --- | --- | --- |
| Job and job step state | `IJobsStorage` | scope and namespace | [MongoDB](mongodb.md), [SQL](sql.md), [in-memory](in-memory.md) |
| Which patches have run and how far | `IPatchStorage` | nothing - one set per store | [MongoDB](mongodb.md), [SQL](sql.md), [in-memory](in-memory.md) |

You register one provider for each. Registering jobs storage does not register patch storage.

## Jobs storage is resolved per scope and namespace

Every storage touch of the job system - reading a job, saving a step, counting progress - goes through one seam:

```csharp
JobsStorage GetFor(string scope, string @namespace);
```

The engine never decides where job state lives. It hands the scope and namespace to storage. Before it builds a job or
jobs manager key, it asks storage which spelling it holds the namespace under. A provider decides what the pair resolves to:

- **MongoDB** maps the pair to a database name, `{scope}+jobs` for an empty namespace and `{scope}+jobs+{namespace}`
  otherwise. You can replace that rule with a resolver.
- **SQL** asks your resolver for the EF Core `DbContextOptions` of the pair, so you choose the database provider and
  connection per scope and namespace.

The pair travels inside the grain key, so it survives everything the grain survives. A job activated on another silo lands in
the same database as the silo that started it.

## When storage keeps two spellings as one

A jobs storage provider can implement `ICanonicalNamespaces` to return the spelling it stores a namespace under within a
scope. A job then sees that spelling in `JobKey.Namespace`. With its default name rule, MongoDB reads the spelling of the
existing database. If storage does not implement the capability, as with SQL and in-memory storage, each spelling keeps
its own job and jobs manager keys. If the host uses `ITenancy`, both spellings must also resolve to the same
host tenant. A host that treats the spellings as different tenants keeps separate job and jobs manager keys even if
storage reports one spelling.

Custom providers should return a different spelling only when both spellings resolve to the same storage and looking up
the returned spelling returns it unchanged. If the provider cannot determine a spelling, return the requested one unchanged.

## Execution-aware restart and cleanup

Each Start or Restart stores a new `JobState.ExecutionId`. Prepared steps carry that ID in `JobStepState.ExecutionStamp`.
When Restart checks whether steps may have run, it counts all steps if the job has no execution stamp. Otherwise it
ignores steps stamped for a different execution but still counts unstamped steps because their ownership is unknown.
Recovery, watchdog counts, lease restarts and failed-step retries use only steps stamped for the current execution
and unstamped steps. They ignore steps stamped for another execution until the orphan sweep removes them. If the job
has no execution ID, all of its steps are included.

Terminal retention checks the selected execution and age before deleting a job. Only after deleting the row does it
remove both that execution's steps and any remaining unstamped pre-upgrade steps for the job ID. Automatic clear
also removes unstamped steps after deleting the completed job's row. Steps stamped for a replacement execution are
left alone. Later sweeps retry deletes for orphaned stamped steps, but do not delete unstamped steps without a
successful terminal row deletion. SQL adds two nullable columns without rewriting existing rows.

Custom providers can implement `IJobStorage.TryReopenFailed` as an update-only check of `Failed` and the expected execution
ID (null matches only a pre-upgrade row). Without it, Restart reports `StartJobError.Unknown`. To protect reused job IDs,
custom providers must implement the conditional `IJobStorage.RemoveTerminal` overloads that take an expected execution ID.
Use a single conditional delete that matches the job ID, terminal status, execution ID (null matches only an unstamped
row), exclusive creation cutoff when supplied, and status history count for the overload that takes it. Return `true`
only if the row was deleted and `false` if no row matched. Do not fall back to an unfenced delete.

The defaults report `NotSupportedException`. Completion leaves the job uncleared and keeps its referenced plan. If the
provider does not support conditional execution removal, the jobs manager disables finished-job retention for that scope,
including for legacy jobs without an execution ID, and logs an Error once per activation. Without retention, job tables
grow without bound.

For step cleanup, implement `RemoveAllForJob` with the step stamp, `RemoveUnstampedForJob(jobId, stepIds)` for
pre-upgrade leftovers, and `GetJobIdsWithSteps` for orphan discovery. `RemoveUnstampedForJob(jobId, stepIds)` must delete
only the listed steps of that job that still have no execution stamp, in one conditional delete: the job ID may already
belong to a new execution. Clearing a finished job and retention call only this overload, so a provider that implements
just the older `RemoveUnstampedForJob(jobId)` no longer removes pre-upgrade steps and logs a warning once per provider
type. The default step deletes remove nothing, and the default owner discovery returns no IDs.

Override `GetUnstampedStepIds(jobId)` to return only the IDs of steps without an execution stamp. The default reads
step states; an ID-only query lets cleanup proceed even if a stored step type can no longer be loaded.

Override `CountByStatus(jobId, executionId)` with a query that filters and groups in storage. The default for a
specified execution reads every step of the job. The engine logs a warning once per provider type when it calls the default.

## What the pair means is yours

| Consumer | Scope | Namespace |
| --- | --- | --- |
| Cratis Chronicle's kernel | event store name | event store namespace |
| An application | the service, the tenant, or anything storage should hang off | a subdivision of it, or empty |

Because the choice is open, keep the values stable. Changing what a scope maps to moves jobs out of sight: the database name
you compute for the new value does not exist, and reads come back empty rather than failing.

## Patch storage is per store

A patch changes the data the whole store holds, so every silo in the cluster must read and write the same record of what has
been applied. `IPatchStorage` therefore has no scope or namespace: the MongoDB provider uses one database for the whole store,
and the SQL provider uses one `PatchesDbContext`. See [Choose patch storage](../patching/choose-patch-storage.md) for the
choice and [Patching](../patching/index.md) for what the records are used for.

## Resetting what was resolved

`IJobsStorage.Reset()` forgets everything resolved so far. Resolution is cached, and for SQL part of resolving is applying
migrations once per scope and namespace. If you empty or recreate the database behind the job system, call `Reset()`
afterward. Nothing fails at that moment; without it, the next write reports a table that is not there.

## Where to go next

- [Storage names](../reference/storage-names.md) lists every collection, table and grain storage provider name.
- [Host the silo](../hosting/index.md) shows how the co-hosted silo picks up jobs storage.
