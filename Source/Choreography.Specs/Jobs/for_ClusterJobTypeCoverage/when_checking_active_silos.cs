// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Net;
using Orleans.Metadata;

namespace Cratis.Choreography.Jobs.for_ClusterJobTypeCoverage;

public class when_checking_active_silos : Specification
{
    readonly SiloAddress _local = SiloAddress.New(new IPEndPoint(IPAddress.Loopback, 11111), 1);
    readonly SiloAddress _remote = SiloAddress.New(new IPEndPoint(IPAddress.Loopback, 11112), 1);
    readonly JobType _jobType = new("JobWithACustomName");
    IClusterManifestProvider _manifests;
    IManagementGrain _management;
    ClusterJobTypeCoverage _coverage;
    JobTypeManifestProperties _properties;
    bool? _advertised;
    bool? _inactive;
    bool? _missingManifest;
    bool? _oldSilo;
    bool? _missingHosts;

    void Establish()
    {
        _manifests = Substitute.For<IClusterManifestProvider>();
        _management = Substitute.For<IManagementGrain>();
        var factory = Substitute.For<IGrainFactory>();
        factory.GetGrain<IManagementGrain>(0).Returns(_management);
        _coverage = new ClusterJobTypeCoverage(_manifests, factory);
        var jobTypes = Substitute.For<IJobTypes>();
        jobTypes.GetFor(typeof(NullJobWithSomeRequest)).Returns(_jobType);
        _properties = new JobTypeManifestProperties(jobTypes);
    }

    async Task Because()
    {
        SetManifests(Manifest(), Manifest(includeJob: true));
        SetActiveHosts(_local, _remote);
        _advertised = await _coverage.IsAdvertised(_jobType);

        SetActiveHosts(_local);
        _inactive = await _coverage.IsAdvertised(_jobType);

        SetActiveHosts(_local, _remote);
        SetManifests(Manifest());
        _missingManifest = await _coverage.IsAdvertised(_jobType);

        SetManifests(Manifest(), new GrainManifest([], []));
        _oldSilo = await _coverage.IsAdvertised(_jobType);

        SetActiveHosts();
        _missingHosts = await _coverage.IsAdvertised(_jobType);
    }

    [Fact] void should_veto_failure_when_an_active_remote_silo_advertises_the_type() => _advertised.ShouldEqual(true);
    [Fact] void should_ignore_advertisements_from_inactive_silos() => _inactive.ShouldEqual(false);
    [Fact] void should_report_unknown_when_the_manifest_for_an_active_silo_is_missing() => _missingManifest.ShouldBeNull();
    [Fact] void should_report_unknown_for_an_active_silo_that_does_not_advertise_coverage() => _oldSilo.ShouldBeNull();
    [Fact] void should_report_unknown_if_membership_is_empty() => _missingHosts.ShouldBeNull();

    void SetManifests(GrainManifest local, GrainManifest? remote = null)
    {
        var silos = ImmutableDictionary<SiloAddress, GrainManifest>.Empty.Add(_local, local);
        if (remote is not null)
        {
            silos = silos.Add(_remote, remote);
        }
        _manifests.Current.Returns(new ClusterManifest(new(1, 1), silos));
    }

    void SetActiveHosts(params SiloAddress[] addresses) => _management.GetHosts(true).Returns(addresses.ToDictionary(address => address, _ => SiloStatus.Active));

    GrainManifest Manifest(bool includeJob = false)
    {
        var managerGrain = GrainType.Create("manager");
        var grains = ImmutableDictionary<GrainType, GrainProperties>.Empty.Add(managerGrain, PropertiesFor(typeof(JobsManager), managerGrain));
        if (includeJob)
        {
            var jobGrain = GrainType.Create("job");
            grains = grains.Add(jobGrain, PropertiesFor(typeof(NullJobWithSomeRequest), jobGrain));
        }
        return new GrainManifest(grains, []);
    }

    GrainProperties PropertiesFor(Type grainClass, GrainType grainType)
    {
        var properties = new Dictionary<string, string>();
        _properties.Populate(grainClass, grainType, properties);
        return new GrainProperties(properties.ToImmutableDictionary(StringComparer.Ordinal));
    }
}
