using GroundUp.Auth.Tests.Common.Fixtures;
using ProjectTracker.Api.Data;

namespace ProjectTracker.Tests.Integration.Fixtures;

/// <summary>
/// Project Tracker with GroundUp's auth module on one Postgres (GU-115): real permissions and scopes,
/// the identity provider mocked. On GroundUp's shared auth-enabled factory.
/// </summary>
public sealed class ProjectTrackerAuthFactory : GroundUpAuthWebApplicationFactory<Program, ProjectTrackerDbContext>
{
}