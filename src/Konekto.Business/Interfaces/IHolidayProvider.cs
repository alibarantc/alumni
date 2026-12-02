namespace Konekto.Business.Interfaces;

public sealed record PublicHoliday(DateOnly Date, string LocalName, string Name);

public interface IHolidayProvider
{
    Task<IReadOnlyList<PublicHoliday>> GetAsync(int year, CancellationToken ct = default);
}

