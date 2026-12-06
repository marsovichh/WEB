using backend.Models;
using Npgsql;
using NpgsqlTypes;

namespace backend.Services;

public class TicketService : ITicketService
{
    private readonly NpgsqlDataSource _dataSource;
    private const int WorkdayStartHour = 9;
    private const int WorkdayEndHour = 18;

    private const string SelectSql = """
        SELECT sr.id, sr.number, sr.title, sr.description, sr.status, rt.code,
               sr.due_date, sr.atm_id, a.address, sr.created_by_user_id,
               sr.assignee_user_id, sr.created_at, ft.id, ft.name, sr.repair_minutes
        FROM service_requests sr
        JOIN request_types rt ON rt.id=sr.type_id
        JOIN fault_types ft ON ft.id=sr.fault_type_id
        JOIN atms a ON a.id=sr.atm_id
        """;

    public TicketService(NpgsqlDataSource dataSource) => _dataSource = dataSource;

    private static Ticket Map(NpgsqlDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        Number = reader.GetString(1),
        Title = reader.GetString(2),
        Description = reader.GetString(3),
        Status = reader.GetString(4),
        Type = reader.GetString(5),
        DueDate = reader.IsDBNull(6) ? null : reader.GetDateTime(6),
        AtmId = reader.GetInt32(7),
        AtmAddress = reader.GetString(8),
        CreatedByUserId = reader.GetInt32(9),
        AssigneeUserId = reader.IsDBNull(10) ? null : reader.GetInt32(10),
        CreatedAt = reader.GetDateTime(11),
        FaultTypeId = reader.GetInt32(12),
        FaultType = reader.GetString(13),
        RepairMinutes = reader.GetInt32(14)
    };

