namespace EternitiesMap.Core.Behaviours.Builtin;

/// <summary>The phenomenon stays listed as in effect until the next planeswalk.</summary>
internal sealed class PersistUntilPlaneswalk : IBehaviour
{
    public bool PersistsUntilPlaneswalk => true;
}
