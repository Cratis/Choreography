// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Jobs.for_Job.given;

/// <summary>
/// A running job that began on storage keeping step success evidence, so its plan was recorded when it started.
/// </summary>
public class a_running_job_with_success_evidence : a_running_job_with_steps
{
    protected override IJobStepEvidenceStorage? CreateEvidenceStore() => new JobStepEvidenceStorage();

    protected Task RecordSuccessFor(int index) => _evidenceStore!.RecordSuccess(_jobId, _job.CurrentState.ExecutionId!.Value, _stepIds[index]);
}
