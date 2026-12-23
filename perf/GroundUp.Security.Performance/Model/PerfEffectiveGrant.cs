namespace GroundUp.Security.Performance.Model;

/// <summary>
/// A computed grant of an item: its own or one inherited from a container above (<see cref="SourceItemId"/>). It carries
/// both the pair key (design E2) and the scope and role, so the test can compare the two ways of matching.
/// </summary>
public sealed class PerfEffectiveGrant
{
    public Guid ItemId { get; set; }
    public Guid PairKey { get; set; }
    public Guid PolicyId { get; set; }
    public Guid SourceItemId { get; set; }
    public Guid ScopeId { get; set; }
    public Guid RoleId { get; set; }
}