    public async Task<IReadOnlyList<object>> GetFaultTypesAsync(string? requestType = null)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        const string sql = """
            SELECT ft.id, ft.code, ft.name, rt.code, ft.standard_repair_minutes
            FROM fault_types ft
            JOIN request_types rt ON rt.id=ft.request_type_id
            WHERE ft.is_active=TRUE AND (@requestType IS NULL OR rt.code=@requestType)
            ORDER BY rt.id, ft.name
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.Add("requestType", NpgsqlDbType.Text).Value =
             (object?)requestType ?? DBNull.Value;
        await using var reader = await command.ExecuteReaderAsync();
        var result = new List<object>();
        while (await reader.ReadAsync())
            result.Add(new { id = reader.GetInt32(0), code = reader.GetString(1), name = reader.GetString(2),
                requestType = reader.GetString(3), standardRepairMinutes = reader.GetInt32(4) });
        return result;
    }

    public async Task<object?> GetScheduleEstimateAsync(int faultTypeId)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("""
            SELECT standard_repair_minutes
            FROM fault_types
            WHERE id=@id AND is_active=TRUE
            """, connection);
        command.Parameters.AddWithValue("id", faultTypeId);
        var value = await command.ExecuteScalarAsync();
        if (value is null or DBNull) return null;
        var minutes = Convert.ToInt32(value);
        var createdAt = DateTimeOffset.UtcNow;
        var dueDate = CalculateDueDate(createdAt, minutes);
        return new { createdAt, dueDate, repairMinutes = minutes, workdayStart = "09:00",
            workdayEnd = "18:00", timeZone = "Europe/Moscow" };
    }

    public async Task<IReadOnlyList<Ticket>> GetAllAsync(int? engineerId = null)
    {
        var list = new List<Ticket>();
        await using var connection = await _dataSource.OpenConnectionAsync();
        var sql = SelectSql + " WHERE 1=1" +
                  (engineerId.HasValue ? " AND sr.assignee_user_id=@engineerId" : "") +
                  " ORDER BY sr.created_at DESC";
        await using var command = new NpgsqlCommand(sql, connection);
        if (engineerId.HasValue) command.Parameters.AddWithValue("engineerId", engineerId.Value);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) list.Add(Map(reader));
        return list;
    }

    public async Task<Ticket?> GetByIdAsync(int id, int? engineerId = null)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        var sql = SelectSql + " WHERE sr.id=@id" +
                  (engineerId.HasValue ? " AND sr.assignee_user_id=@engineerId" : "");
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        if (engineerId.HasValue) command.Parameters.AddWithValue("engineerId", engineerId.Value);
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? Map(reader) : null;
    }

    public async Task<Ticket?> CreateAsync(string title, int atmId, string description, string type,
        int createdByUserId, int faultTypeId)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        int repairMinutes;
        await using (var normCommand = new NpgsqlCommand("""
            SELECT standard_repair_minutes
            FROM fault_types ft
            JOIN request_types rt ON rt.id=ft.request_type_id
            WHERE ft.id=@faultTypeId AND ft.is_active=TRUE AND rt.code=@type
            """, connection))
        {
            normCommand.Parameters.AddWithValue("faultTypeId", faultTypeId);
            normCommand.Parameters.AddWithValue("type", type);
            var norm = await normCommand.ExecuteScalarAsync();
            if (norm is null or DBNull) return null;
            repairMinutes = Convert.ToInt32(norm);
        }

        var createdAt = DateTimeOffset.UtcNow;
        var dueDate = CalculateDueDate(createdAt, repairMinutes);
        const string sql = """
            WITH new_id AS (SELECT nextval(pg_get_serial_sequence('service_requests','id')) AS id)
            INSERT INTO service_requests(id, number, title, description, status, type_id, fault_type_id,
                                         due_date, atm_id, created_by_user_id, repair_minutes, created_at)
            SELECT n.id,
                   'SR-' || EXTRACT(YEAR FROM (NOW() AT TIME ZONE 'Europe/Moscow'))::int || '-' || LPAD(n.id::text,3,'0'),
                   @title, @description, 'New', rt.id, ft.id,
                   @dueDate, @atmId, @createdBy, @repairMinutes, @createdAt
            FROM new_id n
            JOIN request_types rt ON rt.code=@type
            JOIN fault_types ft ON ft.id=@faultTypeId AND ft.request_type_id=rt.id AND ft.is_active=TRUE
            WHERE EXISTS(SELECT 1 FROM atms WHERE id=@atmId AND deleted_at IS NULL)
              AND EXISTS(SELECT 1 FROM users WHERE id=@createdBy AND role='Admin' AND is_active=TRUE)
            RETURNING id
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("title", title.Trim());
        command.Parameters.AddWithValue("description", description.Trim());
        command.Parameters.AddWithValue("type", type);
        command.Parameters.AddWithValue("faultTypeId", faultTypeId);
        command.Parameters.AddWithValue("atmId", atmId);
        command.Parameters.AddWithValue("createdBy", createdByUserId);
        command.Parameters.AddWithValue("repairMinutes", repairMinutes);
        command.Parameters.AddWithValue("createdAt", NpgsqlDbType.TimestampTz, createdAt.UtcDateTime);
        command.Parameters.AddWithValue("dueDate", NpgsqlDbType.TimestampTz, dueDate.UtcDateTime);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? null : await GetByIdAsync(Convert.ToInt32(result));
    }

    public async Task<bool> AssignAsync(int id, int engineerId)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var engineer = new NpgsqlCommand(
            "SELECT id FROM users WHERE id=@engineer AND role='Engineer' AND is_active=TRUE FOR KEY SHARE",
            connection, transaction))
        {
            engineer.Parameters.AddWithValue("engineer", engineerId);
            var exists = await engineer.ExecuteScalarAsync();
            if (exists is null or DBNull) return false;
        }
        await using var command = new NpgsqlCommand("""
            UPDATE service_requests
            SET assignee_user_id=@engineer, assigned_at=NOW()
            WHERE id=@id AND status IN ('New','InProgress')
            """, connection, transaction);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("engineer", engineerId);
        var updated = await command.ExecuteNonQueryAsync();
        await transaction.CommitAsync();
        return updated > 0;
    }

    public async Task<(TicketStatusChangeResult code, Ticket? ticket)> ChangeStatusAsync(int id, string status, int engineerId)
    {
        if (!DomainValue.IsValid<TicketStatus>(status))
            return (TicketStatusChangeResult.InvalidStatus, null);
        var requestedStatus = Enum.Parse<TicketStatus>(status, ignoreCase: false);

        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var activeEngineer = new NpgsqlCommand(
            "SELECT EXISTS(SELECT 1 FROM users WHERE id=@engineer AND role='Engineer' AND is_active=TRUE)",
            connection, transaction))
        {
            activeEngineer.Parameters.AddWithValue("engineer", engineerId);
            if (!(bool)(await activeEngineer.ExecuteScalarAsync() ?? false))
                return (TicketStatusChangeResult.NotAssignedToEngineer, null);
        }

        int? assignee;
        int atmId;
        await using (var find = new NpgsqlCommand("""
            SELECT assignee_user_id, atm_id FROM service_requests WHERE id=@id FOR UPDATE
            """, connection, transaction))
        {
            find.Parameters.AddWithValue("id", id);
            await using var reader = await find.ExecuteReaderAsync();
            if (!await reader.ReadAsync()) return (TicketStatusChangeResult.NotFound, null);
            assignee = reader.IsDBNull(0) ? null : reader.GetInt32(0);
            atmId = reader.GetInt32(1);
        }

        if (requestedStatus == TicketStatus.InProgress && assignee is null)
            return (TicketStatusChangeResult.NeedAssignee, null);
        if (assignee != engineerId)
            return (TicketStatusChangeResult.NotAssignedToEngineer, null);

        await using (var update = new NpgsqlCommand("""
            UPDATE service_requests
            SET status=@status,
                completed_at=CASE WHEN @status='Closed' THEN NOW() WHEN @status='Cancelled' THEN NULL ELSE completed_at END,
                completed_by_user_id=CASE WHEN @status='Closed' THEN @engineerId WHEN @status='Cancelled' THEN NULL ELSE completed_by_user_id END
            WHERE id=@id
            """, connection, transaction))
        {
            update.Parameters.AddWithValue("status", status);
            update.Parameters.AddWithValue("engineerId", engineerId);
            update.Parameters.AddWithValue("id", id);
            await update.ExecuteNonQueryAsync();
        }

        if (requestedStatus == TicketStatus.Closed)
        {
            await using var atm = new NpgsqlCommand("""
                UPDATE atms SET status='Operational', out_of_service_since=NULL,
                    last_maintenance_date=NOW(),
                    next_maintenance_date=NOW() + make_interval(days => maintenance_interval_days)
                WHERE id=@atmId
                """, connection, transaction);
            atm.Parameters.AddWithValue("atmId", atmId);
            await atm.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
        return (TicketStatusChangeResult.Ok, await GetByIdAsync(id, engineerId));
    }

    private static DateTimeOffset CalculateDueDate(DateTimeOffset createdAtUtc, int repairMinutes)
    {
        var timeZone = GetMoscowTimeZone();
        var local = TimeZoneInfo.ConvertTime(createdAtUtc, timeZone).DateTime;
        var remainingMinutes = repairMinutes;
        local = MoveToWorkingTime(local);
        while (remainingMinutes > 0)
        {
            var endOfWorkday = local.Date.AddHours(WorkdayEndHour);
            var availableMinutes = (int)Math.Floor((endOfWorkday - local).TotalMinutes);
            if (remainingMinutes <= availableMinutes)
            {
                local = local.AddMinutes(remainingMinutes);
                remainingMinutes = 0;
            }
            else
            {
                remainingMinutes -= Math.Max(availableMinutes, 0);
                local = NextWorkingDay(local.Date).AddHours(WorkdayStartHour);
            }
        }
        var unspecifiedLocal = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(unspecifiedLocal, timeZone), TimeSpan.Zero);
    }

    private static DateTime MoveToWorkingTime(DateTime local)
    {
        if (local.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            return NextWorkingDay(local.Date).AddHours(WorkdayStartHour);
        if (local.TimeOfDay < TimeSpan.FromHours(WorkdayStartHour))
            return local.Date.AddHours(WorkdayStartHour);
        if (local.TimeOfDay >= TimeSpan.FromHours(WorkdayEndHour))
            return NextWorkingDay(local.Date).AddHours(WorkdayStartHour);
        return local;
    }

    private static DateTime NextWorkingDay(DateTime date)
    {
        var next = date.AddDays(1);
        while (next.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) next = next.AddDays(1);
        return next;
    }

    private static TimeZoneInfo GetMoscowTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Russian Standard Time"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("Europe/Moscow"); }
        catch (InvalidTimeZoneException) { return TimeZoneInfo.FindSystemTimeZoneById("Europe/Moscow"); }
    }
}
