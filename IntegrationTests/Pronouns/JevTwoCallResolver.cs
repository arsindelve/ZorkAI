using ZorkAI.Jev;

namespace IntegrationTests.Pronouns;

/// <summary>
///     The two-call pronoun design for issue #612, as measured on real player input. It is the reference the corpus
///     was scored against, not engine code. For each pronoun:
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
///             Plural words then get one yes/no question per candidate, so "them" can be a set.
///         </item>
///         <item>
///             Never guess: an unsure answer asks the player only for "it"/"them" when Jev leaned to an object and
///             the clause names nothing; otherwise the word is left as typed.
///         </item>
///     </list>
///     The gate and the choice go to Jev in parallel, so the two calls cost one round trip.
/// </summary>
public sealed class JevTwoCallResolver(IJevClient jev, string model = JevTwoCallResolver.Model) : IPronounCorpusResolver
{
    /// <summary>The model the thresholds were tuned on.</summary>
    public const string Model = "jev-1.16.0";

    /// <summary>The choice must be at least this sure to name an object (tuned on the dev half of the players).</summary>
    public const double ChoiceThreshold = 0.7;

    /// <summary>P(game_thing) the gate needs before any object is named.</summary>
    public const double GateThreshold = 0.8;

    /// <summary>A candidate joins a plural set when its yes/no answer is at least this.</summary>
    public const double SetThreshold = 0.5;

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

    public string Name => $"jev-two-call ({model})";

    public async Task<IReadOnlyList<SlotResolution>> ResolveAsync(PronounCase c, CancellationToken cancellationToken)
    {
        var found = PronounSlots.Find(c.Command);
        var plans = found.Select(s => Plan(c, s)).ToList();

        var choice = new Dictionary<string, JevQuestion>();
        var gate = new Dictionary<string, JevQuestion>();
        var sets = new Dictionary<string, JevQuestion>();
        for (var k = 0; k < found.Count; k++)
        {
            if (plans[k].Rule is not null)
                continue;

            var s = found[k];
            var marked = PronounSlots.Marked(c.Command, s);
            var options = plans[k].Offered.ToDictionary(o => o.Id, o => o.Description);
            options[NotAReference] = NotAReferenceDescription;
            options[Unclear] = UnclearDescription;
            choice[$"s{k}"] = JevQuestion.Choice(
                $"The player typed: \"{marked}\". Does the bracketed word '{s.Word}' stand in for a thing, person or " +
                "group that was mentioned just before or is present here? If so, choose which one. If it does not " +
                "stand in for anything (for example 'that' in 'that joke' or in 'tell him that I am lost', or 'it' " +
                "in 'what time is it'), choose not_a_reference.", options);
            gate[$"s{k}"] = JevQuestion.Choice(
                $"The player typed: \"{marked}\". What kind of thing does the bracketed word '{s.Word}' stand for?",
                GateOptions);
            if (PronounSlots.Plural.Contains(s.Word))
                foreach (var o in plans[k].Offered)
                    sets[$"s{k}__{o.Id}"] = JevQuestion.Noul(
                        $"The player typed: \"{marked}\". Does the bracketed word '{s.Word}' refer to, or include, " +
                        $"the {o.Name}?",
                        $"'{s.Word}' refers to or includes the {o.Name}",
                        $"'{s.Word}' does not refer to the {o.Name}, or does not refer to anything");
        }

        var state = State(c);
        var choiceTask = Ask(choice, state, cancellationToken);
        var gateTask = Ask(gate, state, cancellationToken);
        var setTask = Ask(sets, state, cancellationToken);
        await Task.WhenAll(choiceTask, gateTask, setTask);

        return found.Select((s, k) => plans[k].Rule ?? Decide(c, s, plans[k].Offered,
            choiceTask.Result?.GetValueOrDefault($"s{k}"),
            gateTask.Result?.GetValueOrDefault($"s{k}"),
            setTask.Result is { } a && PronounSlots.Plural.Contains(s.Word)
                ? plans[k].Offered.ToDictionary(o => o.Id, o => a.GetValueOrDefault($"s{k}__{o.Id}")?.Noul)
                : null)).ToList();
    }

