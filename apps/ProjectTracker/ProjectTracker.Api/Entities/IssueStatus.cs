namespace ProjectTracker.Api.Entities;

/// <summary>Where an issue is (GU-92); any status can follow any other, there is no workflow.</summary>
public enum IssueStatus
{
    ToDo = 0,
    InProgress = 1,
    Done = 2
}
