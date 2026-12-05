using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using BCryptHasher = global::BCrypt.Net.BCrypt;

namespace backend.Controllers;

[ApiController]
[Route("api/users")]
[Authorize(Policy = "AdminOnly")]
public class UsersController : ControllerBase
{
    private readonly NpgsqlDataSource _dataSource;

    public UsersController(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource;
    }

    public sealed class CreateEngineerRequest
    {
        public string Login { get; set; } = "";
        public string FullName { get; set; } = "";
        public string Password { get; set; } = "";
    }

    public sealed class UpdateEngineerRequest
    {
        public string Login { get; set; } = "";
        public string FullName { get; set; } = "";
        // Пустой пароль означает, что текущий пароль нужно оставить без изменений.
        public string? Password { get; set; }
    }

    /// <summary>
    /// Возвращает список инженеров вместе с агрегированной статистикой по заявкам.
    /// Записи деактивированных инженеров сохраняются для просмотра истории.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        const string sql = """
            SELECT u.id, u.login, u.full_name, u.role, u.created_at, u.is_active,
                   COUNT(sr.id) FILTER (
                       WHERE sr.assignee_user_id = u.id OR sr.completed_by_user_id = u.id
                   ) AS total_tickets,
                   COUNT(sr.id) FILTER (
                       WHERE COALESCE(sr.completed_by_user_id, sr.assignee_user_id) = u.id
                         AND sr.status = 'Closed'
                   ) AS completed_tickets,
                   COUNT(sr.id) FILTER (
                       WHERE sr.assignee_user_id = u.id AND sr.status IN ('New','InProgress')
                   ) AS active_tickets,
                   COUNT(sr.id) FILTER (
                       WHERE sr.assignee_user_id = u.id AND sr.status = 'New'
                   ) AS new_tickets,
                   COUNT(sr.id) FILTER (
                       WHERE sr.assignee_user_id = u.id AND sr.status = 'InProgress'
                   ) AS in_progress_tickets,
                   COUNT(sr.id) FILTER (
                       WHERE COALESCE(sr.completed_by_user_id, sr.assignee_user_id) = u.id
                         AND sr.status = 'Cancelled'
                   ) AS cancelled_tickets,
                   COUNT(sr.id) FILTER (
                       WHERE sr.assignee_user_id = u.id
                         AND sr.status IN ('New','InProgress')
                         AND sr.due_date IS NOT NULL AND sr.due_date < NOW()
                   ) AS overdue_tickets,
                   AVG(EXTRACT(EPOCH FROM (sr.completed_at - COALESCE(sr.assigned_at, sr.created_at))) / 60.0)
                       FILTER (
                           WHERE COALESCE(sr.completed_by_user_id, sr.assignee_user_id) = u.id
                             AND sr.status = 'Closed' AND sr.completed_at IS NOT NULL
                       ) AS average_completion_minutes
            FROM users u
            LEFT JOIN service_requests sr
                ON sr.assignee_user_id = u.id OR sr.completed_by_user_id = u.id
            WHERE u.role = 'Engineer'
            GROUP BY u.id, u.login, u.full_name, u.role, u.created_at, u.is_active
            ORDER BY u.is_active DESC, u.full_name
            """;

        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<object>();
        while (await reader.ReadAsync())
        {
            rows.Add(new
            {
                id = reader.GetInt32(0),
                login = reader.GetString(1),
                fullName = reader.GetString(2),
                role = reader.GetString(3),
                createdAt = reader.IsDBNull(4) ? (DateTime?)null : reader.GetDateTime(4),
                isActive = reader.GetBoolean(5),
                totalTickets = reader.GetInt64(6),
                completedTickets = reader.GetInt64(7),
                activeTickets = reader.GetInt64(8),
                newTickets = reader.GetInt64(9),
                inProgressTickets = reader.GetInt64(10),
                cancelledTickets = reader.GetInt64(11),
                overdueTickets = reader.GetInt64(12),
                averageCompletionMinutes = reader.IsDBNull(13) ? (double?)null : Convert.ToDouble(reader.GetValue(13))
            });
        }

        return Ok(rows);
    }

    [HttpPost("engineers")]
    public async Task<IActionResult> CreateEngineer([FromBody] CreateEngineerRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Login) || request.Login.Trim().Length > 50 ||
            string.IsNullOrWhiteSpace(request.FullName) || request.FullName.Trim().Length > 100 ||
            string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8)
        {
            return Problem(title: "Некорректный запрос", detail: "Укажите логин, ФИО и пароль длиной не менее 8 символов.", statusCode: 400);
        }

        await using var connection = await _dataSource.OpenConnectionAsync();
        const string sql = """
            INSERT INTO users(login, full_name, role, password_hash, is_active)
            VALUES (@login, @fullName, 'Engineer', @passwordHash, TRUE)
            RETURNING id
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("login", request.Login.Trim());
        command.Parameters.AddWithValue("fullName", request.FullName.Trim());
        command.Parameters.AddWithValue("passwordHash", BCryptHasher.HashPassword(request.Password));

