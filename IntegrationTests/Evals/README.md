# Model evals

The `[Explicit]` fixtures in this project call real models: OpenAI, Jev and the Floyd Lambda. They are how a
model, prompt or pin change is judged before it ships. They cost money, so:

- **Nothing runs them on a schedule, and CI never runs them.** A run is always one a person started.
- **Every run has a hard cap** on calls to each provider. The cap counts real calls and refuses the next one
  before it is sent.

The normal `dotnet test IntegrationTests` (what CI runs) calls nothing: it runs only the offline tests that
keep the corpora, the catalog, the grading rules and the playthrough scripts sound.

## Running

From the repository root:

```bash
dotnet run scripts/eval.cs -- plan
```

lists every suite with its tier, its number of cases and an estimate of its calls. Then:

```bash
dotnet run scripts/eval.cs -- run smoke --max-openai 10 --max-jev 5
```

```bash
dotnet run scripts/eval.cs -- run ParserRealInputTests --max-openai 150
```

A target is a fixture's class name or a tier (`smoke`, `evals`, `samples`). The script will not start unless
you give a cap for every provider the targets use, and a provider you give no cap for is capped at **zero**:
a Jev suite cannot fall back to a paid OpenAI model you did not allow. If a cap is below the estimate the
script refuses, unless you add `--allow-partial` to run what fits.

Exit code: 0 ok, 1 regressed, 2 incomplete (the cap stopped some cases), 64 not started.

Keys come from the environment, then `EVAL_ENV_FILE` (default `~/Dropbox/env`), then a `.env` at the
repository root: `OPEN_AI_KEY`, `TYPESAFE_API_KEY`. Suites marked "AWS" in the plan need credentials for the
delve account (`AWS_PROFILE=delve` is assumed when the environment names none).

On GitHub, the **Model evals** workflow (`.github/workflows/evals.yml`) does the same from the Actions tab. It
has only a manual trigger; you type the caps when you start it.

### From the IDE

Running a fixture or a single case from Rider works as before, under small default caps: 25 OpenAI calls,
300 Jev calls, 25 Lambda invocations per test run. Past a cap the remaining cases are skipped, not failed.
Raise one for a run with `EVAL_MAX_OPENAI_CALLS`, `EVAL_MAX_JEV_CALLS` or `EVAL_MAX_LAMBDA_CALLS`. A value
that is not a whole number stops the run; it never means "no limit".

## Tiers

| Tier | For | When |
|---|---|---|
| `smoke` | Each pinned model answers; each client works. About 8 OpenAI calls. | After changing a model id, a key or client code. Before anything bigger. |
| `eval` | Graded cases. The result is a pass rate against a baseline. | Before changing a model, a prompt, or the code around one. |
| `sample` | Prose printed for a person to read (search the output for `EVAL`). Fails only when plainly broken. | When changing the narrator's or Floyd's prompt or model. |
| `tool` | Writes a report, or checks AWS itself. | By name, when you need it. Never part of a run. |

`catalog.json` says which fixture is which and roughly what one case calls. `EvalCatalogTests` (in CI) fails
when an `[Explicit]` fixture is missing from it, so a new live fixture cannot be added without saying what
it costs.

## What a run tells you

At the end of a run, and in `IntegrationTests/eval-results/eval-<time>.json` (not committed):

```
EVAL RESULTS
  ParserRealInputTests: OK  135/142 passed (95.1 %, baseline 94.4 %)
      now passing: parser-real-031
      known failures: 7
  calls:
      openai: 142 of 150 allowed, 61,204 tokens in, 4,118 out
  overall: OK
```

- **Baseline.** `Baselines/<Fixture>.json` (committed) lists the cases a fixture is known to fail and in how
  many of the accepted runs. A case on that list that fails again is a **warning**. A case not on it that
  fails is a **new failure**: it is red, and it makes the suite `regressed` once there are more of them than
  the fixture's `tolerance` in the catalog (0 unless set). A model is not deterministic; tolerance is how
  much of that a suite is allowed before it counts.
- **Accepting a run.** Add `--baseline write` to make the run the baseline, or `--baseline merge` to add it to
  the runs already accepted (do this a few times and a case that fails one run in three is listed as such).
  The file changes; commit it, and the diff is the record of what the model change did. A run the cap cut
  short, or one that ran fewer cases than the baseline has, never replaces a baseline.
- **No baseline yet.** Until a suite has been run once with `--baseline write`, every failure is new and the
  verdict is `no baseline`. No baseline is committed yet: none of these suites has been run since this was
  built.
- **Tokens.** OpenAI and Jev report them; multiply by the current prices for the cost. The Lambda does not.
- **Models.** The results file records every model id in effect, and `OPENAI_MODEL` if it was set, so two
  files can be compared knowing what produced each. To try another model without changing code:
  `OPENAI_MODEL=<id> dotnet run scripts/eval.cs -- run ...` (do not use `--baseline` on such a run unless you
  mean to adopt it).

`PronounCorpusEngineTests` keeps its own list of known failures (`Pronouns/Corpus/known-failures.*.tsv`),
which works per pronoun rather than per case. Those show here as skipped.

## Prose

The narrator and Floyd are graded in two layers (`Prose.cs`):

1. **Rules that fail a case**: empty, the "narrator is silent" fallback, too long, markdown, an unfilled
   placeholder, talk of being an AI. Tested offline in `ProseTests`.
2. **A judge that only keeps score**: Jev is asked yes/no questions about each reply (did it claim the failed
   action worked? did it invent something in the room? did it break the fiction?) and the answers are
   recorded as scores from 0 to 1 beside the baseline's. They never fail a case. The judge has not been
   checked against a person's reading yet, so treat a score as a trend. It is Jev, so it adds nothing to the
   OpenAI bill, and it is skipped when there is no Jev key.

## Whole games

`LivePlaythroughTests` plays a short script of Zork I and of Planetfall through the constructor the deployed
game uses, with every model live, and checks the state of the game after each line (where the player is,
what they hold, what is open or lit), never the wording. `PlaythroughScriptTests` (in CI) plays the same
scripts with the correct parse of each line supplied, to prove every checkpoint can be reached: so a failed
checkpoint in the live run is a model's misreading, not a broken script.

## Adding a live fixture

1. Mark the class `[Explicit("...")]` and say in the reason what it calls.
2. Add it to `catalog.json` with its tier and calls per case. `EvalCatalogTests` will insist.
3. Give every case a name that is the same in every run (`SetName`), never one built from a hash or a
   counter: the name is the case's identity in the baseline.
4. Build clients the usual way. Every OpenAI `ChatClient` made by `OpenAIEndpointSettings.CreateClient`,
   every `JevClient` and both Lambda invocations in `ChatLambda` report to `AiCallMeter`, which is where the
   cap is enforced. A new kind of paid call must report there too (`UnitTests/AiCallMeterTests`).

## Not done yet

- **Real inputs for the conversation gate.** `JevVersusLambdaOnRealInputs` compares the Jev gate with the
  Lambda on a file of logged inputs (`JEV_INPUTS`), and the gate's threshold was measured on 472 of them, but
  those inputs are not in the repository. Committing them publishes more of what players typed, which is a
  decision for the repository's owner, not for a test.
- **Talking to Floyd in a whole game.** His replies come from the Lambda, which a script cannot stand in
  for, so the Planetfall playthrough stops at waking him.
