using HtmlAgilityPack;
using Microsoft.Extensions.Logging;
using Model.Intent;
using Model.Movement;

namespace Model;

public static class ParsingHelper
{
    // Issue #423: whole-scene nouns that mean "the room itself", not a specific object. When gpt-4o tags a
    // non-exact room-look ("look at the room", "look around the area") as intent=look with one of these as
    // the noun, it is still a bare room-look and must render the room — NOT be redirected to a targeted
    // examine of a non-object noun. (The common exact forms — "look", "look around", "examine
    // surroundings" — never reach the parser; they are global commands. See GlobalCommandFactory.)
    private static readonly HashSet<string> WholeSceneNouns = new(StringComparer.OrdinalIgnoreCase)
    {
        "room", "area", "surroundings", "surrounding", "here", "everything", "around", "place", "vicinity",
        "scene",
        // gpt-5.4 (the parser model since gpt-4o retired) tags "tell me about my location" this way.
        "location"
    };

    private static ExitSubLocationIntent? DetermineDisembarkIntent(string? response)
    {
        var intentTag = ExtractElementsByTag(response, "intent").SingleOrDefault();
        if (string.IsNullOrEmpty(intentTag))
            return null;

        if (intentTag != "disembark")
            return null;

        // No noun is a command too: "get out" and "stand up" leave whatever the player is in.
        var nouns = ExtractElementsByTag(response, "noun");
        return new ExitSubLocationIntent
            { NounOne = nouns.FirstOrDefault() ?? string.Empty, NounTwo = nouns.LastOrDefault(), Message = response };
    }

    private static TakeIntent? DetermineTakeIntent(string? response, string input)
    {
        var intentTag = ExtractElementsByTag(response, "intent").SingleOrDefault();
        if (string.IsNullOrEmpty(intentTag))
            return null;

        if (intentTag != "take")
            return null;

        var nouns = ExtractNouns(response, input);

        // Issue #538: the system prompt's own rule 1e carves out "take <thing> with <tool>" as an
        // "act", not a "take" — precisely because the model tends to bucket it as a take anyway. When
        // it does slip (intermittently, for the same input), the two-noun command collapsed into a
        // TakeIntent that keeps only the FIRST noun, so the tool is silently dropped, the multi-noun
        // handler (e.g. FusedBedistor's "take fused with pliers") never runs, and the turn falls
        // through to the AI narrator with no engine response. A two-noun take joined by a TOOL
        // preposition is always the action form, so let it fall through to DetermineActionIntent.
        // Scoped to the tool prepositions on purpose: "take the sword and the shield" is a genuine
        // multi-item take and must keep reaching TakeProcessor. Scoped to exactly two nouns because
        // that is the only count DetermineActionIntent can turn into a MultiNounIntent — any other
        // count must stay a take rather than degrade into a NullIntent.
        if (nouns.Count == 2 && UsesAToolPreposition(response, input))
            return null;

        return new TakeIntent
        {
            Message = response,
            OriginalInput = input,
            Noun = nouns.FirstOrDefault()
        };
    }

    private static DropIntent? DetermineDropIntent(string? response, string input)
    {
        var intentTag = ExtractElementsByTag(response, "intent").SingleOrDefault();
        if (string.IsNullOrEmpty(intentTag))
            return null;

        if (intentTag != "drop")
            return null;

        var nouns = ExtractNouns(response, input);

        return new DropIntent
        {
            Message = response,
            OriginalInput = input,
            Noun = nouns.FirstOrDefault()
        };
    }

    private static EnterSubLocationIntent? DetermineBoardIntent(string? response)
    {
        var intentTag = ExtractElementsByTag(response, "intent").SingleOrDefault();
        if (string.IsNullOrEmpty(intentTag))
            return null;

        if (intentTag != "board")
            return null;

        // No noun is a command too: "get in" boards the one thing here that can be boarded.
        var nouns = ExtractElementsByTag(response, "noun");
        return new EnterSubLocationIntent { Noun = nouns.FirstOrDefault() ?? string.Empty, Message = response };
    }

