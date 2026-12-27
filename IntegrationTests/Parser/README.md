# Parser real-input cases

`real-zork1-commands.json`: 142 commands that players of production Zork I typed, each with the room it
makes sense in and the parse it should get. `OpenAIParserTests` holds the commands we thought of; these are
the ones players did, with their spelling ("open mainlbox"), their manners ("ah, ah, ah, alright. examine
mailbox, if you please.") and their habit of narrating themselves ("i run north as fast as i can.").

Run them (one OpenAI call a case):

```bash
dotnet run scripts/eval.cs -- run ParserRealInputTests --max-openai 150
```

## Where they came from

Every input is already published in `../Pronouns/Corpus/real-zork1.json` (the player's command, the one before
it, or an earlier one in the same turn record), which was filtered before it was committed. No new player
text is added here, and `ParserCorpusIntegrityTests` fails if an input is not in that file. From its 3,139
distinct commands these were chosen by hand:

- only commands that reach the AI parser (a bare direction, `look`, `inventory` and the like are answered by
  the game itself and never cost a parser call; the integrity test checks this too);
- no pronouns, which are resolved before the parser sees the line;
- only commands with one defensible parse. "what is a grue?", "keep walking" and "i cast fireball" are real
  and common, and are left out because there is no right answer to grade against.

So this is a sample of what players type **that has a right answer**, weighted like they are: a third of it
is the mailbox. It is not a sample of everything they type.

## A case

```json
{"id": "parser-real-035", "input": "smash the mailbox with a machete", "room": "WestOfHouse", "intent": "act",
 "verbs": ["attack", "hit", "kick", "punch", "smash", "break", "destroy", "strike", "kill"],
 "nouns": [["mailbox", "mail box", "small mailbox"], ["machete"]], "prepositions": ["with"], "category": "two nouns"}
```

The parser's answer is graded on its tags (`ParserCorpus.Problems`): the `<intent>` must be the one given,
and so must a move's `<direction>`; the `<verb>` must be one of `verbs`; there must be exactly one `<noun>`
for each entry of `nouns`, each matching one of that entry's names (a leading "the" is ignored); two nouns
need one of `prepositions`. Verbs are listed generously, because the engine matches verbs by synonym;
intents and nouns are strict, because a wrong one sends the command to the wrong place.

## How far to trust the labels

They were written by one annotator from the parser's prompt and the game's vocabulary, and **the suite has
not been run against the live parser yet**. Expect the first run to show two kinds of failure: the parser
being wrong, and a label being too strict (a verb synonym not listed, a typo the parser passes through
unchanged where the label wants it corrected). Read the failures, fix the labels that are wrong, then
accept the rest as the baseline with `--baseline write`. The catalog gives the suite a tolerance of 2 new
failures for the model's own run-to-run variation.

Never reuse an id, and never edit a case's input: add a new case instead.
