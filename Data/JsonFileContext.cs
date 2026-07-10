using System.Collections.Concurrent;
using System.Text.Json;
using Bastion.Models;

namespace Bastion.Data;

public class BastionDb
{
    public List<User> Users { get; set; } = [];
    public List<LoginAttempt> LoginAttempts { get; set; } = [];
}

public class JsonFileContext
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _filePath;
    private readonly object _lock = new();

    public ConcurrentDictionary<int, User> Users { get; } = new();
    public ConcurrentDictionary<int, LoginAttempt> LoginAttempts { get; } = new();
    private int _nextUserId = 1;
    private int _nextAttemptId = 1;

    public JsonFileContext(string filePath)
    {
        _filePath = filePath;
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        if (File.Exists(filePath))
        {
            var json = File.ReadAllText(filePath);
            var db = JsonSerializer.Deserialize<BastionDb>(json, JsonOptions);
            if (db != null)
            {
                foreach (var u in db.Users)
                {
                    if (u.Id >= _nextUserId) _nextUserId = u.Id + 1;
                    Users.TryAdd(u.Id, u);
                }
                foreach (var a in db.LoginAttempts)
                {
                    if (a.Id >= _nextAttemptId) _nextAttemptId = a.Id + 1;
                    LoginAttempts.TryAdd(a.Id, a);
                }
            }
        }
    }

    public int NextUserId() => Interlocked.Increment(ref _nextUserId) - 1;
    public int NextAttemptId() => Interlocked.Increment(ref _nextAttemptId) - 1;

    public void Save()
    {
        lock (_lock)
        {
            var db = new BastionDb
            {
                Users = Users.Values.OrderBy(u => u.Id).ToList(),
                LoginAttempts = LoginAttempts.Values.OrderBy(a => a.Id).ToList()
            };
            var json = JsonSerializer.Serialize(db, JsonOptions);
            File.WriteAllText(_filePath, json);
        }
    }
}
