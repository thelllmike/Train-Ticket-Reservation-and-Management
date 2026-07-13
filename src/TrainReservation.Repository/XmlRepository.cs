using System.Xml;
using System.Xml.Serialization;
using TrainReservation.Domain;

namespace TrainReservation.Repository;

/// <summary>
/// Persists one entity type to one XML file (e.g. trains.xml).
/// Registered as a singleton so the SemaphoreSlim below actually guards the file:
/// ASP.NET Core serves requests concurrently, and two overlapping writes would
/// otherwise interleave and corrupt the document.
/// </summary>
public class XmlRepository<T> : IRepository<T> where T : class, IEntity, new()
{
    private readonly string _filePath;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly XmlSerializer _serializer;

    private List<T>? _cache;

    public XmlRepository(XmlRepositoryOptions options)
    {
        Directory.CreateDirectory(options.DataDirectory);
        _filePath = Path.Combine(options.DataDirectory, $"{typeof(T).Name.ToLowerInvariant()}s.xml");

        // XmlSerializer needs an explicit root when serializing a List<T>.
        _serializer = new XmlSerializer(typeof(List<T>), new XmlRootAttribute($"{typeof(T).Name}s"));
    }

    /// <summary>Exposed so the API can report which file is backing the service.</summary>
    public string FilePath => _filePath;

    public async Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var items = await LoadAsync();
            return items.Select(Clone).ToList();
        }
        finally { _gate.Release(); }
    }

    public async Task<T?> GetByIdAsync(string id, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var items = await LoadAsync();
            var match = items.FirstOrDefault(e => e.Id == id);
            return match is null ? null : Clone(match);
        }
        finally { _gate.Release(); }
    }

    public async Task<IReadOnlyList<T>> FindAsync(Func<T, bool> predicate, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var items = await LoadAsync();
            return items.Where(predicate).Select(Clone).ToList();
        }
        finally { _gate.Release(); }
    }

    public async Task<T> AddAsync(T entity, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var items = await LoadAsync();

            if (string.IsNullOrWhiteSpace(entity.Id))
                entity.Id = Guid.NewGuid().ToString();
            else if (items.Any(e => e.Id == entity.Id))
                throw new DuplicateEntityException(typeof(T).Name, entity.Id);

            items.Add(entity);
            await SaveAsync(items);
            return Clone(entity);
        }
        finally { _gate.Release(); }
    }

    public async Task<bool> UpdateAsync(T entity, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var items = await LoadAsync();
            var index = items.FindIndex(e => e.Id == entity.Id);
            if (index < 0) return false;

            items[index] = entity;
            await SaveAsync(items);
            return true;
        }
        finally { _gate.Release(); }
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var items = await LoadAsync();
            var removed = items.RemoveAll(e => e.Id == id);
            if (removed == 0) return false;

            await SaveAsync(items);
            return true;
        }
        finally { _gate.Release(); }
    }

    public async Task<bool> ExistsAsync(string id, CancellationToken ct = default)
        => await GetByIdAsync(id, ct) is not null;

    // --- storage internals: everything below is XML-specific and invisible to callers ---

    private async Task<List<T>> LoadAsync()
    {
        if (_cache is not null) return _cache;

        if (!File.Exists(_filePath))
        {
            _cache = [];
            return _cache;
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            if (stream.Length == 0)
            {
                _cache = [];
                return _cache;
            }

            _cache = (List<T>?)_serializer.Deserialize(stream) ?? [];
            return _cache;
        }
        catch (InvalidOperationException ex)
        {
            throw new RepositoryException($"'{_filePath}' is not valid XML for {typeof(T).Name}.", ex);
        }
    }

    private async Task SaveAsync(List<T> items)
    {
        // Write to a temp file and swap it in, so a crash mid-write cannot leave a
        // half-serialized document where the real data used to be.
        var tempPath = _filePath + ".tmp";

        var settings = new XmlWriterSettings { Indent = true, Async = true };
        await using (var stream = File.Create(tempPath))
        await using (var writer = XmlWriter.Create(stream, settings))
        {
            _serializer.Serialize(writer, items);
        }

        File.Move(tempPath, _filePath, overwrite: true);
        _cache = items;
    }

    /// <summary>
    /// Hand callers a detached copy. Without this, a caller mutating a returned object
    /// would silently change the cached list without ever hitting the file.
    /// </summary>
    private T Clone(T entity)
    {
        using var buffer = new MemoryStream();
        var single = new XmlSerializer(typeof(T));
        single.Serialize(buffer, entity);
        buffer.Position = 0;
        return (T)single.Deserialize(buffer)!;
    }
}

public class XmlRepositoryOptions
{
    public string DataDirectory { get; set; } = "App_Data";
}

public class RepositoryException : Exception
{
    public RepositoryException(string message, Exception? inner = null) : base(message, inner) { }
}

public class DuplicateEntityException : RepositoryException
{
    public DuplicateEntityException(string entityName, string id)
        : base($"{entityName} with id '{id}' already exists.") { }
}
