// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage;

/// <summary>
/// Optional capability for jobs storage that can resolve a scope and namespace without blocking the caller.
/// </summary>
public interface IAsyncJobsStorage
{
    /// <summary>
    /// Resolves the jobs storage without blocking the caller. The storage can refuse a pair it must keep apart from another pair.
    /// </summary>
    /// <param name="scope">The storage scope.</param>
    /// <param name="namespace">The namespace within the scope.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The jobs storage for the scope and namespace.</returns>
    ValueTask<JobsStorage> GetForAsync(string scope, string @namespace, CancellationToken cancellationToken = default);
}
