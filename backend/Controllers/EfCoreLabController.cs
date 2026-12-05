using backend.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace backend.Controllers;

/// <summary>
/// Демонстрация EF Core для ЛР10. Рабочие операции системы продолжают использовать
/// параметризованные SQL-команды Npgsql; контроллер показывает, что DbContext
/// корректно отображает существующую PostgreSQL-модель.
/// </summary>
[ApiController]
[Route("api/lab10")]
[Authorize(Policy = "AdminOnly")]
public sealed class EfCoreLabController(AtmDbContext db) : ControllerBase
{
    [HttpGet("atms")]
    public async Task<IActionResult> GetAtms(CancellationToken cancellationToken)
    {
        var rows = await db.Atms
            .AsNoTracking()
            .Where(x => x.DeletedAt == null)
            .OrderBy(x => x.Number)
            .Select(x => new
            {
                x.Id,
                x.Number,
                x.Model,
                x.Address,
                x.Status,
                x.Latitude,
                x.Longitude
            })
            .ToListAsync(cancellationToken);

        return Ok(rows);
    }

    [HttpGet("request-statistics")]
    public async Task<IActionResult> GetRequestStatistics(CancellationToken cancellationToken)
    {
        var rows = await db.ServiceRequests
            .AsNoTracking()
            .GroupBy(x => x.Status)
            .Select(group => new { status = group.Key, count = group.Count() })
            .OrderBy(x => x.status)
            .ToListAsync(cancellationToken);

        return Ok(rows);
    }
}
