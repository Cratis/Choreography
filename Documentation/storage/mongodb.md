---
title: MongoDB storage for jobs and patches
description: Register MongoDB for job state and patch records, and learn the database names, collections, indexes and retry options it uses.
---

The MongoDB provider ships in the `Cratis.Choreography.Storage.MongoDB` package. It stores job state in one database per
scope and namespace, and patch records in one database for the whole store. Both registrations take an `IMongoClient` that
you create, so connection settings and pool size stay under your control.

## Register jobs storage

```csharp
using Cratis.Choreography.Setup;
using MongoDB.Driver;

builder.Services.AddCratisChoreographyMongoDBJobsStorage(
    new MongoClient("mongodb://localhost:27017"));
```

The call registers the client, `MongoDBJobsStorage` as `IJobsStorage`, the BSON serializers job state needs, and Arc's
process-wide change-stream watcher that observing jobs shares. Share one `IMongoClient` for the whole process, because each
client owns its own connection pool.

## Database names for jobs

With no resolver, `DatabaseNames.ForJobs` decides:

| Scope | Namespace | Database |
| --- | --- | --- |
| `orders` | empty | `orders+jobs` |
| `orders` | `eu` | `orders+jobs+eu` |

`DatabaseNames.ForJobs` rejects a name MongoDB cannot use: empty, longer than 63 bytes in UTF-8, or containing any of
`/ \ . space " $ * < > : | ?` or a null character. It throws `InvalidDatabaseName`, which names the scope and namespace that
produced it, instead of letting MongoDB fail later with a bare `Invalid namespace specified`. A tenant id with a space in it
is the typical cause.

To keep an existing naming scheme, pass a resolver. A resolver replaces `DatabaseNames.ForJobs` entirely, so it is also
responsible for returning legal names:

```csharp
builder.Services.AddCratisChoreographyMongoDBJobsStorage(
    new MongoClient("mongodb://localhost:27017"),
    options => options.DatabaseNameResolver =
        (scope, @namespace) => $"{scope}+es+{@namespace}");
```

MongoDB database names ignore ASCII letter case. Namespaces that map to database names differing only by ASCII letter case
share one database.
The provider opens the spelling that already exists and logs this warning:

> Jobs for scope '{Scope}' and namespace '{Namespace}' use database '{Database}': MongoDB database names ignore case, so '{RequestedDatabase}' is the same database

With the default naming rule, a job reached in either casing runs once, with its jobs manager and job key in the spelling
the existing database uses. The first spelling is kept from the call that creates the database.

When the host registers [`ITenancy`](../tenancy.md), each jobs database has one owning namespace, stored in its
`database-owner` collection. The first claim on a database writes the owner. When several processes claim at once,
the first write wins and the others read the winner back. The owner is written with majority write concern and read
from the primary with majority read concern. When it can neither be written nor read, `DatabaseOwnerUnknown` is thrown
and no namespace is admitted.

- A namespace of the owner's tenant shares the database, including the same tenant in another casing.
- A namespace of another tenant is refused with `NamespaceCollisionRefused`, which names both namespaces.
  `IJobs.Start` reports it as `StartJobError.NamespaceRefused` and logs the exception as a warning.
- A database from before owners were recorded gets its owner on the first claim after the upgrade, from what the
  database already shows:
  1. A namespace recorded as the claimant of the empty database. When several of one tenant were recorded, the one
     whose own database name is the database's exact spelling.
  2. Otherwise a namespace recorded for a database that already held jobs, whose own database name is that exact
     spelling.
  3. Otherwise the claiming namespace when its database name is that exact spelling, or else the namespace as it is
     spelled in the database name. A database `app+jobs+Acme` without records belongs to `Acme`, so a tenant `acme`
     is refused even when it arrives first.

  When claimants of different tenants were recorded, which of them wrote jobs is unknown. No owner is recorded and
  each claimant is refused while a claimant of another tenant is on record. List the database in `SharedDatabases` to
  keep serving it.

  Before upgrading from a release older than v2.24.0, list every jobs database that is already shared by several tenants
  in `SharedDatabases`. Otherwise every tenant that is not its owner is refused, and so are its jobs that are still
  running.
