using ZorkAI.Jev;

namespace GameEngine.Pronouns;

/// <summary>
///     Decides what each pronoun in a command stands for (issue #612), with two Jev questions per pronoun. Measured
///     on 1,753 real production pronouns before it was built in: it named an object for about 870 of them and was
///     wrong on 10 to 12, where the free-text GPT resolver it replaces put a wrong object into 12% of all pronouns.
///     The corpus in <c>IntegrationTests/Pronouns</c> is its regression gate. For each pronoun:
///     <list type="number">
///         <item>
///             Rules first. "this mailbox": a demonstrative before a noun is left alone. Nothing in scope (after
///             dropping objects named in the word's own clause, and anything but creatures for him/her): left alone.
///         </item>
///         <item>
///             The gate: is the word a thing in the game world at all, or a reaction ("I knew it"), an action
///             ("do it again"), or something outside the game ("is this AI?")? Below <see cref="GateThreshold" />
///             the word is left as typed.
///         </item>
///         <item>
///             Which object: a choice over the candidates that keeps <c>not_a_reference</c> and <c>unclear</c>.
///         </item>
///         <item>
///             Never guess: an unsure answer asks the player only for "it" when Jev leaned to an object and
///             the clause names nothing; otherwise the word is left as typed.
///         </item>
///     </list>
///     The questions go to Jev in parallel, so the two calls cost one round trip. There is deliberately no
///     verb-fit step ("close it" can't mean the leaflet): every way of adding one was measured on the corpus and
///     cost more real answers than it fixed; see the corpus README.
/// </summary>
/// <param name="jev">The shared Jev client.</param>
/// <param name="feature">Names the caller in Jev failure reports.</param>
/// <param name="model">The Jev model; the thresholds were tuned on <see cref="Model" />.</param>
public sealed class ScopedPronounResolver(IJevClient jev, string feature = ScopedPronounResolver.Feature,
    string model = ScopedPronounResolver.Model)
{
    public const string Feature = "pronoun-resolver";

    /// <summary>The model the thresholds were tuned on. Move it only after rerunning the pronoun corpus.</summary>
    public const string Model = "jev-1.16.0";

    /// <summary>The choice must be at least this sure to name an object (tuned on the dev half of the players).</summary>
    public const double ChoiceThreshold = 0.7;

    /// <summary>P(game_thing) the gate needs before any object is named.</summary>
    public const double GateThreshold = 0.8;

    private const string NotAReference = "not_a_reference";
    private const string Unclear = "unclear";

    private const string GameThing = "game_thing";

    private const string NotAReferenceDescription =
        "the word does not stand in for any thing or person here: it points at the word after it (as in 'that joke', " +
        "'this place'), joins a clause (as in 'tell him that I am lost'), or refers to nothing (as in 'what time is " +
        "it', 'it is dark')";

    private const string UnclearDescription =
        "it stands in for something, but it is not clear which of these, or it is none of them";

    private static readonly IReadOnlyDictionary<string, string> GateOptions = new Dictionary<string, string>
    {
        [GameThing] = "an object, creature or place in the game world (something the player could look at, take, " +
                      "open, attack, go to, and so on)",
        ["not_a_thing"] = "nothing: the player is reacting or expressing a feeling ('this sucks', 'I knew it', " +
                          "'that's it?'), the word stands for an action or a statement ('do it again', 'I said " +
                          "that'), it points at the next word ('that joke'), or it is empty ('what time is it', " +
                          "'it is dark')",
        ["outside_game"] = "something outside the game world: the game itself, the AI or narrator, the real world, " +
                           "or something that only exists in the player's imagination or in a story they are telling"
    };

    public string Name => $"two-question ({model})";

    /// <summary>
    ///     One answer per pronoun in the command, in <see cref="PronounSlots.Find" /> order; empty when there is
    ///     none. Null when Jev gave no answer (no key, an error, a timeout): the caller falls back.
    /// </summary>
    public async Task<IReadOnlyList<SlotResolution>?> ResolveAsync(PronounQuery query,
        CancellationToken cancellationToken = default)
    {
        var found = PronounSlots.Find(query.Command);
        var plans = found.Select(s => Plan(query, s)).ToList();

        var choice = new Dictionary<string, JevQuestion>();
        var gate = new Dictionary<string, JevQuestion>();
        for (var k = 0; k < found.Count; k++)
        {
            if (plans[k].Rule is not null)
                continue;

            var s = found[k];
            var marked = PronounSlots.Marked(query.Command, s);
            var options = plans[k].Offered.ToDictionary(o => o.Id, o => o.Description);
            options[NotAReference] = NotAReferenceDescription;
            options[Unclear] = UnclearDescription;
            choice[$"s{k}"] = JevQuestion.Choice(
                $"The player typed: \"{marked}\". Does the bracketed word '{s.Word}' stand in for a thing, person or " +
                "group that was mentioned just before or is present here? If so, choose which one. If it does not " +
                "stand in for anything (for example 'that' in 'that joke' or in 'tell him that I am lost', or 'it' " +
                "in 'what time is it'), choose not_a_reference." + SeveralThingsShown(query, s), options);
            gate[$"s{k}"] = JevQuestion.Choice(
                $"The player typed: \"{marked}\". What kind of thing does the bracketed word '{s.Word}' stand for?",
                GateOptions);
        }

        var state = State(query);
        var choiceTask = Ask(choice, state, cancellationToken);
        var gateTask = Ask(gate, state, cancellationToken);
        await Task.WhenAll(choiceTask, gateTask);

        // Half an answer is no answer: deciding on the choice without the gate would undo the gate.
        if (choiceTask.Result is not { } choices || gateTask.Result is not { } gates)
            return null;

        return found.Select((s, k) => plans[k].Rule ?? Decide(query, s,
            choices.GetValueOrDefault($"s{k}"),
            gates.GetValueOrDefault($"s{k}"))).ToList();
    }

    /// <summary>
    ///     "open sack", "take it": the reply showed two things in the sack, and Jev, left to guess between the sack
    ///     and what was in it, named neither, so the game asked. What it was missing is how the game's players use
    ///     the word: for the thing their command acted on, not for one of several things a reply shows, unless the
    ///     new command only fits one of those ("eat it" is still the lunch). Said only when several were shown: one
    ///     thing shown is what "it" most often means ("open mailbox", "take it" is the leaflet), and saying this of
    ///     every "it" made four corpus answers wrong.
    /// </summary>
    private static string SeveralThingsShown(PronounQuery query, FoundPronoun s)
    {
        if (s.Word != "it" || query.ShownInside is not { Count: > 1 } shown ||
            query.Candidates.FirstOrDefault(c => c.Id == query.LastActedOn) is not { } container)
            return "";

        var names = shown.Select(id => query.Candidates.First(c => c.Id == id).Name);
        return $" The game has just shown {shown.Count} things in the {container.Name}: the " +
               $"{string.Join(" and the ", names)}. 'it' is one thing. Where the command fits the {container.Name} " +
               $"as well as the things shown in it, 'it' is the {container.Name}, the thing the player's last " +
               $"command acted on, and not one of the {shown.Count} things shown. Where the command does not fit " +
               $"the {container.Name}, this says nothing.";
    }

    /// <summary>The candidates Jev is offered for one word, or the rule that settles it without Jev.</summary>
    private static (SlotResolution? Rule, IReadOnlyList<PronounCandidate> Offered) Plan(PronounQuery query,
        FoundPronoun s)
    {
        if (PronounSlots.Demonstratives.Contains(s.Word))
        {
            var next = PronounSlots.WordsAfter(query.Command, s);
            foreach (var noun in query.Candidates.SelectMany(o => o.Nouns))
            {
                var nw = noun.ToLowerInvariant().Split(' ');
                if (next.Take(nw.Length).SequenceEqual(nw) || (nw.Length > 1 && next.Take(1).SequenceEqual(nw.Take(1))))
                    return (SlotResolution.Leave(
                        $"rule: determiner ('{s.Word} {string.Join(' ', next.Take(nw.Length))}')"), []);
            }
        }

        var named = PronounSlots.ThingsNamedInClauseOf(query.Command, s);
        var offered = query.Candidates
            .Where(o => !PronounSlots.Personal.Contains(s.Word) || o.Animate)
            .Where(o => !PronounSlots.Names(named, o))
            .ToList();
        return offered.Count == 0
            ? (SlotResolution.Leave("rule: nothing in scope to refer to"), offered)
            : (null, offered);
    }

    private static SlotResolution Decide(PronounQuery query, FoundPronoun s, JevAnswer? choice,
        JevAnswer? gate)
    {
        if (choice?.Choice is null)
            return SlotResolution.Leave("no answer from Jev");

        var (answer, leaned) = Choose(choice.Choice, choice.Confidence ?? 0);
        if (answer.Kind == ResolutionKind.Leave)
            return answer;

        var gameThing = gate is null
            ? (double?)null
            : gate.Probabilities?.GetValueOrDefault(GameThing) ?? (gate.Choice == GameThing ? gate.Confidence : 0);
        if (gameThing is null || gameThing < GateThreshold)
            return SlotResolution.Leave($"gate: not a game thing ({gameThing:0.00}); the choice said {answer.Value}");

        // Only Jev can tell "drop those" from "go down those passages"; the first means several things, like "them".
        if (s.Word is "these" or "those")
            return SlotResolution.Ask($"{answer.Why}; '{s.Word}' can be several things");

        if (answer.Kind == ResolutionKind.Ask)
        {
            var clauseNamesObject =
                query.Candidates.Any(o => PronounSlots.Names(PronounSlots.ThingsNamedInClauseOf(query.Command, s), o));
            if (s.Word != "it" || clauseNamesObject || !leaned)
                return SlotResolution.Leave($"{answer.Why}; not worth asking");
        }

        return answer;
    }

    /// <summary>The object the choice names, or why it names none; and whether Jev leaned to an object.</summary>
    private static (SlotResolution Answer, bool Leaned) Choose(string choice, double confidence)
    {
        var why = $"jev: {choice} {confidence:0.00}";
        var noObject = choice is NotAReference or Unclear;
        if (choice == NotAReference && confidence >= ChoiceThreshold)
            return (SlotResolution.Leave(why), false);
        return noObject || confidence < ChoiceThreshold
            ? (SlotResolution.Ask(why), !noObject)
            : (SlotResolution.Of([choice], why), true);
    }

    private static Dictionary<string, string?> State(PronounQuery query) => new()
    {
        ["previous_command"] = string.IsNullOrEmpty(query.PreviousCommand) ? null : query.PreviousCommand,
        ["game_response"] = string.IsNullOrEmpty(query.PreviousResponse) ? null : query.PreviousResponse,
        ["command"] = query.Command,
        ["last_thing_acted_on"] = query.Candidates.FirstOrDefault(o => o.Id == query.LastActedOn)?.Description
    };

    private async Task<IReadOnlyDictionary<string, JevAnswer>?> Ask(Dictionary<string, JevQuestion> questions,
        object state, CancellationToken cancellationToken) =>
        questions.Count == 0
            ? new Dictionary<string, JevAnswer>()
            : await jev.AskAsync(feature, state, questions, model, cancellationToken);
}
