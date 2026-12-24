using System.Collections.Immutable;

namespace SecureHive.MediatR.SourceGenerators;

/// <summary>
/// Compares arrays by their elements, so unchanged generator results are recognized as cached.
/// </summary>
internal sealed class ImmutableArrayComparer<T> : IEqualityComparer<ImmutableArray<T>>
{
    public static readonly ImmutableArrayComparer<T> Instance = new();

    public bool Equals(ImmutableArray<T> x, ImmutableArray<T> y) => x.SequenceEqual(y);

    public int GetHashCode(ImmutableArray<T> obj)
        => obj.Aggregate(17, static (hash, item) => unchecked((hash * 31) + (item?.GetHashCode() ?? 0)));
}
