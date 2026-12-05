using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace backend.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "AdminOnly")]
public sealed class HomeController(NpgsqlDataSource dataSource) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get()
    {
        const string sql = """
            SELECT
              (SELECT COUNT(*) FROM atms WHERE deleted_at IS NULL) AS total_atms,
              (SELECT COUNT(*) FROM atms WHERE deleted_at IS NULL AND status='Operational') AS operational_atms,
              (SELECT COUNT(*) FROM atms WHERE deleted_at IS NULL AND status IN ('NeedsMaintenance','UnderRepair')) AS attention_atms,
              (SELECT COUNT(*) FROM atms WHERE deleted_at IS NULL AND status='OutOfService') AS out_of_service_atms,
              (SELECT COUNT(*) FROM service_requests WHERE status IN ('New','InProgress')) AS active_requests,
              (SELECT COUNT(*) FROM service_requests WHERE status='Closed') AS completed_requests,
              (SELECT COUNT(*) FROM atms WHERE deleted_at IS NULL AND next_maintenance_date < NOW()) AS overdue_maintenance
            """;
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return Problem(title: "Не удалось получить сводку", statusCode: 500);
        return Ok(new {
            totalAtms = reader.GetInt64(0), operationalAtms = reader.GetInt64(1),
            attentionAtms = reader.GetInt64(2), outOfServiceAtms = reader.GetInt64(3),
            activeRequests = reader.GetInt64(4), completedRequests = reader.GetInt64(5),
            overdueMaintenance = reader.GetInt64(6), apiStatus = "ok"
        });
    }
}
