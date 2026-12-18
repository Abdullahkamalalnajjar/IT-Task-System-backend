namespace ItTaskSystem.Application.Common.Interfaces;

public interface ICachedQuery
{
    string CacheKey { get; }
    TimeSpan? Expiration { get; }
    IEnumerable<string>? Tags { get; }
}