    private static IntentBase? DetermineActionIntent(string? response, string originalInput, ILogger? logger)
    {
        var intentTag = ExtractElementsByTag(response, "intent").SingleOrDefault();
        if (string.IsNullOrEmpty(intentTag))
        {
            logger?.LogDebug("No intent tag was found trying to make an act intent");
            return null;
        }

        // Issue #423: "act" is the normal action bucket, but gpt-4o also drops a *targeted* look
        // ("look through the window", "peer through the crack") into intent=look — the bare "look around"
        // bucket — while still emitting the <verb>/<noun> tags. GetIntent only reaches here for a "look"
        // intent once it has confirmed a noun is present (an object-less look already returned a
        // LookIntent), so treat that noun-bearing look as an action too, rather than a bare room-look
        // that silently swallows the noun.
        // Issue #538: a "take" only reaches here when DetermineTakeIntent has already declined it as a
        // tool-assisted two-noun command ("take the bedistor with the pliers") — the shape the system
        // prompt's rule 1e defines as an action. Accept it here so it becomes the MultiNounIntent its
        // handler is waiting for instead of collapsing to a NullIntent and the narrator.
        if (intentTag != "act" && intentTag != "look" && intentTag != "take")
        {
            logger?.LogDebug("The intent tag was not 'act' trying to make an act intent");
            return null;
        }

        var verbTag = ExtractElementsByTag(response, "verb").SingleOrDefault();
        if (string.IsNullOrEmpty(verbTag))
        {
            logger?.LogDebug("No verb was found trying to make an act intent");
            return null;
        }

        var prepositionTag = ExtractElementsByTag(response, "preposition").SingleOrDefault();

        var nouns = ExtractNouns(response, originalInput);
        var asParsed = ExtractElementsByTag(response, "noun")
            .Select((parsed, i) => PlayerWordRecovery.NounAsParsed(parsed, nouns[i])).ToList();
        if (!nouns.Any())
        {
            // Issue #538: the model tagged the intent and the verb but no object at all, and the whole
            // command then collapses to a NullIntent and goes straight to the narrator. This is what
            // dropped "press 3" — the only single-noun phrasing in the report — because rule 3 asks the
            // model to tag noun PHRASES and a bare numeral is not one, so it sometimes leaves the digit
            // out. The player named the object, so recover it from their own words.
            var recovered = PlayerWordRecovery.RecoverNounFromInput(originalInput, verbTag);
            if (recovered is null)
            {
                logger?.LogDebug("No noun was found, and none could be recovered from the player's input");
                return null;
            }

            nouns = [recovered.Value.Noun];
            asParsed = [null];
            if (string.IsNullOrEmpty(prepositionTag))
                prepositionTag = recovered.Value.Preposition;
        }

        if (nouns.Count == 1)
        {
            var adjectives = ExtractElementsByTag(response, "adjective").FirstOrDefault();
            return new SimpleIntent
            {
                Verb = verbTag,
                Noun = nouns.Single(),
                NounAsParsed = asParsed.Single(),
                Adverb = prepositionTag,
                Adjective = adjectives,
                OriginalInput = originalInput,
                Message = response
            };
        }

        if (nouns.Count == 2)
        {
            if (string.IsNullOrEmpty(prepositionTag))
            {
                logger?.LogDebug("No preposition was found trying to make a MultiNoun intent");

                // Issue #538: the model is inconsistent about emitting <preposition> — the SAME
                // two-noun command produces the tag on one turn and omits it on the next. The old
                // fallback hardcoded "with", which is correct only for the "with" family; every other
                // prepositional command ("set dial to 419", "slide card through slot", "put bedistor
                // in panel") then reached its handler carrying a preposition the player never typed,
                // so every MatchPreposition guard missed and the turn fell through to the AI narrator
                // with no engine response at all. That is why two identical consecutive commands could
                // have opposite outcomes, and why "unlock padlock with key" never showed the bug.
                // The player's own words are ground truth for which preposition joins the two nouns,
                // so recover it from them; "with" stays the fallback only when the input genuinely has
                // no preposition to recover ("unlock door key").
                prepositionTag = PlayerWordRecovery.RecoverPrepositionFromInput(originalInput, nouns[1]) ?? "with";
            }

            return new MultiNounIntent
            {
                NounOne = nouns[0],
                NounTwo = nouns[1],
                NounOneAsParsed = asParsed[0],
                NounTwoAsParsed = asParsed[1],
                Verb = verbTag,
                Preposition = prepositionTag,
                OriginalInput = originalInput,
                Message = response
            };
        }

        return null;
    }

