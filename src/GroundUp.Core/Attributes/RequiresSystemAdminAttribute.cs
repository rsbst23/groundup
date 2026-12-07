namespace GroundUp.Core.Attributes;

/// <summary>
/// Declares that only a System Admin may invoke a service method (GU-105): the holder of the System
/// level's built-in Admin role at the System scope. Place on service interface methods; the
/// authorization proxy refuses everyone else with a 403 <c>ROLE_REQUIRED</c> result. For anything a
/// role at a lower scope could be allowed to do, use <see cref="RequiresPermissionAttribute"/>, which a
/// System Admin passes too.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class RequiresSystemAdminAttribute : Attribute
{
}
