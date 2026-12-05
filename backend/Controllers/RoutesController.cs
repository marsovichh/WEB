using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using System.Security.Claims;

namespace backend.Controllers;

[ApiController]
[Route("api/routes")]
[Authorize]
public class RoutesController : ControllerBase
{
    private readonly NpgsqlDataSource _dataSource;
    private readonly RouteOptimizationService _optimizer;

    public RoutesController(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource;
        _optimizer = new RouteOptimizationService();
    }

    [HttpGet("engineers")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Engineers()
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        const string sql = """
            SELECT u.id, u.full_name,
                   COUNT(sr.id) FILTER (WHERE sr.status IN ('New','InProgress')) AS active_count
            FROM users u
            LEFT JOIN service_requests sr ON sr.assignee_user_id = u.id
            WHERE u.role = 'Engineer' AND u.is_active = TRUE
            GROUP BY u.id, u.full_name
            ORDER BY u.full_name
            """;

        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<object>();
        while (await reader.ReadAsync())
        {
            rows.Add(new
            {
                engineerId = reader.GetInt32(0),
                fullName = reader.GetString(1),
                activeTickets = reader.GetInt64(2)
            });
        }
        return Ok(rows);
    }

    /// <summary>Оптимизированная последовательность для активных заявок выбранного инженера.</summary>
    [HttpGet("optimize/{engineerId:int}")]
    public async Task<IActionResult> OptimizeEngineer(int engineerId)
    {
        var role = User.FindFirstValue(ClaimTypes.Role);
        var currentIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(currentIdValue, out var currentId)) return Unauthorized();
        if (role == DomainValue.EngineerRole && currentId != engineerId) return Forbid();
        if (role != DomainValue.AdminRole && role != DomainValue.EngineerRole) return Forbid();

        await using var connection = await _dataSource.OpenConnectionAsync();
        const string sql = """
            SELECT a.id, a.number, a.address, a.latitude, a.longitude,
                   COUNT(sr.id)::int,
                   COALESCE(string_agg(DISTINCT sr.number, ', ' ORDER BY sr.number), ''),
                   COALESCE(string_agg(DISTINCT ft.name, ', ' ORDER BY ft.name), ''),
                   COALESCE(SUM(sr.repair_minutes), 0)::int,
                   a.status, a.out_of_service_since, MIN(sr.due_date)
            FROM atms a
            JOIN service_requests sr ON sr.atm_id = a.id
            JOIN fault_types ft ON ft.id = sr.fault_type_id
            WHERE sr.assignee_user_id = @engineerId
              AND sr.status IN ('New','InProgress')
              AND a.deleted_at IS NULL
            GROUP BY a.id
            ORDER BY a.number
            """;

        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("engineerId", engineerId);
        await using var reader = await command.ExecuteReaderAsync();
        var tasks = new List<RouteTaskInput>();
        var excluded = 0;

        while (await reader.ReadAsync())
        {
            var task = new RouteTaskInput
            {
                AtmId = reader.GetInt32(0),
                AtmNumber = reader.GetString(1),
                Address = reader.GetString(2),
                Latitude = reader.IsDBNull(3) ? null : reader.GetDouble(3),
                Longitude = reader.IsDBNull(4) ? null : reader.GetDouble(4),
                TicketCount = reader.GetInt32(5),
                TicketNumbers = reader.GetString(6),
                WorkDescription = reader.GetString(7),
                ServiceMinutes = reader.GetInt32(8),
                AtmStatus = reader.GetString(9),
                OutOfServiceSince = reader.IsDBNull(10) ? null : reader.GetDateTime(10),
                DueDate = reader.IsDBNull(11) ? null : reader.GetDateTime(11)
            };

            if (!task.Latitude.HasValue || !task.Longitude.HasValue) excluded++;
            tasks.Add(task);
        }

        var result = _optimizer.Optimize(tasks, DateTime.UtcNow);
        result.Scope = "engineer";
        result.EngineerId = engineerId;
        result.ExcludedWithoutCoordinates = excluded;
        return Ok(result);
    }

    /// <summary>
    /// Общесетевая последовательность для всех банкоматов с активными заявками
    /// и/или наступившим сроком планового технического обслуживания.
    /// </summary>
    [HttpGet("optimize-all")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> OptimizeAll()
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        const string sql = """
            SELECT a.id, a.number, a.address, a.latitude, a.longitude,
                   COUNT(sr.id)::int,
                   COALESCE(string_agg(DISTINCT sr.number, ', ' ORDER BY sr.number), ''),
                   COALESCE(string_agg(DISTINCT ft.name, ', ' ORDER BY ft.name), ''),
                   (
                       COALESCE(SUM(sr.repair_minutes), 0)
                       + CASE
                           WHEN a.next_maintenance_date IS NOT NULL
                                AND a.next_maintenance_date <= NOW()
                                AND NOT COALESCE(BOOL_OR(sr.type_id = 1), FALSE)
                           THEN 90 ELSE 0
                         END
                   )::int AS service_minutes,
                   a.status, a.out_of_service_since, MIN(sr.due_date),
                   (a.next_maintenance_date IS NOT NULL AND a.next_maintenance_date <= NOW()) AS maintenance_due,
                   COALESCE(BOOL_OR(sr.type_id = 1), FALSE) AS has_scheduled_ticket
            FROM atms a
            LEFT JOIN service_requests sr
                   ON sr.atm_id = a.id AND sr.status IN ('New','InProgress')
            LEFT JOIN fault_types ft ON ft.id = sr.fault_type_id
            WHERE a.deleted_at IS NULL
            GROUP BY a.id
            HAVING COUNT(sr.id) > 0
                OR (a.next_maintenance_date IS NOT NULL AND a.next_maintenance_date <= NOW())
            ORDER BY a.number
            """;

        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var tasks = new List<RouteTaskInput>();
        var excluded = 0;

        while (await reader.ReadAsync())
        {
            var ticketCount = reader.GetInt32(5);
            var ticketNumbers = reader.GetString(6);
            var faultTypes = reader.GetString(7);
            var maintenanceDue = reader.GetBoolean(12);
            var hasScheduledTicket = reader.GetBoolean(13);
            var workDescription = faultTypes;

            if (maintenanceDue && !hasScheduledTicket)
            {
                workDescription = string.IsNullOrWhiteSpace(workDescription)
                    ? "Плановое техническое обслуживание"
                    : workDescription + "; плановое техническое обслуживание";
            }

            var task = new RouteTaskInput
            {
                AtmId = reader.GetInt32(0),
                AtmNumber = reader.GetString(1),
                Address = reader.GetString(2),
                Latitude = reader.IsDBNull(3) ? null : reader.GetDouble(3),
                Longitude = reader.IsDBNull(4) ? null : reader.GetDouble(4),
                TicketCount = ticketCount,
                TicketNumbers = ticketCount == 0 ? "Плановое ТО" : ticketNumbers,
                WorkDescription = workDescription,
                ServiceMinutes = reader.GetInt32(8),
                AtmStatus = reader.GetString(9),
                OutOfServiceSince = reader.IsDBNull(10) ? null : reader.GetDateTime(10),
                DueDate = reader.IsDBNull(11) ? null : reader.GetDateTime(11)
            };

            if (!task.Latitude.HasValue || !task.Longitude.HasValue) excluded++;
            tasks.Add(task);
        }

        var result = _optimizer.Optimize(tasks, DateTime.UtcNow);
        result.Scope = "network";
        result.ExcludedWithoutCoordinates = excluded;
        return Ok(result);
    }
}
