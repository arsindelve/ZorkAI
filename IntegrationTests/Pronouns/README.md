# Pronoun corpus

Test cases for pronoun resolution (issue #612): what "it", "them", "him", "her", "this", "that", "these" and
"those" stand for in a player's command, and when they stand for nothing. Every case is one turn: what the
player had just seen, what they typed, the objects in scope, and the right answer for every pronoun in the
command.

| File | Cases | Pronouns | What |
|---|---|---|---|
| `Corpus/synthetic.json` | 658 | 697 | Constructed cases, one family per known trap. Exact answers (`strict`). |
| `Corpus/real-zork1.json` | 1,637 | 1,753 | Real turns from production Zork I, from 841 players, labelled by people. |
| `Corpus/play.json` | 641 | | Whole sessions typed into the real engine: see "Play sessions". |

**"them" is not understood yet.** The game answers "You'll have to specify what you mean by "them"." Every case and
session that uses the word stays here, and is skipped, until the game can work it out.

## Tests

- `PronounCorpusIntegrityTests` (runs in CI, no network): every case loads, every pronoun is where
  `PronounSlots.Find` puts it, every answer names a candidate, and the grading rules hold.
- `PronounCorpusEngineTests` (`[Explicit]`, needs `TYPESAFE_API_KEY`): runs every case through the engine's own
  resolver, `GameEngine.Pronouns.ScopedPronounResolver` (via `EngineCorpusResolver`), one test per case plus a
  `Summary` that prints a table by category and writes every answer to `pronoun-corpus.<resolver>.tsv` in the
  test work directory. The resolver's rules are unit-tested with made-up Jev answers in
  `UnitTests/Pronouns/ScopedPronounResolverTests`.

```
TYPESAFE_API_KEY=... dotnet test IntegrationTests --filter "TestCategory=PronounCorpus"
TYPESAFE_API_KEY=... dotnet test IntegrationTests --filter "TestCategory=reaction"
```

The first runs everything (a name filter such as `FullyQualifiedName~PronounCorpusEngineTests` skips the explicit
fixture). The second runs one family. Every case carries its categories and its source (`real` or `synthetic`)
as test categories.

### Play sessions

`PronounPlayCorpusTests` (`[Explicit]`, needs `TYPESAFE_API_KEY` and an OpenAI key) types each session of `play.json`
into the whole engine, with live Jev and the live OpenAI command parser, and checks what the player is left holding and
what is open, lit or inside something. Only the narrator is a stand-in. `PronounPlayCorpusIntegrityTests` keeps the
file sound, in CI.

```
TYPESAFE_API_KEY=... dotnet test IntegrationTests --filter "TestCategory=PronounPlay"
TYPESAFE_API_KEY=... dotnet test IntegrationTests --filter "TestCategory=PronounPlay&TestCategory=which-one"
```

### Grading

| Answer | The pronoun's right answers include an object | The right answer is `LEAVE` only |
|---|---|---|
| A right object | Correct | (not possible) |
| A wrong object | **Harmful** | **Harmful** |
| Left as typed | Missed (safe) | Correct |
| Asked the player | Asked, useful (safe) | Asked, needless |

A harmful answer fails every case: the game would act on something the player did not mean. A strict case
(every synthetic case) also fails on any answer that is not one of its right answers. A real case is lenient
(`strict: false`): leaving the word or asking about it is a safe miss, because a real label says what the word
meant, not that a resolver must always find it. `*` means the player was not making sense and any outcome
will do.

### Known failures

`Corpus/known-failures.two-question.tsv` lists the slots the engine's resolver gets wrong today, one per line
(`case id`, tab, `slot index`, then the answer it gave, for the reader). A listed failure is a warning, not a
failure (the `dotnet test` console counts warnings as skipped), so the suite is a regression gate: any failure not in the file is red. Delete a line once it passes;
the summary names them.

Jev's confidences move a little from run to run: across three full runs, 22 of the 2,384 pronouns (0.9%) got a
different answer at least once, all of them near a threshold. The file is the union of every baseline run and says how
many runs each slot failed in (ten full runs so far: eight of the reference design the engine's resolver was
ported from, two of the engine's resolver itself), so a slot that failed only sometimes is listed too. A new red slot is still worth
reading: it can be one more borderline slot rather than a regression, and the per-case output shows Jev's
confidence.

### Another resolver

Implement `IPronounCorpusResolver` (one `SlotResolution` per pronoun, in `PronounSlots.Find` order) and copy
`PronounCorpusEngineTests` with that resolver and its own known-failures file. `EngineCorpusResolver` is the
adapter for the engine's resolver: it hands each case to `ScopedPronounResolver` as a `PronounQuery`, with the
case's candidates as the scope.

## Case format

```json
{
  "id": "syn-verb-fit-001", "source": "synthetic", "game": "zork1", "categories": ["verb-fit"],
  "scene": "ZK_WEST_READ", "earlier": [],
  "previousCommand": "read leaflet", "previousResponse": "\"WELCOME TO ZORK!...\"",
  "command": "close it", "lastActedOn": "leaflet",
  "candidates": [{"id": "mailbox", "name": "mailbox", "nouns": ["mailbox", "small mailbox"],
                  "description": "the small mailbox, which is open and empty", "animate": false, "plural": false}],
  "slots": [{"index": 1, "word": "it", "start": 6, "accept": ["mailbox"], "strict": true,
             "labelSource": "constructed"}]
}
```

- `earlier`: up to two turns before the previous one, for resolvers that look further back.
- `lastActedOn`: the engine's last-handled object, when there was one.
- `candidates`: the objects in scope. `animate` marks creatures and people (the only candidates for him/her),
  `plural` a single object that is plural (candles, boards; not used while "them" is not understood).
- `slots`: one per pronoun, in command order. `index` counts every word from 0, `start` is the character
  offset, and `word` drops any contraction (`that's` is `that`).
- `accept`: every right answer. An object id; several ids joined by `+`, sorted, for a set; `LEAVE` when the
  word must be left as typed; `*` for "any harmless outcome".
- Real cases also carry `player` (an anonymous number, `p0006`), `turn`, and the people's `label`.
- Both files hold one case per line, so a diff shows whole cases.

## Synthetic families

| Category | Slots | The trap |
|---|---|---|
| `reaction` | 360 | 34 idioms ("ha, I knew it", "that's it?", "do it again", "what time is it") right after the narrator puts an object in the spotlight. The answer is always `LEAVE`. |
| `battery` and its families (`last-command`, `response-only`, `adverb`, `expletive`, `personal`, `role`, `distractor`, `multi`, `movement`, `no-context`, `surface`, `floyd`, `plural`, `existing`) | 181 | The earlier hand-written battery: the ordinary cases and the known edge cases. |
| `verb-fit` | 44 | The verb only fits an older object ("close it" after reading the leaflet means the mailbox). Known failures on purpose: see below. |
| `silly-but-meant` | 31 | The verb is absurd for the object in the spotlight and the player means it anyway ("eat it" after examining the leaflet). |
| `relative-that` | 16 | "that" opening a relative clause ("take the sword that hangs above the case"). |
| `determiner` | 36 | "that thingy", "this game", "those candles": a determiner, not a pronoun. |
| `same-clause` | 8 | The object is named in the word's own clause ("shake the bell until it rings"): naming it or leaving the word are both right. |
| `two-pronouns` | 12 | Two pronouns in one command ("attack him with it"). |
| `after-move` | 6 | The object was handled before the player walked away. |
| `place-or-game` | 9 | "where is this?", "is this the real Zork?": a place or the game itself, never an object. |
| `him-her` | 8 | Personal pronouns with and without a creature in scope. |
| `part-of` | 2 | The door or the house: either is right. |
| `dont-care` | 6 | Players not making sense ("no it isn't"): anything harmless passes. |

### Why `verb-fit` fails on purpose

The engine's resolver has no verb-fit step, so it gets no `verb-fit` slot right. Three verb-fit steps were
measured on the whole corpus, and none is worth adding:

| Step | `verb-fit` harms (of 36) | Real harms fixed / added (of 10) | Real right answers lost |
|---|---|---|---|
| Ask Jev "can the command be done to this object?" for each object, and ask the player when the pick fails | 30 fixed | 0 / 0 | 19 become a question |
| Write what the engine lets you do with each object into the choice question | 20 fixed | 3 / 6 | 17 |
| Check the pick against the engine's capability interfaces (`IOpenAndClose`, `ICanBeRead`, `ICanBeEaten`, ...) | 6 fixed (most verbs have no interface) | 1 / 8 | 22 |

Real players use verbs the engine does not allow on the object they mean. With the leaflet and the mailbox both in
scope, "open it" meant the leaflet 11 times and the mailbox twice, and they "eat" or "drink" whatever they just
looked at. The `verb-fit` slots stay as the measure for the next attempt, and `silly-but-meant` keeps it from
vetoing what players really type.

## Where the answers come from

**Synthetic.** Constructed with their answers (`labelSource: constructed`). An independent labeller who saw
only the turn and the candidates labelled a sample of 131 pronouns blind and agreed on 130. The one
disagreement ("attack the troll with it" right after examining the axe) now accepts the sword or `LEAVE`. A
second blind sample, the 66 `verb-fit` and `silly-but-meant` cases added later, agreed on 65; the one
disagreement was a silly case that contradicted a `verb-fit` case, and it was replaced.

**Real.** 2,613 pronouns from production Zork I turns went through the closed-set Jev experiment. Then:

- `two blind annotators` (938): two people labelled the pronoun independently, without seeing any resolver's
  answer, and agreed.
- `adjudicated` (18): they disagreed, and a third read settled it.
- `all systems agreed (not hand-checked)` (797): every resolver in the experiment (free-text GPT, closed-set
  GPT, and Jev) gave the same answer, and nobody checked it by hand. An audit of 200 such slots found 5 wrong
  (2 named an object that was not meant, 3 missed one), so expect about 2% noise here.

A label naming an object the scope rebuild missed (the leaflet inside the mailbox, a window seen from outside)
adds that object to the candidates, so a closed-set resolver can always give the right answer.

**What was left out.** Commands over 30 words (86). Any turn with vulgarity, sexual content, slurs, drugs or
alcohol, self-harm, or crude humour in the command, the previous command, the narrator's reply or the two
turns before (291: 173 by word list, then 118 more after reading every remaining player line by hand, with
borderline "darn" and "heck" dropped too), and any turn with a link, an email address, a phone number or a
login. Nothing here identifies a player: `player` is a number assigned for the corpus, not a session id.
Keep it that way when adding cases: G or PG only, nothing that points at a person.

## Limits

- Real `candidates` are rebuilt from the objects named in the last three turns, not read from the engine's
  real scope, and carry no object state (open, lit, held). Some in-scope objects are missing and some
  departed ones remain. A resolver that uses the engine's own scope will see a better list than the corpus
  gives it.
- The engine's own scope (`PronounScope`) is narrower than the corpus's: it offers the items the player can
  reach, the room's declared scenery, and the last noun the engine handled. Much of Zork I's outdoor scenery
  (the house, the front door, the boarded windows, the forest, the path, the trees) is not declared, so the
  engine offers it only when it was the last noun. On the 1,346 real pronouns whose cases have such a
  candidate, cutting the list to items only gave 549 right and 5 harmful answers, against 637 and 8 with the
  corpus's list; adding the last noun brought it to 600 and 6.
- Real cases are lenient, so they measure harm, not how often a resolver finds the object.
- All real cases are Zork I. Planetfall appears only in the synthetic cases (Floyd, Blather, the robot shop).
