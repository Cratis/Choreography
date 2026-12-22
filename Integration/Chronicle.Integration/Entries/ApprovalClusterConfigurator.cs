// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Chronicle.Integration.Entries;

/// <summary>
/// Hosts <see cref="ApprovalLifecycle"/> with its entry records in MongoDB.
/// </summary>
public class ApprovalClusterConfigurator : RecordedEntryClusterConfigurator
{
    protected override Type StateMachine => typeof(ApprovalLifecycle);

    protected override void AddEntryStorage(ISiloBuilder siloBuilder) =>
        siloBuilder.AddMongoDBGrainStorage(WellKnownGrainStorageProviders.StateMachineEntries, options => options.DatabaseName = MongoDatabase);
}