    private static GoToDestinationIntent? DetermineGoToIntent(string? response)
    {
        // Issue #268: the player named a place/room to travel to ("go to the kitchen"). The AI tags
        // this "goto" with the destination in <noun> tags. The engine resolves it against the current
        // room's exits — see DestinationNavigationEngine.
        var intentTag = ExtractElementsByTag(response, "intent").SingleOrDefault();
        if (intentTag != "goto")
            return null;

        var nouns = ExtractElementsByTag(response, "noun");
        if (!nouns.Any())
            return null;

        // gpt-5.4 often adds the direction the player meant ("go into the house" -> goto house + in).
        // The engine tries the named room first and only falls back to this direction when no exit
        // matches it.
        var fallback = DirectionParser.ParseDirection(
            ExtractElementsByTag(response, "direction").FirstOrDefault() ?? string.Empty);

        return new GoToDestinationIntent
            { Destination = nouns.First(), FallbackDirection = fallback, Message = response };
    }

    private static IntentBase? DetermineMoveIntent(string? response, string originalInput)
    {
        var intentTag = ExtractElementsByTag(response, "intent").SingleOrDefault();
        if (string.IsNullOrEmpty(intentTag))
            return null;

        if (intentTag != "move")
            return null;

        var directionTag = ExtractElementsByTag(response, "direction").SingleOrDefault();
        if (string.IsNullOrEmpty(directionTag))
            directionTag = ExtractElementsByTag(response, "verb").SingleOrDefault();

        var noun = ExtractElementsByTag(response, "noun").FirstOrDefault();

        // Issue #551: a resolved direction carries the noun through as well. "enter <thing>" and
        // "exit <thing>" are board/disembark commands, but rule 5 also lists "enter" and "exit" as
        // DIRECTIONS, so gpt-4o routinely tags "enter door" as a MOVE with <direction>enter</direction>
        // — a direction the engine CAN honour, which is why this never reached the #268 safety net
        // below and never reached the enter/exit engines either. The engine needs the object the player
        // named in order to recover; MoveEngine consults it only when the direction is In or Out and
        // there is no exit that way at all.
        var direction = DirectionParser.ParseDirection(directionTag ?? string.Empty);
        if (direction != Direction.Unknown)
        {
            // Issue #580: and when it buckets the command that way, it often drops the object too. A
            // DIRECTION has no object, so having decided "enter door" is a move, the model emits no
            // <noun> at all - which left the #551 recovery below with nothing to look up, and the
            // Elevator Lobby still answering "You cannot go that way." after 2.11.0 shipped. Only the
            // enter half broke because "exit the boat" is one of the system prompt's own examples and
            // keeps its noun, while no example shows "enter <thing>" as a board. The player named the
            // thing, so read it back out of their own sentence, exactly as the noun and preposition
            // recoveries for issue #538 do.
            if (string.IsNullOrWhiteSpace(noun) && direction is Direction.In or Direction.Out)
                noun = PlayerWordRecovery.RecoverBoardingNounFromInput(originalInput);

            return new MoveIntent { Direction = direction, Noun = noun, Message = response };
        }

        // Issue #268 deterministic safety net: the model tagged this "move" but the direction did not
        // resolve to a real direction (typically "other"). If it also named a place, the player wants
        // destination navigation ("move to the dome room") — emit that rather than dropping the command.
        return string.IsNullOrEmpty(noun)
            ? null
            : new GoToDestinationIntent { Destination = noun, Message = response };
    }

    private static T? DetermineSimpleIntent<T>(string? response) where T : IntentBase, new()
    {
        var tag = typeof(T).GetProperty("TagName")?.GetValue(null) as string;
        var intentTag = ExtractElementsByTag(response, "intent").SingleOrDefault();
        if (string.IsNullOrEmpty(intentTag))
            return null;

        return intentTag != tag ? null : new T();
    }

    /// <summary>
    ///     Issue #538. True when a two-noun command joins its nouns with a TOOL preposition — the
    ///     "take the bedistor with/using the pliers" shape that the system prompt's rule 1e says must
    ///     be an action, not a take. Checks the parser's own tag first, then the player's words, since
    ///     the mis-bucketed turns are exactly the ones where a tag goes missing.
    /// </summary>
    private static bool UsesAToolPreposition(string? response, string? originalInput)
    {
        string[] toolPrepositions = ["with", "using"];

        var prepositionTag = ExtractElementsByTag(response, "preposition").FirstOrDefault();
        if (!string.IsNullOrEmpty(prepositionTag) &&
            toolPrepositions.Contains(prepositionTag, StringComparer.OrdinalIgnoreCase))
            return true;

        if (string.IsNullOrWhiteSpace(originalInput))
            return false;

        return originalInput
            .Split(PlayerWordRecovery.WordSeparators, StringSplitOptions.RemoveEmptyEntries)
            .Skip(1)
            .Any(word => toolPrepositions.Contains(word, StringComparer.OrdinalIgnoreCase));
    }

