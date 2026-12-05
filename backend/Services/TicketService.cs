
using backend.Models;
using Npgsql;
using NpgsqlTypes;

namespace backend.Services;

public class TicketService
{
    private readonly NpgsqlDataSource _dataSource;

    public TicketService(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource;
    }

    // SQL-запрос для получения заявок
    private const string SelectSql = """
        SELECT
            sr.id,
            sr.number,
            sr.title,
            sr.description,
            sr.status,
            rt.code,
            sr.due_date,
            sr.atm_id,
            a.address,
            sr.created_by_user_id,
            sr.assignee_user_id,
            sr.created_at
        FROM service_requests sr
        JOIN request_types rt
            ON rt.id = sr.type_id
        JOIN atms a
            ON a.id = sr.atm_id
        """;

    // Преобразование записи PostgreSQL в Ticket
    private static Ticket MapTicket(NpgsqlDataReader reader)
    {
        return new Ticket
        {
            Id = reader.GetInt32(0),
            Number = reader.GetString(1),
            Title = reader.GetString(2),
            Description = reader.GetString(3),
            Status = reader.GetString(4),
            Type = reader.GetString(5),

            DueDate = reader.IsDBNull(6)
                ? null
                : reader.GetDateTime(6),

            AtmId = reader.GetInt32(7),
            AtmAddress = reader.GetString(8),

            CreatedByUserId = reader.GetInt32(9),

            AssigneeUserId = reader.IsDBNull(10)
                ? null
                : reader.GetInt32(10),

            CreatedAt = reader.GetDateTime(11)
        };
    }

    // Получение всех заявок
    public async Task<IReadOnlyList<Ticket>> GetAllAsync()
    {
        var tickets = new List<Ticket>();

        await using var connection =
            await _dataSource.OpenConnectionAsync();

        await using var command = new NpgsqlCommand(
            SelectSql + " ORDER BY sr.created_at DESC",
            connection
        );

        await using var reader =
            await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            tickets.Add(MapTicket(reader));
        }

        return tickets;
    }

    // Получение заявки по ID
    public async Task<Ticket?> GetByIdAsync(int id)
    {
        await using var connection =
            await _dataSource.OpenConnectionAsync();

        await using var command = new NpgsqlCommand(
            SelectSql + " WHERE sr.id = @id",
            connection
        );

        command.Parameters.AddWithValue("id", id);

        await using var reader =
            await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
        {
            return null;
        }

        return MapTicket(reader);
    }

    // Создание заявки
    public async Task<Ticket?> CreateAsync(
        string title,
        int atmId,
        string description,
        string type,
        DateTime? dueDate)
    {
        await using var connection =
            await _dataSource.OpenConnectionAsync();

        const string sql = """
            WITH next_id AS (
                SELECT nextval(
                    pg_get_serial_sequence(
                        'service_requests',
                        'id'
                    )
                ) AS id
            )
            INSERT INTO service_requests (
                id,
                number,
                title,
                description,
                status,
                type_id,
                due_date,
                atm_id,
                created_by_user_id,
                assignee_user_id
            )
            SELECT
                n.id,
                'SR-' ||
                    EXTRACT(YEAR FROM CURRENT_DATE)::int ||
                    '-' ||
                    LPAD(n.id::text, 3, '0'),
                @title,
                @description,
                'New',
                rt.id,
                @dueDate,
                @atmId,
                (
                    SELECT id
                    FROM users
                    WHERE role = 'Dispatcher'
                    ORDER BY id
                    LIMIT 1
                ),
                NULL
            FROM next_id n
            CROSS JOIN request_types rt
            WHERE rt.code = @type
              AND EXISTS (
                  SELECT 1
                  FROM atms
                  WHERE id = @atmId
              )
              AND EXISTS (
                  SELECT 1
                  FROM users
                  WHERE role = 'Dispatcher'
              )
            RETURNING id;
            """;

        DateTime? normalizedDueDate = dueDate.HasValue
            ? dueDate.Value.Kind switch
            {
                DateTimeKind.Utc => dueDate.Value,
                DateTimeKind.Local =>
                    dueDate.Value.ToUniversalTime(),
                _ => DateTime.SpecifyKind(
                    dueDate.Value,
                    DateTimeKind.Utc
                )
            }
            : null;

        await using var command =
            new NpgsqlCommand(sql, connection);

        command.Parameters.AddWithValue("title", title);
        command.Parameters.AddWithValue(
            "description",
            description
        );
        command.Parameters.AddWithValue("type", type);
        command.Parameters.AddWithValue("atmId", atmId);

        command.Parameters.AddWithValue(
            "dueDate",
            NpgsqlDbType.TimestampTz,
            (object?)normalizedDueDate ?? DBNull.Value
        );

        var result = await command.ExecuteScalarAsync();

        if (result == null || result == DBNull.Value)
        {
            return null;
        }

        int createdId = Convert.ToInt32(result);

        return await GetByIdAsync(createdId);
    }

    // Назначение исполнителя
    public async Task<bool> AssignAsync(
        int id,
        int assigneeUserId)
    {
        await using var connection =
            await _dataSource.OpenConnectionAsync();

        const string sql = """
            UPDATE service_requests
            SET assignee_user_id = @assigneeUserId
            WHERE id = @id
              AND EXISTS (
                  SELECT 1
                  FROM users
                  WHERE users.id = @assigneeUserId
              );
            """;

        await using var command =
            new NpgsqlCommand(sql, connection);

        command.Parameters.AddWithValue("id", id);

        command.Parameters.AddWithValue(
            "assigneeUserId",
            assigneeUserId
        );

        int affected = await command.ExecuteNonQueryAsync();

        return affected > 0;
    }

    public enum ChangeStatusResultCode
    {
        Ok,
        NotFound,
        InvalidStatus,
        NeedAssignee
    }

    // Изменение статуса заявки
    public async Task<(
        ChangeStatusResultCode code,
        Ticket? ticket
    )> ChangeStatusAsync(int id, string newStatus)
    {
        var ticket = await GetByIdAsync(id);

        if (ticket == null)
        {
            return (
                ChangeStatusResultCode.NotFound,
                null
            );
        }

        var allowedStatuses = new[]
        {
            "New",
            "InProgress",
            "Closed",
            "Cancelled"
        };

        if (!allowedStatuses.Contains(newStatus))
        {
            return (
                ChangeStatusResultCode.InvalidStatus,
                ticket
            );
        }

        if (
            newStatus == "InProgress" &&
            ticket.AssigneeUserId == null
        )
        {
            return (
                ChangeStatusResultCode.NeedAssignee,
                ticket
            );
        }

        await using var connection =
            await _dataSource.OpenConnectionAsync();

        const string sql = """
            UPDATE service_requests
            SET status = @status
            WHERE id = @id;
            """;

        await using var command =
            new NpgsqlCommand(sql, connection);

        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("status", newStatus);

        await command.ExecuteNonQueryAsync();

        ticket.Status = newStatus;

        return (
            ChangeStatusResultCode.Ok,
            ticket
        );
    }
}
