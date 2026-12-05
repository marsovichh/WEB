
using backend.Services;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

const string FrontendCorsPolicy = "Frontend";

// Контроллеры
builder.Services.AddControllers();

// Swagger
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// CORS для Vue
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

// Подключение PostgreSQL
var connectionString =
    builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException(
        "Не найдена строка подключения DefaultConnection"
    );

builder.Services.AddSingleton<NpgsqlDataSource>(
    _ => NpgsqlDataSource.Create(connectionString)
);

// Регистрация сервисов
builder.Services.AddSingleton<IAppInfoService, AppInfoService>();

// TicketService теперь работает с PostgreSQL
builder.Services.AddScoped<TicketService>();

var app = builder.Build();

// Обработка исключений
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

        context.Response.StatusCode = 500;
        context.Response.ContentType = "application/json";

        await context.Response.WriteAsJsonAsync(new
        {
            error = "Внутренняя ошибка сервера",
            message = "Попробуйте позже"
        });
    });
});

// Swagger
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// CORS
app.UseCors(FrontendCorsPolicy);

// Маршруты
app.MapControllers();

// Проверка Backend
app.MapGet("/health", () =>
{
    return Results.Ok(new
    {
        status = "ok",
        timestamp = DateTime.UtcNow
    });
});

// Проверка подключения PostgreSQL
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
        catch
        {
            return Results.Problem(
                statusCode: 503,
                title: "PostgreSQL недоступен"
            );
        }
    }
);

// Информация о приложении
app.MapGet("/info", (IAppInfoService infoService) =>
{
    return Results.Ok(new
    {
        app = infoService.GetAppName(),
        environment = infoService.GetEnvironment(),
        version = infoService.GetVersion()
    });
});

app.Run();
