using TrainReservation.Domain;

namespace TrainReservation.Repository;

/// <summary>
/// The single seam between service logic and storage.
/// Controllers and services depend ONLY on this interface, so swapping
/// <see cref="XmlRepository{T}"/> for a future SqlRepository&lt;T&gt; is a one-line
/// change in Program.cs and touches no service logic.
/// </summary>
public interface IRepository<T> where T : class, IEntity
{
    Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default);

    Task<T?> GetByIdAsync(string id, CancellationToken ct = default);

    Task<IReadOnlyList<T>> FindAsync(Func<T, bool> predicate, CancellationToken ct = default);

    /// <summary>Assigns an Id if the entity does not already carry one.</summary>
    Task<T> AddAsync(T entity, CancellationToken ct = default);

    /// <summary>Returns false if no entity with that Id exists.</summary>
    Task<bool> UpdateAsync(T entity, CancellationToken ct = default);

    /// <summary>Returns false if no entity with that Id exists.</summary>
    Task<bool> DeleteAsync(string id, CancellationToken ct = default);

    Task<bool> ExistsAsync(string id, CancellationToken ct = default);
}
