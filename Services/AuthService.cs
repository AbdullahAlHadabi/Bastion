using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Bastion.Interfaces;
using Bastion.Models;
using Bastion.Security;
using MaxMind.GeoIP2;
using Microsoft.IdentityModel.Tokens;

namespace Bastion.Services;

public class RegisterResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
}

public class LoginResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? Token { get; set; }
    public User? User { get; set; }
}

public interface IAuthService
{
    Task<RegisterResult> RegisterAsync(string username, string password);
    Task<LoginResult> LoginAsync(string username, string password, string ip);
    Task<IEnumerable<LoginAttempt>> GetAttemptsAsync(int count = 100);
    Task<IEnumerable<string>> GetActiveSessionsAsync();
}

public class AuthService : IAuthService
{
    private readonly IRepository<User> _userRepo;
    private readonly IRepository<LoginAttempt> _attemptRepo;
    private readonly IConfiguration _config;
    private readonly DatabaseReader? _geoIpReader;
    private readonly ConcurrentDictionary<string, List<DateTime>> _rateLimitStore = new();
    private readonly Serilog.ILogger _logger = Serilog.Log.ForContext<AuthService>();

    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(30);
    private const int MaxRequestsPerWindow = 10;
    private static readonly TimeSpan RateWindow = TimeSpan.FromMinutes(15);

    public AuthService(IRepository<User> userRepo, IRepository<LoginAttempt> attemptRepo, IConfiguration config, DatabaseReader? geoIpReader = null)
    {
        _userRepo = userRepo;
        _attemptRepo = attemptRepo;
        _config = config;
        _geoIpReader = geoIpReader;
    }

    public async Task<RegisterResult> RegisterAsync(string username, string password)
    {
        if (SecurityPatterns.IsMalicious(username) || SecurityPatterns.IsMalicious(password))
            throw new BadHttpRequestException("Invalid input detected.", 400);

        var existing = await _userRepo.GetByUsername(username);
        if (existing != null)
            return new RegisterResult { Success = false, Message = "Username already exists." };

        var user = new User
        {
            Username = username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            Role = "User",
            CreatedAt = DateTime.UtcNow
        };

        await _userRepo.Add(user);
        return new RegisterResult { Success = true, Message = "Registration successful." };
    }

