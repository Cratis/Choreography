// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_ExistingDatabaseSpelling.when_finding_the_spelling;

public class of_a_database_that_differs_only_outside_ascii : given.a_spelling
{
    string _otherNonAsciiCase;
    string _otherAsciiCase;

    protected override IReadOnlyList<string> ExistingDatabases => ["admin", "app+jobs+Café"];

    void Because()
    {
        _otherNonAsciiCase = _spelling.For(_client, "app+jobs+CafÉ");
        _otherAsciiCase = _spelling.For(_client, "app+jobs+CAFé");
    }

    [Fact] void should_keep_a_name_that_differs_outside_ascii_as_requested() => _otherNonAsciiCase.ShouldEqual("app+jobs+CafÉ");
    [Fact] void should_find_a_name_that_differs_only_in_ascii_case() => _otherAsciiCase.ShouldEqual("app+jobs+Café");
}
