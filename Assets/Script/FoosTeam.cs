/// <summary>
/// The one way to name a team. Rods, goals, serves and the score all use it.
/// The int values are serialized in the scene: do not reorder them.
/// </summary>
public enum FoosTeam { Red = 0, Blue = 1 }

public static class FoosTeamExtensions
{
    public static FoosTeam Opponent(this FoosTeam team) =>
        team == FoosTeam.Red ? FoosTeam.Blue : FoosTeam.Red;
}
