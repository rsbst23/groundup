using GroundUp.Data.Abstractions;

namespace ProjectTracker.Api.Data;

/// <summary>
/// The unit of work of Project Tracker's own database context (GU-125): a transaction on <c>ProjectTrackerDbContext</c>,
/// so an issue and its event are saved together in <c>ProjectTrackerOutboxEvents</c>. The app's plain
/// <see cref="IUnitOfWork"/> is auth's.
/// </summary>
public interface IProjectTrackerUnitOfWork : IUnitOfWork
{
}