    public async Task<LoginResult> LoginAsync(string username, string password, string ip)
    {
        if (SecurityPatterns.IsMalicious(username) || SecurityPatterns.IsMalicious(password))
            throw new BadHttpRequestException("Invalid input detected.", 400);

        if (!CheckRateLimit(ip))
        {
            return new LoginResult { Success = false, Message = "Rate limit exceeded. Try again later." };
        }

        var user = await _userRepo.GetByUsername(username);

        // Phase 7: Canary check - administrator account honeytoken
        if (username == "administrator")
        {
            await LogAttempt(username, false, ip, "CANARY_TRIGGERED");
            _logger.Warning("CANARY_TRIGGERED: Honeytoken account 'administrator' was accessed from {IP}", ip);
            return new LoginResult { Success = false, Message = "Invalid credentials." };
        }

        if (user == null)
        {
            await LogAttempt(username, false, ip, "NORMAL");
            return new LoginResult { Success = false, Message = "Invalid credentials." };
        }

        if (user.LockedUntil.HasValue && user.LockedUntil > DateTime.UtcNow)
        {
            await LogAttempt(username, false, ip, "NORMAL");
            return new LoginResult { Success = false, Message = "Account is locked. Try again later." };
        }

        if (!BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
        {
            user.FailedAttempts++;
            if (user.FailedAttempts >= MaxFailedAttempts)
                user.LockedUntil = DateTime.UtcNow.Add(LockoutDuration);

            await _userRepo.Update(user);
            await LogAttempt(username, false, ip, "NORMAL");
            return new LoginResult { Success = false, Message = "Invalid credentials." };
        }

        // Phase 8: Impossible Travel Detection
        var (lat, lon, _, _) = await ResolveIpLocation(ip);
        if (lat.HasValue && lon.HasValue &&
            user.LastLoginLat.HasValue && user.LastLoginLon.HasValue && user.LastLoginAt.HasValue)
        {
            var distance = Haversine(user.LastLoginLat.Value, user.LastLoginLon.Value, lat.Value, lon.Value);
            var timeDiff = (DateTime.UtcNow - user.LastLoginAt.Value).TotalHours;
            var speed = timeDiff > 0 ? distance / timeDiff : 0;

            if (speed > 900)
            {
                await LogAttempt(username, true, ip, "IMPOSSIBLE_TRAVEL");
                _logger.Warning("IMPOSSIBLE_TRAVEL: User {User} travelled {Speed:F0} km/h from previous location", username, speed);

                user.FailedAttempts = 0;
                user.LockedUntil = null;
                user.LastLoginLat = lat;
                user.LastLoginLon = lon;
                user.LastLoginAt = DateTime.UtcNow;
                await _userRepo.Update(user);

                var token = GenerateJwt(user);
                return new LoginResult { Success = true, Message = "Login successful.", Token = token, User = user };
            }
        }

        user.FailedAttempts = 0;
        user.LockedUntil = null;
        user.LastLoginLat = lat ?? user.LastLoginLat;
        user.LastLoginLon = lon ?? user.LastLoginLon;
        user.LastLoginAt = DateTime.UtcNow;
        await _userRepo.Update(user);
        await LogAttempt(username, true, ip, "NORMAL");

        var jwtToken = GenerateJwt(user);
        return new LoginResult { Success = true, Message = "Login successful.", Token = jwtToken, User = user };
    }

    public async Task<IEnumerable<LoginAttempt>> GetAttemptsAsync(int count = 100)
    {
        var all = await _attemptRepo.GetAll();
        return all.OrderByDescending(a => a.Timestamp).Take(count);
    }

    public async Task<IEnumerable<string>> GetActiveSessionsAsync()
    {
        var all = await _attemptRepo.GetAll();
        var cutoff = DateTime.UtcNow.AddHours(-24);
        return all.Where(a => a.Success && a.Timestamp >= cutoff)
                  .Select(a => a.Username)
                  .Distinct()
                  .OrderBy(u => u)
                  .ToList();
    }

    private bool CheckRateLimit(string key)
    {
        var now = DateTime.UtcNow;
        var window = _rateLimitStore.GetOrAdd(key, _ => []);
        lock (window)
        {
            window.RemoveAll(t => now - t > RateWindow);
            if (window.Count >= MaxRequestsPerWindow)
                return false;
            window.Add(now);
            return true;
        }
    }

    private string GenerateJwt(User user)
    {
        var key = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(_config["Jwt:Key"] ?? "SuperSecretKeyForBastion2024!DefaultKey"));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Username),
            new Claim(ClaimTypes.Role, user.Role)
        };

        var token = new JwtSecurityToken(
            issuer: "Bastion",
            audience: "Bastion",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(24),
            signingCredentials: creds
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static readonly Dictionary<string, (double lat, double lon, string country, string city)> DemoIpCoords = new()
    {
        ["51.5074.0.1"] = (51.5074, -0.1278, "United Kingdom", "London"),
        ["40.7128.0.1"] = (40.7128, -74.0060, "United States", "New York"),
        ["35.6762.0.1"] = (35.6762, 139.6503, "Japan", "Tokyo"),
        ["-33.8688.0.1"] = (-33.8688, 151.2093, "Australia", "Sydney"),
        ["48.8566.0.1"] = (48.8566, 2.3522, "France", "Paris"),
        ["52.5200.0.1"] = (52.5200, 13.4050, "Germany", "Berlin"),
    };

    private async Task<(double? lat, double? lon, string? country, string? city)> ResolveIpLocation(string ip)
    {
        if (ip == "::1" || ip == "127.0.0.1")
            return (null, null, null, null);

        // Check demo IPs first
        if (DemoIpCoords.TryGetValue(ip, out var demoCoord))
            return (demoCoord.lat, demoCoord.lon, demoCoord.country, demoCoord.city);

        try
        {
            if (_geoIpReader != null && _geoIpReader.TryCity(ip, out var response))
                return (response.Location.Latitude, response.Location.Longitude,
                        response.Country?.Name, response.City?.Name);
        }
        catch { }
        return (null, null, null, null);
    }

    private static double Haversine(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371;
        var dLat = (lat2 - lat1) * Math.PI / 180;
        var dLon = (lon2 - lon1) * Math.PI / 180;
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return R * c;
    }

    private async Task LogAttempt(string username, bool success, string ip, string eventType)
    {
        var (lat, lon, country, city) = await ResolveIpLocation(ip);
        var attempt = new LoginAttempt
        {
            Username = username,
            Success = success,
            IpAddress = ip,
            EventType = eventType,
            Country = country,
            City = city,
            Latitude = lat,
            Longitude = lon,
            Timestamp = DateTime.UtcNow
        };
        await _attemptRepo.Add(attempt);
    }
}
