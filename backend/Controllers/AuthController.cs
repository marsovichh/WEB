using backend.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;

namespace backend.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(AuthService authService) : ControllerBase
{
    public sealed class LoginRequest { public string Login { get; set; } = ""; public string Password { get; set; } = ""; }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Login) || string.IsNullOrWhiteSpace(request.Password))
            return Problem(title: "Не заполнены учётные данные", detail: "Введите логин и пароль.", statusCode: 400);
        var result = await authService.LoginAsync(request.Login.Trim(), request.Password);
        return result == null ? Problem(title: "Ошибка аутентификации", detail: "Неверный логин или пароль.", statusCode: 401) : Ok(result);
    }
}
