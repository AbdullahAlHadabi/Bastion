using Bastion.Interfaces;
using Bastion.Models;
using Bastion.Services;
using Microsoft.AspNetCore.Mvc;
using System.Text.RegularExpressions;

namespace Bastion.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly IRepository<LoginAttempt> _attemptRepo;

    public AuthController(IAuthService authService, IRepository<LoginAttempt> attemptRepo)
    {
        _authService = authService;
        _attemptRepo = attemptRepo;
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        if (ContainsSqlInjection(request.Username) || ContainsSqlInjection(request.Password))
            return BadRequest(new { message = "Invalid input detected." });

        var result = await _authService.RegisterAsync(request.Username, request.Password);
        if (result.Success)
            return Created(string.Empty, new { message = result.Message });
        return Conflict(new { message = result.Message });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        if (ContainsSqlInjection(request.Username) || ContainsSqlInjection(request.Password))
            return BadRequest(new { message = "Invalid input detected." });

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (Request.Headers.TryGetValue("X-Forwarded-For", out var forwardedFor))
            ip = forwardedFor.ToString().Split(',')[0].Trim();

        var result = await _authService.LoginAsync(request.Username, request.Password, ip);
        if (result.Success)
            return Ok(new { token = result.Token, message = result.Message });
        return Unauthorized(new { message = result.Message });
    }

    [HttpGet("attempts")]
    public async Task<IActionResult> GetAttempts()
    {
        var attempts = await _authService.GetAttemptsAsync(100);
        return Ok(attempts);
    }

    [HttpGet("active-sessions")]
    public async Task<IActionResult> GetActiveSessions()
    {
        var sessions = await _authService.GetActiveSessionsAsync();
        return Ok(sessions);
    }

    private static bool ContainsSqlInjection(string input)
    {
        if (string.IsNullOrEmpty(input)) return false;

        if (Regex.IsMatch(input, @"(\b(OR|AND)\b\s*['""]?\d+['""]?\s*[=<>!]+\s*['""]?\d+['""]?)", RegexOptions.IgnoreCase))
            return true;

        if (Regex.IsMatch(input, @"UNION\s+SELECT", RegexOptions.IgnoreCase))
            return true;

        if (Regex.IsMatch(input, @"\b(DROP|ALTER|EXEC|EXECUTE)\b", RegexOptions.IgnoreCase))
            return true;

        if (input.Contains("--"))
            return true;

        if (Regex.IsMatch(input, @"\/\*.*\*\/"))
            return true;

        if (Regex.IsMatch(input, @";\s*(DROP|SELECT|INSERT)", RegexOptions.IgnoreCase))
            return true;

        if (Regex.IsMatch(input, @"\bOR\b\s+.*\bOR\b", RegexOptions.IgnoreCase))
            return true;

        return false;
    }
}

public class RegisterRequest
{
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

public class LoginRequest
{
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}
