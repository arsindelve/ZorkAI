using Model.Movement;

namespace Model.Intent;

/// <summary>
///     The parser has determined the player wants to travel to a specific NAMED place/room
///     (e.g. "go to the kitchen", "walk to the maintenance room", "enter the dome room"), as opposed
///     to moving in a cardinal/relative direction. The engine resolves the name against the exits of
///     the room the player is currently standing in and, if it matches, walks there in one move
///     (issue #268).
/// </summary>
public record GoToDestinationIntent : IntentBase
{
    public required string Destination { get; init; }

    /// <summary>
    ///     A direction the parser tagged alongside the destination, or <see cref="Direction.Unknown" />.
    ///     gpt-5.4 tags "go into the house" as a goto for "house" plus &lt;direction&gt;in&lt;/direction&gt;;
    ///     "house" picks out no single room, so the engine moves this way when the destination does not
    ///     resolve to exactly one exit, as the plain move gpt-4o used to emit for the command would.
    /// </summary>
    public Direction FallbackDirection { get; init; } = Direction.Unknown;
}
