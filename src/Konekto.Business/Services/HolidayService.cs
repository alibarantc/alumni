using Konekto.Business.Interfaces;

namespace Konekto.Business.Services;

public sealed class HolidayService(IHolidayProvider provider)
{
    public async Task<IReadOnlyList<PublicHoliday>> GetAsync(int year, CancellationToken ct = default) =>
        (await provider.GetAsync(year, ct)).OrderBy(h => h.Date).ToArray();
}

