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
///             A plural word is also offered everything the player just took, and everything they just dropped, as
///             one option each, and gets one yes/no question per candidate, so "them" can be a set.
///         </item>
///         <item>
///             Never guess: an unsure answer asks the player only for "it"/"them" when Jev leaned to an object and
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

    /// <summary>A candidate joins a plural set when its yes/no answer is at least this.</summary>
    public const double SetThreshold = 0.5;

    private const string NotAReference = "not_a_reference";
    private const string Unclear = "unclear";

    /// <summary>The option that stands for every object in <see cref="PronounQuery.JustTaken" /> at once.</summary>
    private const string JustTaken = "things_just_taken";

    /// <summary>The option that stands for every object in <see cref="PronounQuery.JustDropped" /> at once.</summary>
    private const string JustDropped = "things_just_dropped";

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
        var sets = new Dictionary<string, JevQuestion>();
        for (var k = 0; k < found.Count; k++)
        {
            if (plans[k].Rule is not null)
                continue;

            var s = found[k];
            var marked = PronounSlots.Marked(query.Command, s);
            var options = plans[k].Offered.ToDictionary(o => o.Id, o => o.Description);
            foreach (var (option, run) in RunsOffered(query, s, plans[k].Offered))
                options[option] = $"all the {option.Replace('_', ' ')} by the player, together: {NamesOf(query, run)}";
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

        var state = State(query);
        var choiceTask = Ask(choice, state, cancellationToken);
        var gateTask = Ask(gate, state, cancellationToken);
        var setTask = Ask(sets, state, cancellationToken);
        await Task.WhenAll(choiceTask, gateTask, setTask);

        // Half an answer is no answer: deciding on the choice without the gate would undo the gate.
        if (choiceTask.Result is not { } choices || gateTask.Result is not { } gates || setTask.Result is not { } yesNo)
            return null;

        return found.Select((s, k) => plans[k].Rule ?? Decide(query, s, plans[k].Offered,
            choices.GetValueOrDefault($"s{k}"),
            gates.GetValueOrDefault($"s{k}"),
            PronounSlots.Plural.Contains(s.Word)
                ? plans[k].Offered.ToDictionary(o => o.Id, o => yesNo.GetValueOrDefault($"s{k}__{o.Id}")?.Noul)
                : null)).ToList();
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

        var clause = PronounSlots.ClauseOf(query.Command, s);
        var offered = query.Candidates
            .Where(o => !PronounSlots.Personal.Contains(s.Word) || o.Animate)
            .Where(o => !PronounSlots.Names(clause, o))
            .ToList();
        return offered.Count == 0
            ? (SlotResolution.Leave("rule: nothing in scope to refer to"), offered)
            : (null, offered);
    }

    private static SlotResolution Decide(PronounQuery query, FoundPronoun s, IReadOnlyList<PronounCandidate> offered,
        JevAnswer? choice, JevAnswer? gate, IReadOnlyDictionary<string, double?>? set)
    {
        if (choice?.Choice is null)
            return SlotResolution.Leave("no answer from Jev");

        var (answer, leaned) = Choose(s, offered, choice.Choice, choice.Confidence ?? 0, set, Runs(query));
        if (answer.Kind == ResolutionKind.Leave && answer.Objects.Count == 0)
            return answer;

        var gameThing = gate is null
            ? (double?)null
            : gate.Probabilities?.GetValueOrDefault(GameThing) ?? (gate.Choice == GameThing ? gate.Confidence : 0);
        if (gameThing is null || gameThing < GateThreshold)
            return SlotResolution.Leave($"gate: not a game thing ({gameThing:0.00}); the choice said {answer.Value}");

        if (answer.Kind == ResolutionKind.Ask)
        {
            var clauseNamesObject =
                query.Candidates.Any(o => PronounSlots.Names(PronounSlots.ClauseOf(query.Command, s), o));
            if (s.Word is not ("it" or "them") || clauseNamesObject || !leaned)
                return SlotResolution.Leave($"{answer.Why}; not worth asking");
        }

        return answer;
    }

    /// <summary>The object (or set) the choice names, or why it names none; and whether Jev leaned to an object.</summary>
    private static (SlotResolution Answer, bool Leaned) Choose(FoundPronoun s,
        IReadOnlyList<PronounCandidate> offered, string choice, double confidence,
        IReadOnlyDictionary<string, double?>? set, IReadOnlyDictionary<string, IReadOnlyList<string>> runs)
    {
        var why = $"jev: {choice} {confidence:0.00}";
        var noObject = choice is NotAReference or Unclear;
        if (choice == NotAReference && confidence >= ChoiceThreshold)
            return (SlotResolution.Leave(why), false);
        if (noObject || confidence < ChoiceThreshold)
            return (SlotResolution.Ask(why), !noObject);
        if (runs.TryGetValue(choice, out var run))
            return (SlotResolution.Of(run, why), true);
        if (set is null)
            return (SlotResolution.Of([choice], why), true);

        var chosen = set.Where(p => p.Value >= SetThreshold).Select(p => p.Key).ToList();

        if (chosen.Count == 0)
            return (SlotResolution.Ask("jev yes/no: no object"), true);
        if (chosen.Count == 1 && !offered.Single(o => o.Id == chosen[0]).Plural)
            return (SlotResolution.Leave($"rule: '{s.Word}' needs a plural ({chosen[0]} is singular)", chosen[0]),
                true);
        return (SlotResolution.Of(chosen, "jev yes/no: " + string.Join(", ", chosen.Select(o => $"{o} {set[o]:0.00}"))),
            true);
    }

    /// <summary>
    ///     Issue #626: after "take sack. take bottle", "them" is both, which no single object among the options can
    ///     be. So a plural word is also offered each run the game recorded, takes and drops, as one option. Jev can
    ///     still pick another: after "take candles. take book", "light them" is the candles.
    /// </summary>
    private static IEnumerable<KeyValuePair<string, IReadOnlyList<string>>> RunsOffered(PronounQuery query,
        FoundPronoun s, IReadOnlyList<PronounCandidate> offered) =>
        Runs(query).Where(run => PronounSlots.Plural.Contains(s.Word) && run.Value.Count >= 2 &&
                                 run.Value.All(id => offered.Any(o => o.Id == id)));

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> Runs(PronounQuery query) =>
        new Dictionary<string, IReadOnlyList<string>>
        {
            [JustTaken] = query.JustTaken,
            [JustDropped] = query.JustDropped
        };

    private static string NamesOf(PronounQuery query, IEnumerable<string> ids) =>
        string.Join(", ", ids.Select(id => query.Candidates.Single(o => o.Id == id).Name));

    /// <summary>
    ///     What just happened. The previous command is only the end of a run of takes or drops, so the run is sent too
    ///     when there is one; every other command sends exactly what the pronoun corpus was measured with.
    /// </summary>
    private static Dictionary<string, string?> State(PronounQuery query)
    {
        var state = new Dictionary<string, string?>
        {
            ["previous_command"] = string.IsNullOrEmpty(query.PreviousCommand) ? null : query.PreviousCommand,
            ["game_response"] = string.IsNullOrEmpty(query.PreviousResponse) ? null : query.PreviousResponse,
            ["command"] = query.Command,
            ["last_thing_acted_on"] = query.Candidates.FirstOrDefault(o => o.Id == query.LastActedOn)?.Description
        };

        if (query.JustTaken.Count + query.JustDropped.Count >= 2)
            foreach (var (name, run) in Runs(query).Where(run => run.Value.Count > 0))
                state[name] = NamesOf(query, run);

        return state;
    }

    private async Task<IReadOnlyDictionary<string, JevAnswer>?> Ask(Dictionary<string, JevQuestion> questions,
        object state, CancellationToken cancellationToken) =>
        questions.Count == 0
            ? new Dictionary<string, JevAnswer>()
            : await jev.AskAsync(feature, state, questions, model, cancellationToken);
}
