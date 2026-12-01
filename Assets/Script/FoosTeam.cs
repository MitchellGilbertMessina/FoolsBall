using System;

/// <summary>
/// The one way to name a team. Rods, goals, serves and the score all use it.
/// The int values are serialized in the scene: do not reorder them.
/// </summary>
public enum FoosTeam { Red = 0, Blue = 1 }

/// <summary>A set of teams, for example the targets of an augment.</summary>
[Flags]
public enum TeamMask { None = 0, Red = 1, Blue = 2, Both = Red | Blue }

public static class FoosTeamExtensions
{
    public static FoosTeam Opponent(this FoosTeam team) =>
        team == FoosTeam.Red ? FoosTeam.Blue : FoosTeam.Red;

    public static TeamMask Mask(this FoosTeam team) =>
        team == FoosTeam.Red ? TeamMask.Red : TeamMask.Blue;

    public static bool Includes(this TeamMask mask, FoosTeam team) =>
        (mask & team.Mask()) != 0;
}
