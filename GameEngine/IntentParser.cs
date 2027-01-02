using System.Diagnostics;
using CloudWatch;
using CloudWatch.Model;
using GameEngine.StaticCommand;
using Microsoft.Extensions.Logging;
using Model.AIParsing;
using Model.Interface;
using Model.Movement;
using Newtonsoft.Json;
using ZorkAI.OpenAI;

namespace GameEngine;

/// <summary>
/// This class will take the response from the text parser and try to determine which category
/// of "intent" their input represents. Do they want to interact with something, move somewhere, etc.
/// </summary>
public class IntentParser : IIntentParser
{
    private readonly IGlobalCommandFactory _defaultGlobalCommandFactory = new GlobalCommandFactory();
    private readonly IGlobalCommandFactory _gameSpecificCommandFactory;
    private readonly ILogger? _logger;
    private readonly IAIParser _parser;
    private readonly IPronounResolver _pronounResolver; 

    /// <summary>Everything given: the AI parser, the pronoun resolver and the game's own commands.</summary>
    public IntentParser(IAIParser parser, IPronounResolver pronounResolver,
        IGlobalCommandFactory gameSpecificCommandFactory, ILogger? logger = null)
    {
        _parser = parser;
        _pronounResolver = pronounResolver;
        _gameSpecificCommandFactory = gameSpecificCommandFactory;
        _logger = logger;
    }

    /// <summary>For tests: the given AI parser, and the OpenAI pronoun resolver without a logger.</summary>
    public IntentParser(IAIParser parser, IGlobalCommandFactory gameSpecificCommandFactory)
        : this(parser, new PronounResolver(), gameSpecificCommandFactory)
    {
    }

    /// <summary>The OpenAI parser and pronoun resolver.</summary>
    public IntentParser(IGlobalCommandFactory gameSpecificCommandFactory, ILogger? logger = null)
        : this(new OpenAIParser(logger), new PronounResolver(logger), gameSpecificCommandFactory, logger)
    {
    }

    public IntentBase? DetermineSystemIntentType(string? input)
    {
        if (_defaultGlobalCommandFactory.GetSystemCommands(input) is { } systemCommand)
            return new SystemCommandIntent { Command = systemCommand };

        return null;
    }

    public IntentBase? DetermineGlobalIntentType(string? input)
    {
        // Cardinal movement. 
        if (DirectionParser.IsDirection(input, out var moveTo))
            return new MoveIntent { Direction = moveTo };

        // Common to all Infocom games
        if (_defaultGlobalCommandFactory.GetGlobalCommands(input) is { } globalCommand)
            return new GlobalCommandIntent { Command = globalCommand };

        // Specific to this game. 
        if (_gameSpecificCommandFactory.GetGlobalCommands(input) is { } gameSpecificGlobalCommand)
            return new GlobalCommandIntent { Command = gameSpecificGlobalCommand };

        return null;
    }

    /// <summary>
    ///     Determines the type of intent based on the input and session ID.
    /// </summary>
    /// <param name="input">The user input.</param>
    /// <param name="locationDescription">
    ///     This can be instrumental in determining what the user wants to do. If they
    ///     say "follow the path", we need the location description to tell us which way the path goes.
    /// </param>
    /// <param name="sessionId">The unique session ID.</param>
    /// <returns>The determined intent type.</returns>
    public virtual async Task<IntentBase> DetermineComplexIntentType(string? input, string locationDescription,
        string sessionId)
    {
        // At this point, we don't know the user's intent without asking the
        // AI parsing engine, so let's do that. 
        var response = await _parser.AskTheAIParser(input!, locationDescription, sessionId);

        if (!string.IsNullOrEmpty(input) && Logger != null)
            await Logger.WriteLogEvents(new GenerationLog
            {
                SystemPrompt = string.Empty,
                Temperature = 0,
                LanguageModel = _parser.LanguageModel,
                UserPrompt = input,
                Response = JsonConvert.SerializeObject(response),
                TurnCorrelationId = TurnCorrelationId?.ToString() ?? string.Empty
            });

        Debug.Assert(response != null, nameof(response) + " != null");
        return response;
    }

    public virtual async Task<string?> ResolvePronounsAsync(string input, string? lastInput, string? lastResponse)
    {
        string? result = await _pronounResolver.ResolvePronouns(input, lastInput, lastResponse);
        if (result != null && !result.Equals(input, StringComparison.OrdinalIgnoreCase))
        {
            _logger?.LogDebug($"Pronoun resolution: '{input}' -> '{result}' (lastInput: '{lastInput}', lastResponse: '{lastResponse}')");
        }
        return result;
    }

    public Guid? TurnCorrelationId { get; set; }

    public ICloudWatchLogger<GenerationLog>? Logger { get; set; }
}