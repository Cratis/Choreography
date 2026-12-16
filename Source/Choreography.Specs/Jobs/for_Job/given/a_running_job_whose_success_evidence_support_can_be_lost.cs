// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.given;

/// <summary>
/// A running job with success evidence, on a cluster where a silo that writes no markers can join after the plan was recorded.
/// </summary>
public class a_running_job_whose_success_evidence_support_can_be_lost : a_running_job_with_success_evidence
{
    protected bool _supported = true;
    protected bool _unknown;

    protected override JobStepSuccessEvidenceSupportState EvidenceSupport => _unknown ? JobStepSuccessEvidenceSupportState.Unknown : base.EvidenceSupport;

    protected override bool EverySiloWritesSuccessEvidence => _supported;
}
