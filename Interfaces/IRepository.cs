namespace Bastion.Interfaces;

public interface IRepository<T>
{
    Task<T?> GetById(int id);
    Task<T?> GetByUsername(string username);
    Task<IEnumerable<T>> GetAll();
    Task Add(T entity);
    Task Update(T entity);
    Task SaveChanges();
}
