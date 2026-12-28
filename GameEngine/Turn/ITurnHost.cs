using Microsoft.Extensions.Logging;
using Model.AIGeneration;
using Model.Interface;

namespace GameEngine.Turn;

/// <summary>What the engine gives a turn step. Steps hold this, never a context, because the context is replaced when the player dies.</summary>
internal interface ITurnHost
{
    /// <summary>The current context. Read it each time; do not keep it.</summary>
    IContext Context { get; }

    /// <summary>The context, seen only as what the engine remembers between turns.</summary>
    ITurnMemory Memory => Context;

    /// <summary>The context, seen only as the game's say in how a turn runs.</summary>
    ITurnHooks Hooks => Context;

    IGenerationClient GenerationClient { get; }

    IIntentParser Parser { get; }

    Runtime Runtime { get; }

    ILogger? Logger { get; }

    /// <summary>Starts the game over, keeping only the death count and the session's history.</summary>
    void RestartAfterDeath(int deathCount);
}
