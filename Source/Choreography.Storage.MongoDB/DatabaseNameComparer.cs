// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB;

/// <summary>
/// Compares database names the way MongoDB decides that two names are the same database.
/// </summary>
/// <remarks>
/// MongoDB refuses a database whose name differs from an existing one only by the case of ASCII letters. Letters
/// outside ASCII are compared exactly, so <c>Café</c> and <c>CafÉ</c> are two databases. A comparer that folds all
/// of Unicode, such as <see cref="StringComparer.OrdinalIgnoreCase"/>, would merge them and share one tenant's
/// storage with another.
/// </remarks>
internal sealed class DatabaseNameComparer : IEqualityComparer<string>
{
    /// <summary>
    /// Gets the shared instance.
    /// </summary>
    public static readonly DatabaseNameComparer Instance = new();

    DatabaseNameComparer()
    {
    }

    /// <inheritdoc/>
    public bool Equals(string? x, string? y)
    {
        if (ReferenceEquals(x, y))
        {
            return true;
        }

        if (x is null || y is null || x.Length != y.Length)
        {
            return false;
        }

        for (var i = 0; i < x.Length; i++)
        {
            if (Fold(x[i]) != Fold(y[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public int GetHashCode(string obj)
    {
        var hash = default(HashCode);
        foreach (var character in obj)
        {
            hash.Add(Fold(character));
        }

        return hash.ToHashCode();
    }

    static char Fold(char character) => character is >= 'A' and <= 'Z' ? (char)(character + ('a' - 'A')) : character;
}
