namespace ProjectTracker.Api.Entities;

/// <summary>How urgent an issue is (GU-92), highest first; Medium by default.</summary>
public enum IssuePriority
{
    Highest = 0,
    High = 1,
    Medium = 2,
    Low = 3,
    Lowest = 4
}
