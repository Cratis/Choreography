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

  Before upgrading, follow the [shared database upgrade steps](../upgrading/mixed-release-clusters.md#jobs-databases-already-shared-by-several-tenants).
  An unlisted database still refuses namespaces from other tenants.
- A database listed in `MongoDBJobsStorageOptions.SharedDatabases` keeps each scope and namespace in separate
  collections, with or without `ITenancy`. Each collection name has a hyphen followed by 32 lowercase hexadecimal
  characters derived from the scope and namespace. The Information log maps the suffix back to the scope and
  namespace. Housing more namespaces in a database adds collections and indexes for each one.

  Jobs written to the default collections before this separation are kept unchanged but are not run. If no legacy
  owner is set, an Error identifies the database once per process when it finds those jobs. To use those collections
  again, set `MongoDBJobsStorageOptions.LegacyJobsOwners[databaseName]` to a `LegacyJobsOwner` with the scope and
  effective namespace that should run them. If the requested namespace appears in the requested database name but
  is spelled differently in the existing name, use the existing spelling when it resolves to the same tenant or
  when the host has no `ITenancy`. Otherwise use the requested namespace. Assign the owner only after stopping all
  old silos: the owner sees **all** jobs in the default collections, regardless of who wrote them.

Without `ITenancy`, two namespaces mapped to the same unlisted database are not isolated. List the database in
`SharedDatabases` or make `DatabaseNameResolver` return names that MongoDB treats as distinct.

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
