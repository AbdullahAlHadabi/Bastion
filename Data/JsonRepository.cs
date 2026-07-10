using System.Collections.Concurrent;
using Bastion.Interfaces;
using Bastion.Models;

namespace Bastion.Data;

public class JsonRepository<T> : IRepository<T>
{
    private readonly JsonFileContext _context;

    public JsonRepository(JsonFileContext context)
    {
        _context = context;
    }

    private ConcurrentDictionary<int, T> GetStore()
    {
        if (typeof(T) == typeof(User))
            return _context.Users as ConcurrentDictionary<int, T> ?? new();
        if (typeof(T) == typeof(LoginAttempt))
            return _context.LoginAttempts as ConcurrentDictionary<int, T> ?? new();
        throw new InvalidOperationException($"Unsupported type: {typeof(T).Name}");
    }

    private int GetNextId()
    {
        if (typeof(T) == typeof(User)) return _context.NextUserId();
        if (typeof(T) == typeof(LoginAttempt)) return _context.NextAttemptId();
        throw new InvalidOperationException($"Unsupported type: {typeof(T).Name}");
    }

    private static int GetId(T item)
    {
        var prop = typeof(T).GetProperty("Id");
        return prop?.GetValue(item) is int id ? id : 0;
    }

    private static void SetId(T item, int id)
    {
        var prop = typeof(T).GetProperty("Id");
        prop?.SetValue(item, id);
    }

    public Task<T?> GetById(int id)
    {
        var store = GetStore();
        store.TryGetValue(id, out var value);
        return Task.FromResult(value);
    }

    public Task<T?> GetByUsername(string username)
    {
        var prop = typeof(T).GetProperty("Username");
        if (prop == null) return Task.FromResult(default(T));
        var store = GetStore();
        var item = store.Values.FirstOrDefault(v =>
            prop.GetValue(v)?.ToString() == username);
        return Task.FromResult(item);
    }

    public Task<IEnumerable<T>> GetAll()
    {
        return Task.FromResult(GetStore().Values.AsEnumerable());
    }

    public Task Add(T entity)
    {
        var id = GetNextId();
        SetId(entity, id);
        GetStore().TryAdd(id, entity);
        _context.Save();
        return Task.CompletedTask;
    }

    public Task Update(T entity)
    {
        var id = GetId(entity);
        var store = GetStore();
        store.TryRemove(id, out _);
        store.TryAdd(id, entity);
        _context.Save();
        return Task.CompletedTask;
    }

    public Task SaveChanges()
    {
        _context.Save();
        return Task.CompletedTask;
    }
}
