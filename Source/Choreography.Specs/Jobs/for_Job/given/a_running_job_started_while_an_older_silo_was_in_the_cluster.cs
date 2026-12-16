// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.given;

/// <summary>
/// A running job on storage that keeps success evidence, whose execution began while an older silo, which writes no
/// markers, could host it - so no plan was recorded for the execution.
/// </summary>
public class a_running_job_started_while_an_older_silo_was_in_the_cluster : a_running_job_with_success_evidence
{
    protected override bool EverySiloWritesSuccessEvidence => false;
}
