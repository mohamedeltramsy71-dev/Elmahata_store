using Elmahata.Application.WebStore;
using Microsoft.Extensions.Caching.Memory;

namespace Elmahata.API.Common;

public sealed class StoreCategoryCache : IDisposable
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 8 });

    public async Task<IReadOnlyList<WebCategoryDetails>> GetAsync(WebCategoryVersion version,
        WebCatalogCategories categories, CancellationToken token)
    {
        var key = (version.BranchId, Convert.ToHexString(version.RowVersion));
        if (cache.TryGetValue(key, out IReadOnlyList<WebCategoryDetails>? existing) && existing is not null)
            return existing;

        var current = await categories.ListAsync(version.BranchId, publicOnly: true, token);
        cache.Set(key, current, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1),
            Size = 1,
        });
        return current;
    }

    public void Dispose() => cache.Dispose();
}
