using System.Collections.Concurrent;
using System.Reflection;
using Model;
using Model.Intent;
using Model.Movement;

namespace GameEngine;

/// <summary>
/// Layer 1 of the parser plan: a deterministic, vocabulary-driven parser for standard interactive-fiction
/// grammar — <c>verb [noun] [preposition noun]</c> over the game's own vocabulary. It resolves the vast
/// majority of real Zork commands instantly and reproducibly, with NO AI call:
///
///   * "go to &lt;place&gt;" / "walk into &lt;place&gt;"        -> GoToDestinationIntent
///   * "put &lt;item&gt; in &lt;container&gt;", "kill &lt;x&gt; with &lt;y&gt;", "tie &lt;a&gt; to &lt;b&gt;" -> MultiNounIntent
///   * "look under &lt;x&gt;" / "peer through &lt;x&gt;"        -> SimpleIntent (adverb)
///   * "take &lt;x&gt;", "open &lt;x&gt;", "turn on &lt;x&gt;"      -> SimpleIntent
///
/// The AI parser is only for input this grammar can't cleanly extract — conversational / verbose / polite
/// phrasing ("would you please put the sword in the case, ok?"). Standard grammar never touches the AI.
///
/// It stays conservative: it returns null (defer to the AI) whenever it cannot confidently resolve the verb
/// AND the noun(s) against the known vocabulary, so it is never wrong, only sometimes silent. The known
/// verbs are derived from <see cref="Verbs" /> (single source of truth); multi-word verb phrases
/// ("turn on", "put on", "look at") are canonicalised to the engine's canonical verb.
/// </summary>
public class DeterministicParser
{
    private static readonly ConcurrentDictionary<string, Vocabulary> VocabCache = new();

    private readonly Vocabulary _vocab;

    // Verbs the engine handles that are NOT yet in the Verbs thesaurus. Verbs.cs is a relatively new,
    // still-incomplete construct: verbs like "read" and "tie" are handled by the game (via item processors
    // and, previously, the TestParser's JSON fixtures) but were never centralised. Surfacing these is the
    // point of migrating tests to this parser — each is a real command. TODO: fold these into Verbs.cs
    // proper (new families) so there is a single source of truth; kept here meanwhile.
    private static readonly string[] SupplementalVerbs =
    [
        "read", "tie", "untie", "fill", "pour", "dig", "type", "key", "punch", "set", "count", "use", "wave",
        "ring", "smell", "light", "wind", "kick", "deflate", "inflate", "lower", "raise", "extend", "lift",
        "oil", "lubricate", "salute", "eat", "play", "shoot", "empty", "remove", "spin", "spray", "water",
        "pump", "knock", "poke", "prod", "wear", "unlock", "lock", "flip", "board", "enter",
        "turn", "twist", "rotate", "swing"
    ];

