using Bastion.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Bastion.Data;

public class SqlRepository<T> : IRepository<T> where T : class
{
    private readonly AppDbContext _context;
    private readonly DbSet<T> _set;

    public SqlRepository(AppDbContext context)
    {
        _context = context;
        _set = context.Set<T>();
    }

    public async Task<T?> GetById(int id) => await _set.FindAsync(id);

    public async Task<T?> GetByUsername(string username)
    {
        var prop = typeof(T).GetProperty("Username");
        if (prop == null) return null;
        return await _set.FirstOrDefaultAsync(e =>
            EF.Property<string>(e, "Username") == username);
    }

    public async Task<IEnumerable<T>> GetAll() => await _set.ToListAsync();

    public async Task Add(T entity)
    {
        await _set.AddAsync(entity);
        await _context.SaveChangesAsync();
    }

    public Task Update(T entity)
    {
        _set.Update(entity);
        return _context.SaveChangesAsync();
    }

    public Task SaveChanges() => _context.SaveChangesAsync();
}
