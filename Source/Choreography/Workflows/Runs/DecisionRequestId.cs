// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Workflows.Runs;

/// <summary>
/// Identifies a caller's decision for a particular wait or node execution.
/// </summary>
/// <param name="Value">The underlying value.</param>
public record DecisionRequestId(string Value) : ConceptAs<string>(Value)
{
    /// <summary>
    /// The decision was requested without an id.
    /// </summary>
    public static readonly DecisionRequestId None = new(string.Empty);

    /// <summary>
    /// Implicitly convert from <see cref="string"/> to <see cref="DecisionRequestId"/>.
    /// </summary>
    /// <param name="value">The value to convert from.</param>
    public static implicit operator DecisionRequestId(string value) => new(value);
}
