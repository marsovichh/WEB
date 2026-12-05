using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using BCryptHasher = global::BCrypt.Net.BCrypt;

namespace backend.Controllers;

/// <summary>
/// Личный кабинет текущего инженера. Все запросы используют идентификатор
/// из проверенного JWT, поэтому передать ID другого сотрудника через URL нельзя.
/// </summary>
[ApiController]
[Route("api/profile")]
[Authorize(Policy = "EngineerOnly")]
public sealed class ProfileController : ControllerBase
{
    private readonly NpgsqlDataSource _dataSource;

    public ProfileController(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource;
    }

    public sealed class ChangePasswordRequest
    {
        public string CurrentPassword { get; set; } = "";
        public string NewPassword { get; set; } = "";
    }

    [HttpGet("me")]
    public async Task<IActionResult> GetMyProfile()
    {
        if (!TryGetEngineerId(out var engineerId))
            return Problem(title: "Не выполнена аутентификация", detail: "Не удалось определить учётную запись инженера.", statusCode: 401);

        await using var connection = await _dataSource.OpenConnectionAsync();
        const string profileSql = """
            SELECT
                u.id,
                u.login,
                u.full_name,
                u.created_at,
                u.is_active,
                (SELECT COUNT(*) FROM service_requests sr
                    WHERE sr.assignee_user_id = u.id OR sr.completed_by_user_id = u.id) AS total_tickets,
                (SELECT COUNT(*) FROM service_requests sr
                    WHERE sr.completed_by_user_id = u.id AND sr.status = 'Closed') AS completed_tickets,
                (SELECT COUNT(*) FROM service_requests sr
                    WHERE sr.assignee_user_id = u.id AND sr.status IN ('New','InProgress')) AS active_tickets,
                (SELECT COUNT(*) FROM service_requests sr
                    WHERE sr.assignee_user_id = u.id AND sr.status = 'New') AS new_tickets,
                (SELECT COUNT(*) FROM service_requests sr
                    WHERE sr.assignee_user_id = u.id AND sr.status = 'InProgress') AS in_progress_tickets,
                (SELECT COUNT(*) FROM service_requests sr
                    WHERE COALESCE(sr.completed_by_user_id, sr.assignee_user_id) = u.id
                      AND sr.status = 'Cancelled') AS cancelled_tickets,
                (SELECT COUNT(*) FROM service_requests sr
                    WHERE sr.assignee_user_id = u.id AND sr.status IN ('New','InProgress')
                      AND sr.due_date IS NOT NULL AND sr.due_date < NOW()) AS overdue_tickets,
                (SELECT COUNT(*) FROM service_requests sr
                    WHERE sr.completed_by_user_id = u.id AND sr.status = 'Closed'
                      AND sr.completed_at >= date_trunc('month', NOW())) AS completed_this_month,
                (SELECT AVG(EXTRACT(EPOCH FROM (sr.completed_at - COALESCE(sr.assigned_at, sr.created_at))) / 60.0)
                    FROM service_requests sr
                    WHERE sr.completed_by_user_id = u.id AND sr.status = 'Closed'
                      AND sr.completed_at IS NOT NULL) AS average_completion_minutes,
                (SELECT COALESCE(
                    100.0 * COUNT(*) FILTER (WHERE sr.completed_at <= sr.due_date)
                    / NULLIF(COUNT(*), 0), 0)
                    FROM service_requests sr
                    WHERE sr.completed_by_user_id = u.id AND sr.status = 'Closed'
                      AND sr.completed_at IS NOT NULL AND sr.due_date IS NOT NULL) AS on_time_completion_percent
            FROM users u
            WHERE u.id = @engineerId AND u.role = 'Engineer' AND u.is_active = TRUE
            LIMIT 1
            """;

        object? profile;
        await using (var command = new NpgsqlCommand(profileSql, connection))
        {
            command.Parameters.AddWithValue("engineerId", engineerId);
            await using var reader = await command.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return Problem(title: "Ресурс не найден", detail: "Активная учётная запись инженера не найдена.", statusCode: 404);

            profile = new
            {
                id = reader.GetInt32(0),
                login = reader.GetString(1),
                fullName = reader.GetString(2),
                createdAt = reader.IsDBNull(3) ? (DateTime?)null : reader.GetDateTime(3),
                isActive = reader.GetBoolean(4),
                statistics = new
                {
                    totalTickets = reader.GetInt64(5),
                    completedTickets = reader.GetInt64(6),
                    activeTickets = reader.GetInt64(7),
                    newTickets = reader.GetInt64(8),
                    inProgressTickets = reader.GetInt64(9),
                    cancelledTickets = reader.GetInt64(10),
                    overdueTickets = reader.GetInt64(11),
                    completedThisMonth = reader.GetInt64(12),
                    averageCompletionMinutes = reader.IsDBNull(13) ? (double?)null : Convert.ToDouble(reader.GetValue(13)),
                    onTimeCompletionPercent = Convert.ToDouble(reader.GetValue(14))
                }
            };
        }

        const string recentSql = """
            SELECT sr.id, sr.number, sr.title, ft.name, sr.status,
                   sr.created_at, sr.due_date, sr.completed_at, sr.repair_minutes,
                   a.number, a.address
            FROM service_requests sr
            INNER JOIN atms a ON a.id = sr.atm_id
            INNER JOIN fault_types ft ON ft.id = sr.fault_type_id
            WHERE sr.assignee_user_id = @engineerId OR sr.completed_by_user_id = @engineerId
            ORDER BY COALESCE(sr.completed_at, sr.created_at) DESC, sr.id DESC
            LIMIT 10
            """;

        var recentTickets = new List<object>();
        await using (var command = new NpgsqlCommand(recentSql, connection))
        {
            command.Parameters.AddWithValue("engineerId", engineerId);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                recentTickets.Add(new
                {
                    id = reader.GetInt32(0),
                    number = reader.GetString(1),
                    title = reader.GetString(2),
                    faultType = reader.GetString(3),
                    status = reader.GetString(4),
                    createdAt = reader.GetDateTime(5),
                    dueDate = reader.IsDBNull(6) ? (DateTime?)null : reader.GetDateTime(6),
                    completedAt = reader.IsDBNull(7) ? (DateTime?)null : reader.GetDateTime(7),
                    repairMinutes = reader.GetInt32(8),
                    atmNumber = reader.GetString(9),
                    atmAddress = reader.GetString(10)
                });
            }
        }

