using Model.Movement;

namespace UnitTests;

[TestFixture]
public class DirectionParserTests
{
    [TestCase("n", Direction.N)]
    [TestCase("north", Direction.N)]
    [TestCase("fore", Direction.N)]
    [TestCase("e", Direction.E)]
    [TestCase("east", Direction.E)]
    [TestCase("port", Direction.W)]
    [TestCase("s", Direction.S)]
    [TestCase("south", Direction.S)]
    [TestCase("aft", Direction.S)]
    [TestCase("w", Direction.W)]
    [TestCase("starboard", Direction.E)]
    [TestCase("west", Direction.W)]
    [TestCase("sw", Direction.SW)]
    [TestCase("south-west", Direction.SW)]
    [TestCase("south west", Direction.SW)]
    [TestCase("nw", Direction.NW)]
    [TestCase("north-west", Direction.NW)]
    [TestCase("north west", Direction.NW)]
    [TestCase("ne", Direction.NE)]
    [TestCase("north-east", Direction.NE)]
    [TestCase("north east", Direction.NE)]
    [TestCase("se", Direction.SE)]
    [TestCase("south-east", Direction.SE)]
    [TestCase("south east", Direction.SE)]
    [TestCase("up", Direction.Up)]
    [TestCase("u", Direction.Up)]
    [TestCase("down", Direction.Down)]
    [TestCase("d", Direction.Down)]
    [TestCase("in", Direction.In)]
    [TestCase("enter", Direction.In)]
    [TestCase("out", Direction.Out)]
    [TestCase("exit", Direction.Out)]
    [TestCase("", Direction.Unknown)]
    [TestCase("unknown direction", Direction.Unknown)]
    public void TestParseDirection(string rawDirection, Direction expectedDirection)
    {
        // Act
        var result = DirectionParser.ParseDirection(rawDirection);

        // Assert
        result.Should().Be(expectedDirection);
    }
}
[TestFixture]
public class DirectionParserIsDirectionTests
{
    // "climb" alone, or climbing a thing, is the original's CLIMB / CLIMB UP (gsyntax.zil:130-134):
    // going up.
    [TestCase("climb", Direction.Up)]
    [TestCase("climb tree", Direction.Up)]
    [TestCase("climb the stairs", Direction.Up)]
    [TestCase("climb up the tree", Direction.Up)]
    // CLIMB DOWN is a descent (gsyntax.zil:132-133), not "up".
    [TestCase("climb down", Direction.Down)]
    [TestCase("climb down the stairs", Direction.Down)]
    public void Climb_IsADirection(string input, Direction expected)
    {
        DirectionParser.IsDirection(input, out var direction).Should().BeTrue();
        direction.Should().Be(expected);
    }

    // Climbing THROUGH/INTO/OVER something names a passage or a target, not "up": "climb through the
    // window" at Behind House is a way into the house (CLIMB WITH = V-THROUGH, gsyntax.zil:137, and
    // THROUGH is a synonym of WITH, gsyntax.zil:20). Treating it as "up" refused it with "You cannot go
    // that way." It is left to the parser, which knows what is being climbed through.
    [TestCase("climb through the window")]
    [TestCase("climb into one of the bunk beds")]
    [TestCase("climb over the railing")]
    [TestCase("climb onto the platform")]
    public void ClimbThroughSomething_IsNotADirection(string input)
    {
        DirectionParser.IsDirection(input, out _).Should().BeFalse();
    }
}