    // Every single-word verb the engine knows, harvested from the Verbs thesaurus (single source of truth)
    // plus the still-uncentralised supplement above. A synonym added to Verbs.cs is understood here
    // automatically. Multi-word entries (e.g. "look at") are handled by MultiWordVerbCanon instead.
    private static readonly HashSet<string> KnownVerbs = typeof(Verbs)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.FieldType == typeof(string[]))
        .SelectMany(f => (string[])f.GetValue(null)!)
        .Where(v => !v.Contains(' '))
        .Concat(SupplementalVerbs)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    // Multi-word verb phrases -> the engine's canonical single verb. These MUST be canonicalised because the
    // second word would otherwise be read as a preposition/noun ("turn on lamp" -> verb "turn", "on lamp").
    private static readonly Dictionary<string, string> MultiWordVerbCanon = new(StringComparer.OrdinalIgnoreCase)
    {
        ["turn on"] = "activate",
        ["switch on"] = "activate",
        ["turn off"] = "deactivate",
        ["switch off"] = "deactivate",
        ["put on"] = "don",
        ["take off"] = "doff",
        ["pick up"] = "take",
        ["look at"] = "examine",
        ["look in"] = "examine",
        ["look into"] = "examine",
        ["look inside"] = "examine"
    };

    // Prepositions that connect two nouns ("kill troll WITH sword", "put sword IN case", "tie rope TO
    // railing"). "under"/"through" are also here but the leading exploratory case (rest[0]) is handled first.
    private static readonly HashSet<string> ConnectingPrepositions = new(StringComparer.OrdinalIgnoreCase)
    {
        "with", "using", "to", "in", "into", "inside", "on", "onto", "from", "at", "against", "about",
        "under", "through", "over", "behind", "beside"
    };

    // Verbs that lead an EXPLORATORY "verb under/through <object>" command ("look under rug", "peer through
    // crack"). Look/examine family only, NOT movement verbs — "go through <opening>" is a request to MOVE
    // through it, which the AI resolves to a MoveIntent, so those fall through to the AI.
    private static readonly HashSet<string> ExploratoryVerbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "look", "peer", "peek", "glance", "examine", "search", "inspect"
    };

    private static readonly string[] TravelPrefixes =
        ["go to ", "walk to ", "head to ", "travel to ", "go into ", "walk into ", "run to ", "proceed to "];

    // Travel verbs that can lead straight onto a room name with no "to" ("go parlor", "head lounge").
    // "move" is left out: in interactive fiction it shifts an object ("move rug"), it doesn't travel.
    private static readonly HashSet<string> TravelVerbs = Verbs.MoveVerbs
        .Where(v => !v.Equals("move", StringComparison.OrdinalIgnoreCase))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    // Examine/look synonyms that the engine's item-level examine handler (ExamineInteractionProcessor)
    // doesn't take as typed: "inspect lamp" with the verb left alone found no handler and got a
    // "nothing happens" narration. The AI parser normalises these to "examine", so this parser does too.
    // The ones the handler already takes ("examine", "x", "look", "check") are left as typed, because
    // room and item handlers match on them.
    private static readonly HashSet<string> ExamineSynonyms = Verbs.ExamineVerbs
        .Concat(Verbs.LookVerbs)
        .Where(v => !v.Contains(' '))
        .Except(["examine", "x", "look", "check"], StringComparer.OrdinalIgnoreCase)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public DeterministicParser(string gameName)
    {
        _vocab = VocabCache.GetOrAdd(gameName, Load);
    }

    private static Vocabulary Load(string gameName)
    {
        // The vocabulary is every noun the GAME declares — item NounsForMatching plus each location's
        // NounsForMatching and scenery nouns — harvested game-agnostically by the Repository. The engine
        // deliberately holds NO per-game noun list of its own: scenery nouns live on the locations that
        // handle them (LocationBase.SceneryNouns), so a new game or a new piece of scenery is understood
        // here automatically, without touching the engine.
        //
        // GetSceneryNouns is unioned in for the game-wide scenery (IInfocomGame.GlobalScenery) that lives on
        // the game itself, not on any item or location, so GetNouns cannot see it.
        var nouns = new HashSet<string>(Repository.GetNouns(gameName), StringComparer.OrdinalIgnoreCase);
        nouns.UnionWith(Repository.GetSceneryNouns(gameName));

        // Room names are a separate vocabulary: "kitchen" is a destination, not a noun. Stored padded and
        // article-free so IsKnownDestination can do DestinationNavigation's whole-word phrase match.
        var destinations = Repository.GetDestinationNames(gameName)
            .Select(name => $" {Normalize(name)} ")
            .Distinct()
            .ToArray();

        return new Vocabulary(nouns, destinations);
    }

    /// <summary>
    ///     True when <paramref name="destination" /> is a whole word or phrase of some room's name or alias -
    ///     the rule <c>DestinationNavigation</c> resolves "go to" by ("office" -> "Lab Office"). A word that
    ///     names no room defers to the AI rather than becoming a "go to" the engine can only refuse.
    /// </summary>
    private bool IsKnownDestination(string destination)
    {
        var target = $" {destination} ";
        return _vocab.DestinationTerms.Any(term => term.Contains(target, StringComparison.Ordinal));
    }

    /// <summary>
    /// Attempts a deterministic parse. Returns the intent when confident; null to signal "let the AI parse".
    /// </summary>
    public IntentBase? Parse(string? rawInput)
    {
        if (string.IsNullOrWhiteSpace(rawInput))
            return null;

        var original = rawInput.Trim();
        var input = Normalize(original);
        if (input.Length == 0)
            return null;

        // 1. "go to <place>" / "walk into <place>" -> destination navigation.
        foreach (var prefix in TravelPrefixes)
        {
            if (!input.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;

            var destination = input[prefix.Length..].Trim();
            if (string.IsNullOrWhiteSpace(destination)) return null;
            var dir = DirectionParser.ParseDirection(destination);
            if (dir != Direction.Unknown)
                return new MoveIntent { Direction = dir, Message = original };
            // Gate on ROOM names, not nouns: "kitchen" is not a noun, so checking the noun vocabulary here
            // rejected every real destination and sent "go to the kitchen" to the AI.
            return IsKnownDestination(destination)
                ? new GoToDestinationIntent { Destination = destination, Message = original }
                : null;
        }

        var words = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2)
            return null;

        // 2. Resolve the verb: a leading multi-word phrase canonicalises ("turn on" -> "activate");
        //    otherwise the first word must be a verb the engine actually knows.
        string verb;
        string[] rest;
        if (MultiWordVerbCanon.TryGetValue($"{words[0]} {words[1]}", out var canonical))
        {
            verb = canonical;
            rest = words[2..];
        }
        else
        {
            verb = words[0];
            rest = words[1..];
            if (!KnownVerbs.Contains(verb))
                return null; // not an imperative we recognise -> let the AI try
        }

        if (rest.Length == 0)
            return null;

        // 2b. "go parlor" / "head lounge": a travel verb straight onto a room's name or alias is destination
        //     navigation, the same as "go to the parlor" (step 1). Room aliases are also in the noun
        //     vocabulary (Repository.GetNouns harvests location NounsForMatching), so without this step 5
        //     made it a "go" + object SimpleIntent that nothing handles, and the player never moved.
        //     A phrase that names no room falls through to the steps below exactly as before.
        if (TravelVerbs.Contains(verb))
        {
            var place = string.Join(' ', rest);
            var placeDirection = DirectionParser.ParseDirection(place);
            if (placeDirection != Direction.Unknown)
                return new MoveIntent { Direction = placeDirection, Message = original };
            if (IsKnownDestination(place))
                return new GoToDestinationIntent { Destination = place, Message = original };
        }

        // 3. Exploratory "look/peer under|through <object>" -> SimpleIntent with the preposition as adverb.
        if (rest.Length >= 2 && (rest[0] == "under" || rest[0] == "through") && ExploratoryVerbs.Contains(verb))
        {
            var noun = string.Join(' ', rest[1..]);
            return _vocab.Nouns.Contains(noun)
                ? new SimpleIntent { Verb = verb, Noun = noun, Adverb = rest[0], OriginalInput = original, Message = original }
                : null;
        }

        // 4. Multi-noun: "verb <noun1> <preposition> <noun2>". Both must be known nouns, or we defer to the AI
        //    (so a mis-split can never turn into a wrong single-noun command).
        var prepIndex = Array.FindIndex(rest, w => ConnectingPrepositions.Contains(w));
        if (prepIndex >= 1 && prepIndex < rest.Length - 1)
        {
            var nounOne = string.Join(' ', rest[..prepIndex]);
            var nounTwo = string.Join(' ', rest[(prepIndex + 1)..]);
            if (!_vocab.Nouns.Contains(nounOne) || !_vocab.Nouns.Contains(nounTwo))
                return null;

            // "take the mask from the desk" is a take of the mask: the original's TAKE X FROM Y runs the
            // plain take (zork1/gsyntax.zil:478, V-TAKE). As a two-noun command it reached no handler and
            // the item stayed put. The live AI made these a take too. Only "from": a take WITH a tool
            // ("take the bedistor with the pliers") is a real two-noun command that its item handles.
            if (rest[prepIndex] == "from" && Verbs.TakeVerbs.Contains(verb))
                return new SimpleIntent { Verb = verb, Noun = nounOne, OriginalInput = original, Message = original };

            return new MultiNounIntent
            {
                Verb = verb, NounOne = nounOne, NounTwo = nounTwo, Preposition = rest[prepIndex],
                OriginalInput = original, Message = original
            };
        }

        // 5. Single noun: the whole post-verb phrase must be an exact known noun (so a hidden second noun,
        //    or trailing words we don't understand, defers to the AI rather than being guessed).
        var single = string.Join(' ', rest);
        if (!_vocab.Nouns.Contains(single))
            return null;
        if (verb is "enter" or "board")
            return new EnterSubLocationIntent { Noun = single, Message = original };
        if (ExamineSynonyms.Contains(verb))
            verb = "examine";
        return new SimpleIntent { Verb = verb, Noun = single, OriginalInput = original, Message = original };
    }

    /// <summary>Lowercases, trims trailing sentence punctuation, and strips articles.</summary>
    private static string Normalize(string input)
    {
        var lowered = input.ToLowerInvariant().Trim().TrimEnd('?', '!', '.', ',', ';');
        lowered = lowered
            .Replace(" the ", " ")
            .Replace(" a ", " ")
            .Replace(" an ", " ");
        if (lowered.StartsWith("the ")) lowered = lowered[4..];
        if (lowered.StartsWith("a ")) lowered = lowered[2..];
        if (lowered.StartsWith("an ")) lowered = lowered[3..];
        return lowered.Trim();
    }

    private readonly record struct Vocabulary(HashSet<string> Nouns, string[] DestinationTerms);
}