- A database listed in `MongoDBJobsStorageOptions.SharedDatabases` keeps serving every namespace that reaches it.
  List a database there only when it already holds jobs of several tenants and they cannot be moved to their own
  databases yet. By default, listing it removes tenant isolation for that database: job and step reads do not filter by
  namespace, so each tenant there can list, stop and remove the jobs of the others. To keep their jobs apart, turn on
  [separate collections](#separate-namespaces-in-a-shared-database). While separation is off, each other tenant is
  logged at Error level:

  > Database '{Database}' already holds jobs of namespace '{Namespace}' in scope '{Scope}' and namespace '{OtherNamespace}' in scope '{OtherScope}'. It is still served so no job is stranded. Set MongoDBJobsStorageOptions.DatabaseNameResolver to return distinct database names for them.

Without `ITenancy`, spellings that differ only by case count as one namespace, and only the warning is logged; the next
section describes how casing works when separation is enabled. To keep distinct tenants apart, make
`DatabaseNameResolver` return names that MongoDB treats as distinct.

## Separate namespaces in a shared database

Set `SeparateNamespacesInSharedDatabases` to `true` to separate jobs by scope and namespace in databases listed in
`SharedDatabases`. The setting defaults to `false`. Follow the [cutover steps](../upgrading/mixed-release-clusters.md#jobs-databases-already-shared-by-several-tenants)
before enabling it. Without `ITenancy`, jobs that map to one database share collections unless it is listed and
separation is enabled.

Each separate collection name ends in a hyphen and 32 lowercase hexadecimal characters derived from the scope and
namespace. Null and empty key elements are equivalent. The Information log maps the suffix to the scope and namespace.
Each partition adds its own collections and indexes.

Casings converge only when the requested database name contains the namespace and the existing database name supplies
its spelling. With `ITenancy`, the two spellings must also resolve to the same tenant. Without `ITenancy`, the existing
spelling is used without that check. A constant resolver, or a lowercasing resolver with an already lowercase database
name, leaves `Acme` and `acme` in separate partitions even for one tenant.

### Keep access to jobs in the default collections

When separation is enabled, default collections stay in MongoDB. Set `LegacyJobsOwners[databaseName]` to the
`LegacyJobsOwner` (scope and namespace) that should use them. The configured namespace follows the same casing rule
and treats null and empty the same. The owner sees **all** jobs in the default collections, regardless of who wrote
them. Other namespaces use their separate collections. Without an owner, no namespace sees the default collections.
`LegacyJobsOwners` has no effect for unlisted databases or while separation is disabled.

Before adding, changing or removing an owner, finish or copy the affected jobs and stop all silos using the database
before applying the change. An owner stops reading its separate collections when it switches to the defaults; the
former owner stops reading the defaults when it loses ownership. These changes do not move or delete any records.
For the Error and Warning messages and what to do about them, see [Troubleshooting](../reference/troubleshooting.md#storage).

## Options for jobs storage

`MongoDBJobsStorageOptions`:

| Option | Default | Meaning |
| --- | --- | --- |
| `DatabaseNameResolver` | not set | Maps scope and namespace to a database name; when not set, `DatabaseNames.ForJobs` is used |
| `TransientRetryCount` | `5` | Retries after a transient failure; `0` disables retrying |
| `TransientRetryBaseDelay` | 200 ms | Delay before the first retry; it doubles for each following retry and is randomized |

Only `MongoWaitQueueFullException`, `TimeoutException`, `MongoConnectionException` and `MongoExecutionTimeoutException` are
retried. Everything else surfaces immediately.

## Collections and indexes

Each job database holds these collections (see [Storage names](../reference/storage-names.md) for the constants):

| Collection | Holds |
| --- | --- |
| `jobs` | Job state |
| `job-steps` | Job step state |
| `failed-job-steps` | Failed job steps, moved out of `job-steps` |
| `job-step-plans` | Step plans too large to live inside the job document |

The storage ensures its indexes the first time it uses a collection: `status`, `type_status`, `status_created`,
`type_status_created` and `status_stopFinalized` on `jobs`, `jobId` on `job-steps` and `failed-job-steps`, and
`jobId_incarnation_index` on `job-step-plans`. Concepts serialize as their underlying values and Guids use the standard
representation.

## Write concern and failover

Keep write concern `majority`, the default of current MongoDB versions, for the jobs databases. With `w: 1`, a failover can
roll back a job that was already started. Storage then confirms that the job is gone, and a stop answers
`StopJobError.JobNotFound` although its steps may still run. See [Recovery](../jobs/recovery.md).

A stop confirms that a job is gone with a linearizable read. That read needs a primary that a majority of the replica set
can reach. Without one the stop answers `StopJobError.Unknown`, and a cancelled workflow run asks again later. The server gets five
seconds for the read. When there is no primary at all, the driver first waits for its own server selection timeout.

## Connection pool

The library never creates the client, so these `MongoClientSettings` are yours:

- `MaxConnectionPoolSize` (driver default 100) caps concurrent operations; more wait in a queue.
- `MaxConnecting` (driver default 2) limits how fast a cold pool opens connections, so a burst at startup queues. Raise it if
  startup shows `MongoWaitQueueFullException`.

## Register patch storage

```csharp
using Cratis.Choreography.Setup;
using MongoDB.Driver;

builder.Services.AddCratisChoreographyMongoDBPatchStorage(
    new MongoClient("mongodb://localhost:27017"),
    options => options.DatabaseName = "choreography");
```

The `configure` callback is optional. `MongoDBPatchStorageOptions.DatabaseName` defaults to `choreography`. Patch records live
in that single database, in the `patches` collection (one document per applied patch, keyed by name) and the `patch-versions`
collection (a `patched` document and a `host` document). If a client is already registered, for example by the jobs storage,
the existing one is kept and the one you pass here is ignored. See [Choose patch storage](../patching/choose-patch-storage.md).
