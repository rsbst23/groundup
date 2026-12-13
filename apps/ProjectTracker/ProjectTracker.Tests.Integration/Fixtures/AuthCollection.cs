namespace ProjectTracker.Tests.Integration.Fixtures;

/// <summary>Shares one <see cref="ProjectTrackerAuthFactory"/> across the "Auth" collection.</summary>
[CollectionDefinition("Auth")]
public sealed class AuthCollection : ICollectionFixture<ProjectTrackerAuthFactory>
{
}