namespace GroundUp.Security.Core.Configuration;

/// <summary>The permissions a secured type's reads and writes are checked with (GU-40, Requirement 7).</summary>
/// <param name="Read">Seeing a record.</param>
/// <param name="Create">Adding a record, into its container.</param>
/// <param name="Update">Changing a record, or moving it to another container (checked on both).</param>
/// <param name="Delete">Removing a record.</param>
public sealed record SecuredTypePermissions(string Read, string Create, string Update, string Delete);
