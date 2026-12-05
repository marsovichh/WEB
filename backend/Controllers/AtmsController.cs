using backend.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using NpgsqlTypes;

namespace backend.Controllers;

[ApiController]
[Route("api/atms")]
[Authorize]
public class AtmsController : ControllerBase
{
    private readonly NpgsqlDataSource _dataSource;

    public AtmsController(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource;
    }

    public sealed class AtmRequest
    {
        public string Number { get; set; } = "";
        public string Model { get; set; } = "";
        public string Address { get; set; } = "";
        public int ZoneId { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public int MaintenanceIntervalDays { get; set; } = 30;
    }

    public sealed class StatusRequest { public string Status { get; set; } = ""; }
    public sealed class MaintenanceSettingsRequest { public int MaintenanceIntervalDays { get; set; } }
    public sealed class LocationRequest { public double Latitude { get; set; } public double Longitude { get; set; } }
    public sealed class AtmDetailsRequest
    {
        public string Number { get; set; } = "";
        public string Model { get; set; } = "";
        public string Address { get; set; } = "";
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public bool ClearCoordinates { get; set; }
        public int MaintenanceIntervalDays { get; set; } = 30;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] bool includeDeleted = false)
    {
        if (includeDeleted && !User.IsInRole(DomainValue.AdminRole)) return Forbid();
        await using var connection = await _dataSource.OpenConnectionAsync();
        const string sql = """
            SELECT a.id, a.number, a.model, a.address, a.zone_id, a.latitude, a.longitude,
                   a.status, a.deleted_at, a.out_of_service_since, a.last_maintenance_date, a.next_maintenance_date,
                   a.maintenance_interval_days, z.name AS zone_name
            FROM atms a
            LEFT JOIN service_zones z ON z.id = a.zone_id
            WHERE (@includeDeleted OR a.deleted_at IS NULL)
            ORDER BY a.deleted_at NULLS FIRST, a.number
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("includeDeleted", includeDeleted);
        await using var reader = await command.ExecuteReaderAsync();
        var items = new List<object>();
        while (await reader.ReadAsync())
        {
            items.Add(new
            {
                id = reader.GetInt32(0), number = reader.GetString(1), model = reader.GetString(2),
                address = reader.GetString(3), zoneId = reader.IsDBNull(4) ? 0 : reader.GetInt32(4),
                latitude = reader.IsDBNull(5) ? (double?)null : reader.GetDouble(5),
                longitude = reader.IsDBNull(6) ? (double?)null : reader.GetDouble(6),
                status = reader.GetString(7),
                deletedAt = reader.IsDBNull(8) ? (DateTime?)null : reader.GetDateTime(8),
                outOfServiceSince = reader.IsDBNull(9) ? (DateTime?)null : reader.GetDateTime(9),
                lastMaintenanceDate = reader.IsDBNull(10) ? (DateTime?)null : reader.GetDateTime(10),
                nextMaintenanceDate = reader.IsDBNull(11) ? (DateTime?)null : reader.GetDateTime(11),
                maintenanceIntervalDays = reader.GetInt32(12),
                zoneName = reader.IsDBNull(13) ? "" : reader.GetString(13)
            });
        }
        return Ok(items);
    }

    [HttpPost]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Create([FromBody] AtmRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Number) || string.IsNullOrWhiteSpace(request.Model) ||
            string.IsNullOrWhiteSpace(request.Address) || request.Latitude is < -90 or > 90 ||
            request.Longitude is < -180 or > 180 || request.MaintenanceIntervalDays < 1)
        {
            return Problem(title: "Некорректный запрос", detail: "Проверьте номер, модель, адрес, координаты и интервал ТО.", statusCode: 400);
        }

        await using var connection = await _dataSource.OpenConnectionAsync();
        try
        {
            var zoneId = request.ZoneId > 0
                ? await ValidateZoneAsync(connection, request.ZoneId)
                : await GetOrCreateKazanZoneAsync(connection);

            const string sql = """
                INSERT INTO atms(number, model, address, zone_id, latitude, longitude, status,
                                 maintenance_interval_days, next_maintenance_date)
                VALUES(@number, @model, @address, @zone, @lat, @lon, 'Operational',
                       @interval, NOW() + make_interval(days => @interval))
                RETURNING id
                """;
            await using var command = new NpgsqlCommand(sql, connection);
            command.Parameters.AddWithValue("number", request.Number.Trim());
            command.Parameters.AddWithValue("model", request.Model.Trim());
            command.Parameters.AddWithValue("address", request.Address.Trim());
            command.Parameters.AddWithValue("zone", zoneId);
            command.Parameters.AddWithValue("lat", request.Latitude);
            command.Parameters.AddWithValue("lon", request.Longitude);
            command.Parameters.AddWithValue("interval", request.MaintenanceIntervalDays);
            var id = Convert.ToInt32(await command.ExecuteScalarAsync());
            return Created($"/api/atms/{id}", new { id });
        }
        catch (InvalidOperationException exception)
        {
            return Problem(title: "Некорректный запрос", detail: exception.Message, statusCode: 400);
        }
        catch (PostgresException exception) when (exception.SqlState == "23505")
        {
            return Problem(title: "Конфликт данных", detail: "Банкомат с таким номером уже существует.", statusCode: 409);
        }
    }

    private static async Task<int> ValidateZoneAsync(NpgsqlConnection connection, int zoneId)
    {
        await using var command = new NpgsqlCommand("SELECT id FROM service_zones WHERE id=@id", connection);
        command.Parameters.AddWithValue("id", zoneId);
        var value = await command.ExecuteScalarAsync();
        if (value is null || value == DBNull.Value) throw new InvalidOperationException("Указанный участок обслуживания не найден.");
        return Convert.ToInt32(value);
    }

    private static async Task<int> GetOrCreateKazanZoneAsync(NpgsqlConnection connection)
    {
        const string select = "SELECT id FROM service_zones WHERE city='Казань' AND name='Общий участок Казани' ORDER BY id LIMIT 1";
        await using (var find = new NpgsqlCommand(select, connection))
        {
            var existing = await find.ExecuteScalarAsync();
            if (existing is not null && existing != DBNull.Value) return Convert.ToInt32(existing);
        }

        const string insert = "INSERT INTO service_zones(name, city) VALUES('Общий участок Казани', 'Казань') RETURNING id";
        await using var create = new NpgsqlCommand(insert, connection);
        return Convert.ToInt32(await create.ExecuteScalarAsync());
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> SoftDelete(int id)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("UPDATE atms SET deleted_at=NOW() WHERE id=@id AND deleted_at IS NULL", connection);
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteNonQueryAsync() == 0 ? Problem(title: "Ресурс не найден", detail: "Банкомат не найден.", statusCode: 404) : NoContent();
    }

    [HttpPatch("{id:int}/restore")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Restore(int id)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("UPDATE atms SET deleted_at=NULL WHERE id=@id AND deleted_at IS NOT NULL", connection);
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteNonQueryAsync() == 0 ? Problem(title: "Ресурс не найден", detail: "Удалённый банкомат не найден.", statusCode: 404) : NoContent();
    }

    [HttpPatch("{id:int}/status")]
    [Authorize(Policy = "EngineerOnly")]
    public async Task<IActionResult> UpdateStatus(int id, [FromBody] StatusRequest request)
    {
        if (!DomainValue.IsValid<AtmStatus>(request.Status))
            return Problem(title: "Недопустимый статус", detail: "Указан неизвестный технический статус банкомата.", statusCode: 400);
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("""
            UPDATE atms SET status=@status,
                out_of_service_since=CASE WHEN @status='OutOfService' THEN COALESCE(out_of_service_since,NOW())
                                          WHEN @status='Operational' THEN NULL ELSE out_of_service_since END
            WHERE id=@id AND deleted_at IS NULL
            """, connection);
        command.Parameters.AddWithValue("status", request.Status);
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteNonQueryAsync() == 0 ? Problem(title: "Ресурс не найден", detail: "Банкомат не найден.", statusCode: 404) : NoContent();
    }

    [HttpPatch("{id:int}/location")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> UpdateLocation(int id, [FromBody] LocationRequest request)
    {
        if (request.Latitude is < -90 or > 90 || request.Longitude is < -180 or > 180)
            return Problem(title: "Некорректный запрос", detail: "Координаты находятся вне допустимого диапазона.", statusCode: 400);
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("UPDATE atms SET latitude=@lat, longitude=@lon WHERE id=@id AND deleted_at IS NULL", connection);
        command.Parameters.AddWithValue("lat", request.Latitude);
        command.Parameters.AddWithValue("lon", request.Longitude);
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteNonQueryAsync() == 0 ? Problem(title: "Ресурс не найден", detail: "Активный банкомат не найден.", statusCode: 404) : NoContent();
    }


    [HttpPatch("{id:int}/details")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> UpdateDetails(int id, [FromBody] AtmDetailsRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Number) || request.Number.Length > 50 ||
            string.IsNullOrWhiteSpace(request.Model) || request.Model.Length > 100 ||
            string.IsNullOrWhiteSpace(request.Address) || request.Address.Length > 255 ||
            (request.Latitude.HasValue != request.Longitude.HasValue) ||
            (request.Latitude.HasValue && (request.Latitude.Value is < -90 or > 90)) ||
            (request.Longitude.HasValue && (request.Longitude.Value is < -180 or > 180)) ||
            request.MaintenanceIntervalDays is < 1 or > 3650)
        {
            return Problem(title: "Некорректный запрос", detail: "Проверьте номер, модель, адрес, координаты и интервал ТО.", statusCode: 400);
        }

        await using var connection = await _dataSource.OpenConnectionAsync();
        const string sql = """
            UPDATE atms
            SET number=@number,
                model=@model,
                address=@address,
                latitude=CASE WHEN @clearCoordinates THEN NULL WHEN @latitude IS NOT NULL THEN @latitude ELSE latitude END,
                longitude=CASE WHEN @clearCoordinates THEN NULL WHEN @longitude IS NOT NULL THEN @longitude ELSE longitude END,
                maintenance_interval_days=@interval,
                next_maintenance_date=CASE
                    WHEN last_maintenance_date IS NULL THEN NOW() + make_interval(days => @interval)
                    ELSE last_maintenance_date + make_interval(days => @interval)
                END
            WHERE id=@id AND deleted_at IS NULL
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("number", request.Number.Trim());
        command.Parameters.AddWithValue("model", request.Model.Trim());
        command.Parameters.AddWithValue("address", request.Address.Trim());
        command.Parameters.Add("latitude", NpgsqlDbType.Double).Value = request.Latitude.HasValue ? request.Latitude.Value : DBNull.Value;
        command.Parameters.Add("longitude", NpgsqlDbType.Double).Value = request.Longitude.HasValue ? request.Longitude.Value : DBNull.Value;
        command.Parameters.AddWithValue("clearCoordinates", request.ClearCoordinates);
        command.Parameters.AddWithValue("interval", request.MaintenanceIntervalDays);
        command.Parameters.AddWithValue("id", id);
        try
        {
            return await command.ExecuteNonQueryAsync() == 0
                ? Problem(title: "Ресурс не найден", detail: "Активный банкомат не найден.", statusCode: 404)
                : NoContent();
        }
        catch (PostgresException exception) when (exception.SqlState == "23505")
        {
            return Problem(title: "Конфликт данных", detail: "Банкомат с таким номером уже существует.", statusCode: 409);
        }
    }