        try
        {
            var id = Convert.ToInt32(await command.ExecuteScalarAsync());
            return Created($"/api/users/{id}", new { id, login = request.Login.Trim(), fullName = request.FullName.Trim(), role = "Engineer", isActive = true });
        }
        catch (PostgresException exception) when (exception.SqlState == "23505")
        {
            return Problem(title: "Конфликт данных", detail: "Пользователь с таким логином уже существует.", statusCode: 409);
        }
    }

    [HttpPatch("{id:int}")]
    public async Task<IActionResult> UpdateEngineer(int id, [FromBody] UpdateEngineerRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Login) || request.Login.Trim().Length > 50 ||
            string.IsNullOrWhiteSpace(request.FullName) || request.FullName.Trim().Length > 100)
        {
            return Problem(title: "Некорректный запрос", detail: "Укажите корректные логин и ФИО инженера.", statusCode: 400);
        }

        if (!string.IsNullOrWhiteSpace(request.Password) && request.Password.Length < 8)
            return Problem(title: "Некорректный запрос", detail: "Новый пароль должен содержать не менее 8 символов.", statusCode: 400);

        await using var connection = await _dataSource.OpenConnectionAsync();
        var hasNewPassword = !string.IsNullOrWhiteSpace(request.Password);
        var sql = hasNewPassword
            ? "UPDATE users SET login=@login, full_name=@fullName, password_hash=@passwordHash WHERE id=@id AND role='Engineer'"
            : "UPDATE users SET login=@login, full_name=@fullName WHERE id=@id AND role='Engineer'";
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("login", request.Login.Trim());
        command.Parameters.AddWithValue("fullName", request.FullName.Trim());
        command.Parameters.AddWithValue("id", id);
        if (hasNewPassword)
            command.Parameters.AddWithValue("passwordHash", BCryptHasher.HashPassword(request.Password!));

        try
        {
            var affected = await command.ExecuteNonQueryAsync();
            return affected == 0 ? Problem(title: "Ресурс не найден", detail: "Инженер не найден.", statusCode: 404) : NoContent();
        }
        catch (PostgresException exception) when (exception.SqlState == "23505")
        {
            return Problem(title: "Конфликт данных", detail: "Этот логин уже используется другим пользователем.", statusCode: 409);
        }
    }

    /// <summary>
    /// Мягкое удаление: учётная запись деактивируется, но заявки и статистика сохраняются.
    /// Сначала необходимо переназначить все активные заявки инженера.
    /// </summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeactivateEngineer(int id)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        await using (var lockCommand = new NpgsqlCommand(
            "SELECT id FROM users WHERE id=@id AND role='Engineer' FOR UPDATE", connection, transaction))
        {
            lockCommand.Parameters.AddWithValue("id", id);
            var found = await lockCommand.ExecuteScalarAsync();
            if (found is null || found == DBNull.Value)
                return Problem(title: "Ресурс не найден", detail: "Инженер не найден.", statusCode: 404);
        }

        await using (var activeCommand = new NpgsqlCommand(
            "SELECT COUNT(*) FROM service_requests WHERE assignee_user_id=@id AND status IN ('New','InProgress')",
            connection, transaction))
        {
            activeCommand.Parameters.AddWithValue("id", id);
            var activeCount = Convert.ToInt64(await activeCommand.ExecuteScalarAsync());
            if (activeCount > 0)
                return Problem(title: "Конфликт данных", detail: $"Нельзя удалить инженера: у него осталось активных заявок — {activeCount}. Сначала переназначьте или завершите их.", statusCode: 409);
        }

        await using (var deactivateCommand = new NpgsqlCommand(
            "UPDATE users SET is_active=FALSE WHERE id=@id AND role='Engineer'", connection, transaction))
        {
            deactivateCommand.Parameters.AddWithValue("id", id);
            await deactivateCommand.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
        return NoContent();
    }

    [HttpPatch("{id:int}/restore")]
    public async Task<IActionResult> RestoreEngineer(int id)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            "UPDATE users SET is_active=TRUE WHERE id=@id AND role='Engineer' AND is_active=FALSE", connection);
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteNonQueryAsync() == 0
            ? Problem(title: "Ресурс не найден", detail: "Неактивный инженер не найден.", statusCode: 404)
            : NoContent();
    }
}
