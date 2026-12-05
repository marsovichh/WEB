using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using System.IdentityModel.Tokens.Jwt;
using BCryptHasher = global::BCrypt.Net.BCrypt;

namespace backend.Services
{
    public class AuthService
    {
        private readonly NpgsqlDataSource dataSource;
        private readonly IConfiguration configuration;

        public AuthService(NpgsqlDataSource dataSource, IConfiguration configuration)
        {
            this.dataSource = dataSource;
            this.configuration = configuration;
        }

        public async Task EnsureBootstrapAdminAsync()
        {
            var login = configuration["BootstrapAdmin:Login"] ?? "admin";
            var password = configuration["BootstrapAdmin:Password"]
                ?? throw new InvalidOperationException("Не задан BootstrapAdmin:Password. Установите пароль администратора через User Secrets или переменную окружения.");
            var fullName = configuration["BootstrapAdmin:FullName"] ?? "Системный администратор";

            await using var connection = await dataSource.OpenConnectionAsync();
            await using var checkCommand = new NpgsqlCommand(
                "SELECT EXISTS(SELECT 1 FROM users WHERE role = 'Admin' AND password_hash IS NOT NULL AND is_active = TRUE)",
                connection);

            var adminExists = (bool)(await checkCommand.ExecuteScalarAsync() ?? false);
            if (adminExists)
                return;

            await using var insertCommand = new NpgsqlCommand(
                "INSERT INTO users(login, full_name, role, password_hash, is_active) " +
                "VALUES(@login, @name, 'Admin', @hash, TRUE) " +
                "ON CONFLICT(login) DO UPDATE SET role = 'Admin', password_hash = EXCLUDED.password_hash, is_active = TRUE",
                connection);

            insertCommand.Parameters.AddWithValue("login", login);
            insertCommand.Parameters.AddWithValue("name", fullName);
            insertCommand.Parameters.AddWithValue("hash", BCryptHasher.HashPassword(password));
            await insertCommand.ExecuteNonQueryAsync();
        }

        public async Task<object?> LoginAsync(string login, string password)
        {
            await using var connection = await dataSource.OpenConnectionAsync();
            const string sql = "SELECT id, login, full_name, role, password_hash FROM users WHERE login = @login AND is_active = TRUE LIMIT 1";

            await using var command = new NpgsqlCommand(sql, connection);
            command.Parameters.AddWithValue("login", login);

            await using var reader = await command.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return null;

            var id = reader.GetInt32(0);
            var userLogin = reader.GetString(1);
            var fullName = reader.GetString(2);
            var role = reader.GetString(3);
            var passwordHash = reader.IsDBNull(4) ? null : reader.GetString(4);

            if (string.IsNullOrWhiteSpace(passwordHash))
                return null;

            bool passwordIsValid;
            try
            {
                passwordIsValid = BCryptHasher.Verify(password, passwordHash);
            }
            catch
            {
                passwordIsValid = false;
            }

            if (!passwordIsValid)
                return null;

            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, id.ToString()),
                new Claim(ClaimTypes.Name, userLogin),
                new Claim(ClaimTypes.Role, role),
                new Claim("fullName", fullName)
            };

            var keyText = configuration["Jwt:Key"]
                ?? throw new InvalidOperationException("Не задан Jwt:Key в appsettings.json");

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(keyText));
            var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var expiresMinutes = configuration.GetValue<int>("Jwt:ExpiresMinutes");
            if (expiresMinutes <= 0)
                expiresMinutes = 60;

            var token = new JwtSecurityToken(
                issuer: configuration["Jwt:Issuer"],
                audience: configuration["Jwt:Audience"],
                claims: claims,
                notBefore: DateTime.UtcNow,
                expires: DateTime.UtcNow.AddMinutes(expiresMinutes),
                signingCredentials: credentials);

            return new
            {
                token = new JwtSecurityTokenHandler().WriteToken(token),
                user = new { id, login = userLogin, fullName, role },
                expiresIn = expiresMinutes * 60
            };
        }
    }
}
