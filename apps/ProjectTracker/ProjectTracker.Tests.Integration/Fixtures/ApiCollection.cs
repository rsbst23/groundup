using Xunit;

namespace ProjectTracker.Tests.Integration.Fixtures;

/// <summary>
/// xUnit collection definition that shares a single ProjectTrackerApiFactory
/// across all test classes in the "Api" collection.
/// </summary>
[CollectionDefinition("Api")]
public sealed class ApiCollection : ICollectionFixture<ProjectTrackerApiFactory>
{
}
