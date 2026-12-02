using System.Net.Http.Json;
using Konekto.Business.Interfaces;

namespace Konekto.API.Providers;

public sealed class NagerDateProvider(HttpClient client) : IHolidayProvider
{
    public async Task<IReadOnlyList<PublicHoliday>> GetAsync(int year, CancellationToken ct = default)
    {
        return await client.GetFromJsonAsync<List<PublicHoliday>>($"api/v3/PublicHolidays/{year}/TR", ct)
            ?? new List<PublicHoliday>();
    }
}

