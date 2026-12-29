// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Workflows.Adapters;
using Cratis.Choreography.Workflows.Contracts;
using Cratis.Choreography.Workflows.Graphs;
using Cratis.Choreography.Workflows.Runs.Coordination;
using Cratis.Choreography.Workflows.Sweeping;
using Cratis.Monads;

namespace Cratis.Choreography.Workflows.Runs.for_WorkflowRunGrain.given;

public class a_run_with_two_running_wave_jobs : a_run
{
    protected IJobsManager RunningJobs = null!;
    protected IWorkflowRunIndex ActiveRuns = null!;
    protected JobId FirstJob = null!;
    protected JobId SecondJob = null!;

    protected IEnumerable<WorkflowJobReference> RecordedStops => History.Select(item => item.Fact).OfType<WorkflowJobStopped>().Select(stopped => stopped.Job);

    async Task Establish()
    {
        Definition = Definition with
        {
            Graph = new WorkflowGraph(
                [
                    new WorkflowNode("trigger", WorkflowNodeKind.Trigger, new("manual", 1), WorkflowNodeConfiguration.Empty, ["next"], WorkflowNodePolicy.Default),
                    new WorkflowNode("slow", WorkflowNodeKind.Action, new("action", 1), WorkflowNodeConfiguration.Empty, ["next"], WorkflowNodePolicy.Default),
                    new WorkflowNode("quick", WorkflowNodeKind.Action, new("action", 1), WorkflowNodeConfiguration.Empty, ["next"], WorkflowNodePolicy.Default),
                    new WorkflowNode("after", WorkflowNodeKind.Action, new("action", 1), WorkflowNodeConfiguration.Empty, ["next"], WorkflowNodePolicy.Default)
                ],
                [new WorkflowEdge("trigger", "next", "slow"), new WorkflowEdge("trigger", "next", "quick"), new WorkflowEdge("quick", "next", "after")])
        };

        // The first wave still holds the slow action when the quick one completes and starts a second wave.
        await Grain.Admit(Definition, Trigger);
        await Grain.CompleteNode(NodeExecutionKey.RootOf("quick"), WorkflowAttempt.First, WorkflowNodeOutcome.Succeeded("next", WorkflowData.Empty));
        FirstJob = Guid.Parse(CoordinatorDecision.JobFor(Key.Run, 1).Value);
        SecondJob = Guid.Parse(CoordinatorDecision.JobFor(Key.Run, 2).Value);

        RunningJobs = Substitute.For<IJobsManager>();
        RunningJobs.Stop(Arg.Any<JobId>()).Returns(Result<StopJobError>.Success());
        ActiveRuns = Substitute.For<IWorkflowRunIndex>();
        await Reactivate(RunningJobs, ActiveRuns);
    }
}
