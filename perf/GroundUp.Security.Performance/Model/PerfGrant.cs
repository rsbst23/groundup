namespace GroundUp.Security.Performance.Model;

/// <summary>A grant as an admin sets it: a role has a policy on an item (a container or a record) of a scope.</summary>
public sealed class PerfGrant
{
    public Guid Id { get; set; }
    public Guid ScopeId { get; set; }
    public Guid ItemId { get; set; }
    public Guid RoleId { get; set; }
    public Guid PolicyId { get; set; }
}