    private static List<string> ExtractNouns(string? response, string originalInput)
    {
        return ExtractElementsByTag(response, "noun")
            .Select(noun => PlayerWordRecovery.KeepPlayersWords(noun, originalInput)).ToList();
    }

    private static List<string> ExtractElementsByTag(string? response, string tag)
    {
        var list = new List<string>();
        if (string.IsNullOrEmpty(response))
            return list;
            
        var doc = new HtmlDocument();
        doc.LoadHtml(response);

        HtmlNodeCollection? nodes = doc.DocumentNode.SelectNodes($"//{tag}");
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (nodes != null)
            foreach (var node in nodes)
                list.Add(node.InnerText.Trim());

        return list;
    }

    public static IntentBase GetIntent(string input, string? response, ILogger? logger)
    {
        // #256: More than one <verb> or <intent> tag means the player ran several commands
        // together on one line without periods (e.g. "look examine bulkhead open bulkhead").
        // A well-formed single command has exactly one of each (two *nouns* is still fine — that
        // is a normal multi-noun command like "tie rope to railing"). We do not execute these;
        // we ask the player to separate them with periods. Detecting it here also keeps us out of
        // the determiners below, whose .SingleOrDefault() calls throw on duplicate tags — the
        // original uncaught exception that surfaced as an HTTP 500.
        var lowered = response?.ToLowerInvariant();
        if (ExtractElementsByTag(lowered, "verb").Count > 1 || ExtractElementsByTag(lowered, "intent").Count > 1)
        {
            logger?.LogDebug("Multiple verbs/intents detected - treating as multiple commands on one line");
            return new MultipleCommandsIntent { Message = response };
        }

        var takeIntent = DetermineTakeIntent(response?.ToLowerInvariant(), input);
        if (takeIntent != null)
            return takeIntent;
        
        var dropIntent = DetermineDropIntent(response?.ToLowerInvariant(), input);
        if (dropIntent != null)
            return dropIntent;
            
        var boardIntent = DetermineBoardIntent(response?.ToLower());
        if (boardIntent != null)
            return boardIntent;

        var disembarkIntent = DetermineDisembarkIntent(response?.ToLower());
        if (disembarkIntent != null)
            return disembarkIntent;

        var goToIntent = DetermineGoToIntent(response?.ToLowerInvariant());
        if (goToIntent != null)
            return goToIntent;

        var moveIntent = DetermineMoveIntent(response?.ToLowerInvariant(), input);
        if (moveIntent != null)
            return moveIntent;
        
        var inventoryIntent = DetermineSimpleIntent<InventoryIntent>(response?.ToLowerInvariant());
        if (inventoryIntent != null)
            return inventoryIntent;
        
        // Issue #423: a "look" intent that ALSO names a specific object is a *targeted* look ("look
        // through the window", "peer through the crack") that gpt-4o mis-bucketed into the bare look-around
        // intent. Returning a bare LookIntent there drops the noun and re-renders the whole ROOM
        // (LookProcessor), so a room handler's look-verb gate — e.g. Bio Lock East's window / the Radiation
        // Lab crack — never sees the object and the view "through" it silently degrades to the room
        // description. Only an object-less look ("look", "where am I?") OR a look whose noun is the whole
        // scene ("look at the room", "look around the area") stays a LookIntent; when a real object is
        // named, fall through to the action path so it becomes an examine of that object.
        var lookIntent = DetermineSimpleIntent<LookIntent>(response?.ToLowerInvariant());
        if (lookIntent != null && ExtractElementsByTag(lowered, "noun").All(WholeSceneNouns.Contains))
            return lookIntent;

        var actionIntent = DetermineActionIntent(response?.ToLowerInvariant(), input, logger);
        if (actionIntent != null)
            return actionIntent;

        return new NullIntent();
    }
}