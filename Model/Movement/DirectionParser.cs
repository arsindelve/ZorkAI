using Utilities;

namespace Model.Movement;

public static class DirectionParser
{
    /// <summary>
    ///     Determines if the given intent represents a valid direction and assigns the parsed direction to the output
    ///     parameter.
    /// </summary>
    /// <param name="intent">The intent to parse.</param>
    /// <param name="direction">The parsed direction.</param>
    /// <returns>True if the intent represents a valid direction; otherwise, false.</returns>
    public static bool IsDirection(string? intent, out Direction direction)
    {
        if (string.IsNullOrEmpty(intent))
        {
            direction = Direction.Unknown;
            return false;
        }

        var lowerIntent = intent.ToLowerInvariant();

        // If "enter" or "exit" is followed by additional words, it's likely a sublocation command
        // (e.g., "enter boat", "exit ship"). Let the AI parser handle these as Board/Disembark.
        // Standalone "enter" or "exit" will still work as Direction.In/Out.
        if (lowerIntent.StartsWith("enter ") || lowerIntent.StartsWith("exit "))
        {
            direction = Direction.Unknown;
            return false;
        }

        intent = lowerIntent.StripNonChars();

        foreach (var verb in Verbs.MoveVerbs) intent = intent?.Replace($"{verb} ", "");

        var words = intent?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
        if (words.Length > 1 && words[0] == "climb")
            return ClimbDirection(words, out direction);

        // The whole of what is left has to be a direction. Reading only the first word made a direction of any
        // sentence that began with one: "up to you" went up, "in a minute" and "go in the boat" went in.
        direction = ParseDirection(string.Join(' ', words));
        return direction != Direction.Unknown;
    }

    // Prepositions that make "climb" name a passage or a target instead of a direction.
    private static readonly string[] ClimbPassagePrepositions =
        ["through", "thru", "into", "onto", "on", "over", "across", "under", "around", "inside", "via", "with"];

    // "in" and "out" are directions on their own ("climb in", "climb out"), but with an object after them
    // they name what is climbed into or out of: IN is a synonym of INTO and INSIDE (gsyntax.zil:21) and
    // CLIMB IN OBJECT boards it (gsyntax.zil:135). "climb in the boat" must reach the parser exactly as
    // "climb into the boat" does, rather than walking In ("You cannot go that way.").
    private static readonly string[] ClimbInOrOut = ["in", "out"];

    /// <summary>
    ///     "climb" by itself, or "climb &lt;thing&gt;", means up - but only when nothing else says where.
    ///     "climb down" goes down, and "climb through the window" / "climb into the bed" name what is
    ///     being climbed through or into, which only the parser can resolve. Reading every "climb ..." as
    ///     up sent those to the exit above, which usually isn't there ("You cannot go that way.").
    /// </summary>
    private static bool ClimbDirection(string[] words, out Direction direction)
    {
        var secondWord = words[1];
        if (ClimbPassagePrepositions.Contains(secondWord) || (words.Length > 2 && ClimbInOrOut.Contains(secondWord)))
        {
            direction = Direction.Unknown;
            return false;
        }

        direction = ParseDirection(secondWord);
        if (direction == Direction.Unknown)
            direction = Direction.Up;

        return true;
    }

    public static Direction ParseDirection(string? rawDirection)
    {
        if (string.IsNullOrEmpty(rawDirection))
            return Direction.Unknown;

        switch (rawDirection.ToLowerInvariant().Trim())
        {
            case "n":
            case "fore":
            case "north":
                return Direction.N;

            case "starboard":
            case "e":
            case "east":
                return Direction.E;

            case "aft":
            case "s":
            case "south":
                return Direction.S;

            case "port":
            case "w":
            case "west":
                return Direction.W;

            case "sw":
            case "south-west":
            case "south west":
            case "southwest":
                return Direction.SW;

            case "nw":
            case "north-west":
            case "north west":
            case "northwest":
                return Direction.NW;

            case "ne":
            case "north-east":
            case "north east":
            case "northeast":
                return Direction.NE;

            case "se":
            case "south-east":
            case "south east":
            case "southeast":
                return Direction.SE;

            case "up":
            case "u":
            case "climb":
                return Direction.Up;

            case "down":
            case "d":
                return Direction.Down;

            case "in":
            case "enter":
                return Direction.In;

            case "out":
            case "exit":
                return Direction.Out;

            default:
                return Direction.Unknown;
        }
    }
}