    [HttpPatch("{id:int}/maintenance-settings")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> UpdateMaintenanceSettings(int id, [FromBody] MaintenanceSettingsRequest request)
    {
        if (request.MaintenanceIntervalDays < 1)
            return Problem(title: "Некорректный запрос", detail: "Интервал ТО должен быть положительным числом.", statusCode: 400);
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("""
            UPDATE atms SET maintenance_interval_days=@interval,
                next_maintenance_date=CASE WHEN last_maintenance_date IS NULL THEN NOW() + make_interval(days => @interval)
                                           ELSE last_maintenance_date + make_interval(days => @interval) END
            WHERE id=@id AND deleted_at IS NULL
            """, connection);
        command.Parameters.AddWithValue("interval", request.MaintenanceIntervalDays);
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteNonQueryAsync() == 0 ? Problem(title: "Ресурс не найден", detail: "Активный банкомат не найден.", statusCode: 404) : NoContent();
    }

    [HttpGet("zones")]
    public async Task<IActionResult> GetZones()
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("SELECT id, name, city FROM service_zones ORDER BY city, name", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var list = new List<object>();
        while (await reader.ReadAsync()) list.Add(new { id = reader.GetInt32(0), name = reader.GetString(1), city = reader.GetString(2) });
        return Ok(list);
    }
}
