using Microsoft.Extensions.DependencyInjection;
using TrainReservation.Domain;

namespace TrainReservation.Repository;

public static class RepositoryServiceCollectionExtensions
{
    /// <summary>
    /// Registers the XML-backed store for one entity type.
    /// To move an entity to SQL Server later, swap this single call for
    /// <c>AddSqlRepository&lt;T&gt;()</c> — no controller or service class changes.
    /// </summary>
    public static IServiceCollection AddXmlRepository<T>(this IServiceCollection services, string dataDirectory)
        where T : class, IEntity, new()
    {
        // Singleton: the repository owns a file lock and an in-memory cache,
        // both of which must be shared across all requests in the process.
        services.AddSingleton<IRepository<T>>(_ =>
            new XmlRepository<T>(new XmlRepositoryOptions { DataDirectory = dataDirectory }));

        return services;
    }
}
