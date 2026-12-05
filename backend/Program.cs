
using System.Text;
using backend.Services;
using backend.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

// --------------------------------------------------
// 1. Контроллеры и Swagger
// --------------------------------------------------

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    // Авторизация через JWT в Swagger UI
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "Введите JWT-токен, полученный через POST /api/auth/login. Префикс Bearer добавляется автоматически.",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

// --------------------------------------------------
// 2. CORS для Vue.js
// --------------------------------------------------

const string FrontendCorsPolicy = "Frontend";

builder.Services.AddCors(options =>
{
    options.AddPolicy(FrontendCorsPolicy, policy =>
    {
        policy
            .WithOrigins(
                "http://localhost:5173",
                "http://127.0.0.1:5173"
            )
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

// --------------------------------------------------
// 3. Подключение PostgreSQL
// --------------------------------------------------

var connectionString =
    builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException(
        "Не найдена строка подключения DefaultConnection."
    );

builder.Services.AddSingleton<NpgsqlDataSource>(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddDbContext<AtmDbContext>(options => options.UseNpgsql(connectionString));

// --------------------------------------------------
// 4. Настройка JWT
// --------------------------------------------------

var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException(
        "Не задан Jwt:Key. Установите секрет через User Secrets или переменную окружения."
    );

if (Encoding.UTF8.GetByteCount(jwtKey) < 32)
{
    throw new InvalidOperationException(
        "Ключ JWT должен содержать не менее 32 байт."
    );
}

var jwtIssuer = builder.Configuration["Jwt:Issuer"];
var jwtAudience = builder.Configuration["Jwt:Audience"];

builder.Services
    .AddAuthentication(
        JwtBearerDefaults.AuthenticationScheme
    )
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtIssuer,

                ValidateAudience = true,
                ValidAudience = jwtAudience,

                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,

                IssuerSigningKey =
                    new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(jwtKey)
                    ),

                ClockSkew = TimeSpan.FromSeconds(30),

                RoleClaimType =
                    System.Security.Claims.ClaimTypes.Role,

                NameClaimType =
                    System.Security.Claims.ClaimTypes.Name
            };
    });

// --------------------------------------------------
// 5. Политики авторизации
// --------------------------------------------------

builder.Services.AddAuthorization(options =>
{
    // Только администратор
    options.AddPolicy("AdminOnly", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireRole("Admin");
    });

    // Только инженер
    options.AddPolicy("EngineerOnly", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireRole("Engineer");
    });
});

// --------------------------------------------------
// 6. Регистрация сервисов приложения
// --------------------------------------------------

builder.Services.AddSingleton<
    IAppInfoService,
    AppInfoService
>();

builder.Services.AddScoped<ITicketService, TicketService>();
builder.Services.AddScoped<AuthService>();

// --------------------------------------------------
// 7. Создание приложения
// --------------------------------------------------

var app = builder.Build();

// --------------------------------------------------
// 8. Обработка исключений
// --------------------------------------------------

app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var exception = context.Features
            .Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerPathFeature>()
            ?.Error;

        if (exception != null)
        {
            app.Logger.LogError(
                exception,
                "Ошибка сервера"
            );
        }

        context.Response.StatusCode =
            StatusCodes.Status500InternalServerError;

        context.Response.ContentType = "application/problem+json";
        var problem = new Microsoft.AspNetCore.Mvc.ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "Внутренняя ошибка сервера",
            Detail = "При обработке запроса произошла непредвиденная ошибка.",
            Instance = context.Request.Path
        };
        await context.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(problem));
    });
});

// --------------------------------------------------
// 9. Swagger
// --------------------------------------------------

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// --------------------------------------------------
// 10. Middleware
// --------------------------------------------------

app.UseCors(FrontendCorsPolicy);

app.UseAuthentication();

app.UseAuthorization();

// --------------------------------------------------
// 11. Контроллеры
// --------------------------------------------------

app.MapControllers();

// --------------------------------------------------
// 12. Проверка работоспособности сервера
// --------------------------------------------------

app.MapGet("/health", () =>
{
    return Results.Ok(new
    {
        status = "ok",
        timestamp = DateTime.UtcNow
    });
});

// --------------------------------------------------
// 13. Проверка подключения к PostgreSQL
// --------------------------------------------------

app.MapGet(
    "/health/database",
    async (NpgsqlDataSource dataSource) =>
    {
        try
        {
            await using var connection =
                await dataSource.OpenConnectionAsync();

            await using var command =
                new NpgsqlCommand("SELECT 1", connection);

            await command.ExecuteScalarAsync();

            return Results.Ok(new
            {
                status = "ok",
                database = "connected"
            });
        }
        catch (Exception ex)
        {
            app.Logger.LogError(
                ex,
                "Ошибка подключения к PostgreSQL"
            );

            return Results.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title : "PostgreSQL недоступен"
            );
        }
    }
);

// --------------------------------------------------
// 14. Информация о приложении
// --------------------------------------------------

app.MapGet(
    "/info",
    (IAppInfoService infoService) =>
    {
        return Results.Ok(new
        {
            app = infoService.GetAppName(),
            environment = infoService.GetEnvironment(),
            version = infoService.GetVersion()
        });
    }
);

// --------------------------------------------------
// 15. Создание администратора при первом запуске
// --------------------------------------------------

using (var scope = app.Services.CreateScope())
{
    var authService =
        scope.ServiceProvider.GetRequiredService<AuthService>();

    await authService.EnsureBootstrapAdminAsync();
}

// --------------------------------------------------
// 16. Запуск приложения
// --------------------------------------------------

app.Run();
