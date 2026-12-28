namespace GameEngine;

/// <summary>How the world stands when an engine is made.</summary>
public enum StartingWorld
{
    /// <summary>A new game: the starting room is set up and the player has their starting inventory.</summary>
    NewGame,

    /// <summary>
    ///     For tests. The <see cref="Repository" /> is reset and the boot sequence is skipped: no starting-room
    ///     setup, no starting inventory. A test builds exactly the world it needs on top.
    /// </summary>
    Bare
}
