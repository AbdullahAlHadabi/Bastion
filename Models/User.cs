namespace Bastion.Models;

public class User
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Role { get; set; } = "User";
    public int FailedAttempts { get; set; }
    public DateTime? LockedUntil { get; set; }
    public double? LastLoginLat { get; set; }
    public double? LastLoginLon { get; set; }
    public DateTime? LastLoginAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
