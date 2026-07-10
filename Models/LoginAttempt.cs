namespace Bastion.Models;

public class LoginAttempt
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public bool Success { get; set; }
    public string IpAddress { get; set; } = string.Empty;
    public string EventType { get; set; } = "NORMAL";
    public string? FailureReason { get; set; }
    public string? Country { get; set; }
    public string? City { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}
