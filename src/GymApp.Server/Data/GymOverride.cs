using GymApp.Contracts;

namespace GymApp.Server.Data;

/// <summary>What a <see cref="GymOverride"/> does to the gyms the app gets.</summary>
public enum GymOverrideKind
{
    /// <summary>The OpenStreetMap gym is left out (closed, moved, not a gym).</summary>
    Hide,
    /// <summary>The OpenStreetMap gym keeps its id and place, with a new name (and address, when given).</summary>
    Rename,
    /// <summary>A gym missing from OpenStreetMap, served under a negative id of our own.</summary>
    Add,
}

/// <summary>
/// One reviewed correction to the imported OpenStreetMap gyms (0.28.2), applied by <c>GET /v1/gyms</c> on top of
/// <see cref="OsmGym"/>, so the weekly import never undoes it. The rows are a copy of the checked-in
/// <c>GymOverrides.json</c>, made by the <c>gym-overrides</c> command; never edited by hand.
/// <para>Keyed like an OSM gym. Hide and Rename use the gym's real OSM id (always positive). Add uses a negative id with
/// type Node: the app keys shared gyms by (type, id) everywhere (friends' check-ins, badges), so an added gym works like
/// any other with no new field. An added gym's id must never change once it has shipped.</para>
/// </summary>
public class GymOverride
{
    public OsmType OsmType { get; set; }
    public long OsmId { get; set; }
    public GymOverrideKind Kind { get; set; }
    /// <summary>Rename and Add: the name served.</summary>
    public string? Name { get; set; }
    /// <summary>Rename: the address served instead of OSM's, when set. Add: the gym's address.</summary>
    public string? Address { get; set; }
    /// <summary>Add only: the gym's position.</summary>
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    /// <summary>Why, for the reader (the review line it came from); never served.</summary>
    public string? Note { get; set; }
    public DateTime UpdatedAt { get; set; }

    public const int MaxNoteLength = 500;
}
