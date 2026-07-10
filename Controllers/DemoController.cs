using Bastion.Interfaces;
using Bastion.Models;
using Bastion.Services;
using Microsoft.AspNetCore.Mvc;

namespace Bastion.Controllers;

[ApiController]
[Route("api/demo")]
public class DemoController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly IRepository<LoginAttempt> _attemptRepo;
    private readonly IConfiguration _config;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Serilog.ILogger _logger = Serilog.Log.ForContext<DemoController>();

    public DemoController(IAuthService authService, IRepository<LoginAttempt> attemptRepo, IConfiguration config, IServiceScopeFactory scopeFactory)
    {
        _authService = authService;
        _attemptRepo = attemptRepo;
        _config = config;
        _scopeFactory = scopeFactory;
    }

    [HttpPost("simulate-attack")]
    public IActionResult SimulateAttack()
    {
        var demoMode = _config["DemoMode"];
        _logger.Information("SimulateAttack called. DemoMode={DemoMode}", demoMode);

        if (demoMode != "true")
            return StatusCode(403, new { message = "Demo mode is disabled." });

        var scopeFactory = _scopeFactory;
        _ = Task.Run(async () =>
        {
            using var scope = scopeFactory.CreateScope();
            var authService = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var bgLogger = Serilog.Log.ForContext<DemoController>();
            try
            {
                bgLogger.Information("Attack simulation starting...");

                // Register users for different scenarios
                await authService.RegisterAsync("lockoutuser", "Pass123!");
                await authService.RegisterAsync("traveluser", "TravelPass1!");

                // 6 failed logins on lockoutuser (should lock after 5)
                var failIps = new[] { "192.168.1.10", "192.168.1.11", "10.0.0.50", "10.0.0.51", "172.16.0.5", "172.16.0.6" };
                for (int i = 0; i < 6; i++)
                {
                    var result = await authService.LoginAsync("lockoutuser", "wrongpass", failIps[i]);
                    bgLogger.Information("Failed login {I}: {Message}", i + 1, result.Message);
                }
                // 6th correct password should be rejected (account locked)
                var lockedResult = await authService.LoginAsync("lockoutuser", "Pass123!", failIps[5]);
                bgLogger.Information("Locked login: {Message}", lockedResult.Message);

                // 1 canary touch
                var canaryResult = await authService.LoginAsync("administrator", "anything", "10.0.0.1");
                bgLogger.Information("Canary touch: {Message}", canaryResult.Message);

                // Successful login from London (51.5074, -0.1278)
                var londonResult = await authService.LoginAsync("traveluser", "TravelPass1!", "51.5074.0.1");
                bgLogger.Information("London login: {Message}", londonResult.Message);

                // Impossible travel: New York (40.7128, -74.0060) right after London
                var nyResult = await authService.LoginAsync("traveluser", "TravelPass1!", "40.7128.0.1");
                bgLogger.Information("New York login: {Message}", nyResult.Message);

                bgLogger.Information("Attack simulation completed successfully.");
            }
            catch (Exception ex)
            {
                bgLogger.Error(ex, "Attack simulation failed");
            }
        });

        return Ok(new { message = "Attack simulation started. Check logs for details." });
    }

    // Phase 10: Decoy endpoints
    [HttpGet("/api/admin/export-users")]
    public async Task<IActionResult> DecoyExportUsers()
    {
        await LogDecoy("DECOY_TRIGGERED");
        return NotFound(new { message = "Not found." });
    }

    [HttpGet("/.env")]
    public async Task<IActionResult> DecoyEnv()
    {
        await LogDecoy("DECOY_TRIGGERED");
        return NotFound(new { message = "Not found." });
    }

    [HttpGet("/api/backup/download")]
    public async Task<IActionResult> DecoyBackup()
    {
        await LogDecoy("DECOY_TRIGGERED");
        return NotFound(new { message = "Not found." });
    }

    private async Task LogDecoy(string eventType)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (Request.Headers.TryGetValue("X-Forwarded-For", out var forwardedFor))
            ip = forwardedFor.ToString().Split(',')[0].Trim();

        var attempt = new LoginAttempt
        {
            Username = "unknown",
            Success = false,
            IpAddress = ip,
            EventType = eventType,
            Timestamp = DateTime.UtcNow
        };
        await _attemptRepo.Add(attempt);
        _logger.Warning("{EventType}: Decoy endpoint accessed from {IP}", eventType, ip);
    }
}
