// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Monads;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.Jobs;

public partial class JobStepDispatchStorage
{
    const string Epoch = "epoch";
    const string Status = "status";
    const string Active = "active";
    const string Closing = "closing";
    const string Closed = "closed";
    const string Removing = "removing";

    /// <inheritdoc/>
    public Task<Catch<bool>> SetActiveExecution(JobId jobId, Guid executionId) => Execute("activating a dispatch execution", async () =>
    {
        var marker = await ReadMarker(jobId).ConfigureAwait(false);
        if (marker is null)
        {
            return await TryInsertMarker(jobId, executionId).ConfigureAwait(false);
        }
        if (marker[Status] == Closing && marker[Execution] == executionId.ToString("N"))
        {
            // An interrupted replacement can leave the persisted owner in charge. Complete the interrupted close first.
            await CloseMarker(jobId, marker, executionId).ConfigureAwait(false);
            marker = await ReadMarker(jobId).ConfigureAwait(false);
        }

        return marker is not null && await ActivateMarker(jobId, marker, executionId).ConfigureAwait(false);
    });

    /// <inheritdoc/>
    public Task<Catch> FenceExecution(JobId jobId, Guid executionId) => Command("fencing a dispatch execution", async () =>
    {
        var marker = await BeginClose(jobId, executionId).ConfigureAwait(false);
        if (marker is not null)
        {
            await CloseMarker(jobId, marker, executionId).ConfigureAwait(false);
        }
        return true;
    });

    /// <inheritdoc/>
    public Task<Catch> RemoveForExecution(JobId jobId, Guid executionId) => Command("removing dispatches for an execution", async () =>
    {
        (await FenceExecution(jobId, executionId).ConfigureAwait(false)).RethrowError();
        var marker = await ReadMarker(jobId).ConfigureAwait(false);
        if (marker is not null)
        {
            await Collection.DeleteManyAsync(ForExecution(marker, executionId)).ConfigureAwait(false);
        }
        return true;
    });

    /// <inheritdoc/>
    public Task<Catch> RemoveForJob(JobId jobId) => Command("removing dispatches for a job", async () =>
    {
        var removing = _update.Set(Status, Removing).Inc(Epoch, 1L);
        var marker = await Collection.FindOneAndUpdateAsync(ForMarker(jobId), removing).ConfigureAwait(false);
        if (marker is null)
        {
            return true;
        }

        await Collection.DeleteManyAsync(_filter.Eq(Journal, marker[Journal]) & _filter.Exists(Step)).ConfigureAwait(false);
        await Collection.DeleteOneAsync(ForMarker(jobId) & _filter.Eq(Journal, marker[Journal]) & _filter.Eq(Status, Removing)).ConfigureAwait(false);
        return true;
    });

    static string MarkerId(JobId jobId) => $"dispatch:{jobId.Value:N}";

    static FilterDefinition<BsonDocument> ForMarker(JobId jobId) => _filter.Eq(Id, MarkerId(jobId));

    static FilterDefinition<BsonDocument> SameEpoch(JobId jobId, BsonDocument marker) =>
        ForMarker(jobId) & _filter.Eq(Journal, marker[Journal]) & _filter.Eq(Epoch, marker[Epoch]);

    Task<BsonDocument?> ReadMarker(JobId jobId) => Collection.Find(ForMarker(jobId)).FirstOrDefaultAsync()!;

    Task<BsonDocument?> ReadActiveMarker(JobId jobId, Guid executionId) => Collection
        .Find(ForMarker(jobId) & _filter.Eq(Execution, executionId.ToString("N")) & _filter.Eq(Status, Active)).FirstOrDefaultAsync()!;

    async Task<bool> MarkerIsStillActive(JobId jobId, BsonDocument marker) =>
        // A conditional no-op on the primary orders admission with BeginClose on standalone and replica sets.
        (await Collection.UpdateOneAsync(
            SameEpoch(jobId, marker) & _filter.Eq(Status, Active),
            _update.Set(Status, Active)).ConfigureAwait(false)).MatchedCount == 1;

    async Task<bool> TryInsertMarker(JobId jobId, Guid executionId)
    {
        try
        {
            await Collection.InsertOneAsync(new BsonDocument
            {
                { Id, MarkerId(jobId) },
                { Journal, Guid.NewGuid().ToString("N") },
                { Epoch, 1L },
                { Execution, executionId.ToString("N") },
                { Status, Active }
            }).ConfigureAwait(false);
            return true;
        }
        catch (MongoWriteException exception) when (exception.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            var marker = await ReadMarker(jobId).ConfigureAwait(false);
            return marker is not null && await ActivateMarker(jobId, marker, executionId).ConfigureAwait(false);
        }
    }

    async Task<bool> ActivateMarker(JobId jobId, BsonDocument marker, Guid executionId)
    {
        var execution = executionId.ToString("N");
        if (marker[Status] == Active && marker[Execution] == execution)
        {
            return await MarkerIsStillActive(jobId, marker).ConfigureAwait(false);
        }

        var closed = SameEpoch(jobId, marker) & _filter.Eq(Status, Closed);
        var activate = _update.Set(Status, Active).Set(Execution, execution).Inc(Epoch, 1L);
        if ((await Collection.UpdateOneAsync(closed, activate).ConfigureAwait(false)).MatchedCount == 1)
        {
            return true;
        }

        return await ReadActiveMarker(jobId, executionId).ConfigureAwait(false) is not null;
    }

    Task<BsonDocument?> BeginClose(JobId jobId, Guid executionId) => Collection.FindOneAndUpdateAsync(
        ForMarker(jobId) & _filter.Eq(Execution, executionId.ToString("N")) & _filter.In<string>(Status, [Active, Closing]),
        _update.Set(Status, Closing),
        new FindOneAndUpdateOptions<BsonDocument> { ReturnDocument = ReturnDocument.After })!;

    async Task CloseMarker(JobId jobId, BsonDocument marker, Guid executionId)
    {
        // Acquire an active epoch only after reserving the step document. At this point all eligible
        // documents already exist, and late reservations cannot acquire this epoch. An update which
        // acquired it races only with the fence on that same document; whichever update wins is atomic.
        await Collection.UpdateManyAsync(
            ForExecution(marker, executionId),
            _update.Max(FencedThrough, marker[Epoch])).ConfigureAwait(false);
        await Collection.UpdateOneAsync(
            SameEpoch(jobId, marker) & _filter.Eq(Status, Closing),
            _update.Set(Status, Closed)).ConfigureAwait(false);
    }
}
