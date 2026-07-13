namespace TrainReservation.Domain;

/// <summary>
/// Every entity persisted through <c>IRepository&lt;T&gt;</c> is identified by a string Id,
/// which keeps the repository storage-agnostic (an XML attribute today, a SQL primary key later).
/// </summary>
public interface IEntity
{
    string Id { get; set; }
}