        return Ok(new { profile, recentTickets });
    }

    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        if (!TryGetEngineerId(out var engineerId))
            return Problem(title: "Не выполнена аутентификация", detail: "Не удалось определить учётную запись инженера.", statusCode: 401);

        if (string.IsNullOrWhiteSpace(request.CurrentPassword) ||
            string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 8)
        {
            return Problem(title: "Некорректный запрос", detail: "Укажите текущий пароль и новый пароль длиной не менее 8 символов.", statusCode: 400);
        }

        await using var connection = await _dataSource.OpenConnectionAsync();
        string? passwordHash;
        await using (var find = new NpgsqlCommand(
            "SELECT password_hash FROM users WHERE id=@id AND role='Engineer' AND is_active=TRUE",
            connection))
        {
            find.Parameters.AddWithValue("id", engineerId);
            var value = await find.ExecuteScalarAsync();
            passwordHash = value is null or DBNull ? null : Convert.ToString(value);
        }

        if (string.IsNullOrWhiteSpace(passwordHash) || !BCryptHasher.Verify(request.CurrentPassword, passwordHash))
            return Problem(title: "Некорректный запрос", detail: "Текущий пароль указан неверно.", statusCode: 400);

        await using var update = new NpgsqlCommand(
            "UPDATE users SET password_hash=@passwordHash WHERE id=@id AND role='Engineer' AND is_active=TRUE",
            connection);
        update.Parameters.AddWithValue("passwordHash", BCryptHasher.HashPassword(request.NewPassword));
        update.Parameters.AddWithValue("id", engineerId);
        await update.ExecuteNonQueryAsync();

        return Ok(new { message = "Пароль успешно изменён." });
    }

    private bool TryGetEngineerId(out int engineerId)
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return int.TryParse(claim, out engineerId);
    }
}