    /// <summary>The candidates Jev is offered for one word, or the rule that settles it without Jev.</summary>
    private static (SlotResolution? Rule, IReadOnlyList<PronounCandidate> Offered) Plan(PronounCase c, FoundSlot s)
    {
        if (PronounSlots.Demonstratives.Contains(s.Word))
        {
            var next = PronounSlots.WordsAfter(c.Command, s);
            foreach (var noun in c.Candidates.SelectMany(o => o.Nouns))
            {
                var nw = noun.ToLowerInvariant().Split(' ');
                if (next.Take(nw.Length).SequenceEqual(nw) || (nw.Length > 1 && next.Take(1).SequenceEqual(nw.Take(1))))
                    return (SlotResolution.Leave($"rule: determiner ('{s.Word} {string.Join(' ', next.Take(nw.Length))}')"), []);
            }
        }

        var clause = PronounSlots.ClauseOf(c.Command, s);
        var offered = c.Candidates
            .Where(o => !PronounSlots.Personal.Contains(s.Word) || o.Animate)
            .Where(o => !PronounSlots.Names(clause, o))
            .ToList();
        return offered.Count == 0 ? (SlotResolution.Leave("rule: nothing in scope to refer to"), offered) : (null, offered);
    }

    private static SlotResolution Decide(PronounCase c, FoundSlot s, IReadOnlyList<PronounCandidate> offered,
        JevAnswer? choice, JevAnswer? gate, IReadOnlyDictionary<string, double?>? set)
    {
        if (choice?.Choice is null)
            return SlotResolution.Leave("no answer from Jev");

        var (answer, leaned) = Choose(s, offered, choice.Choice, choice.Confidence ?? 0, set);
        if (answer.Kind == ResolutionKind.Leave)
            return answer;

        var gameThing = gate is null ? (double?)null
            : gate.Probabilities?.GetValueOrDefault(GameThing) ?? (gate.Choice == GameThing ? gate.Confidence : 0);
        if (gameThing is null || gameThing < GateThreshold)
            return SlotResolution.Leave($"gate: not a game thing ({gameThing:0.00}); the choice said {answer.Value}");

        if (answer.Kind == ResolutionKind.Ask)
        {
            var clauseNamesObject = c.Candidates.Any(o => PronounSlots.Names(PronounSlots.ClauseOf(c.Command, s), o));
            if (s.Word is not ("it" or "them") || clauseNamesObject || !leaned)
                return SlotResolution.Leave($"{answer.Why}; not worth asking");
        }

        return answer;
    }

    /// <summary>The object (or set) the choice names, or why it names none; and whether Jev leaned to an object.</summary>
    private static (SlotResolution Answer, bool Leaned) Choose(FoundSlot s, IReadOnlyList<PronounCandidate> offered,
        string choice, double confidence, IReadOnlyDictionary<string, double?>? set)
    {
        var why = $"jev: {choice} {confidence:0.00}";
        var noObject = choice is NotAReference or Unclear;
        if (choice == NotAReference && confidence >= ChoiceThreshold)
            return (SlotResolution.Leave(why), false);
        if (noObject || confidence < ChoiceThreshold)
            return (SlotResolution.Ask(why), !noObject);
        if (set is null)
            return (SlotResolution.Of([choice], why), true);

        var chosen = set.Where(p => p.Value >= SetThreshold).Select(p => p.Key).ToList();
        if (chosen.Count == 0)
            return (SlotResolution.Ask("jev yes/no: no object"), true);
        if (chosen.Count == 1 && !offered.Single(o => o.Id == chosen[0]).Plural)
            return (SlotResolution.Leave($"rule: '{s.Word}' needs a plural ({chosen[0]} is singular)"), true);
        return (SlotResolution.Of(chosen, "jev yes/no: " + string.Join(", ", chosen.Select(o => $"{o} {set[o]:0.00}"))), true);
    }

    private static Dictionary<string, string?> State(PronounCase c) => new()
    {
        ["previous_command"] = string.IsNullOrEmpty(c.PreviousCommand) ? null : c.PreviousCommand,
        ["game_response"] = string.IsNullOrEmpty(c.PreviousResponse) ? null : c.PreviousResponse,
        ["command"] = c.Command,
        ["last_thing_acted_on"] = c.Candidates.FirstOrDefault(o => o.Id == c.LastActedOn)?.Description
    };

    private async Task<IReadOnlyDictionary<string, JevAnswer>?> Ask(Dictionary<string, JevQuestion> questions,
        object state, CancellationToken cancellationToken) =>
        questions.Count == 0
            ? new Dictionary<string, JevAnswer>()
            : await jev.AskAsync("pronoun-corpus", state, questions, model, cancellationToken);
}
