using Model;
using Model.Interface;
using Model.Item;

namespace GameEngine;

/// <summary>
///     The text rules for telling who the player is speaking to and what they said: "floyd, go north",
///     "say hello", a quoted line. Nothing here looks at the game; it only reads the words.
///     <see cref="ConversationHandler" /> decides what to do with the answers.
/// </summary>
internal static class DirectAddress
{
    /// <summary>
    /// True when the command's first word is a verb the game itself acts on. Drawn from
    /// <see cref="Verbs"/>, the codebase's stated single source of truth for verb families, so a
    /// synonym added there is honored here without a second list to maintain.
    /// </summary>
    internal static bool OpensWithAGameVerb(string input)
    {
        string[][] families =
        [
            Verbs.ExamineVerbs, Verbs.LookVerbs, Verbs.TakeVerbs, Verbs.DropVerbs, Verbs.OpenVerbs,
            Verbs.CloseVerbs, Verbs.PushVerbs, Verbs.MoveVerbs, Verbs.KillVerbs, Verbs.BreakVerbs,
            Verbs.TouchVerbs, Verbs.ApplyVerbs, Verbs.ThrowVerbs, Verbs.GiveVerbs, Verbs.ShowVerbs
        ];

        return families.SelectMany(family => family)
            .Concat(["search", "turn", "switch", "activate", "deactivate", "read", "smell", "oil"])
            .Any(verb => StartsWithWholeWord(input.TrimStart(), verb));
    }

    /// <summary>
    /// The "speak aloud" verbs that introduce untargeted speech ("say hello", "shout hi"). Derived
    /// from the central <see cref="Verbs.SayVerbs" /> list minus "tell", which is a *named*-address
    /// lead-in ("tell floyd …") handled by the name-based paths rather than untargeted speech.
    /// </summary>
    private static readonly string[] NamelessSpeechVerbs =
        Verbs.SayVerbs.Where(verb => verb != "tell").ToArray();

    /// <summary>
    /// Casual one-shot greetings that count as conversation when addressed to no one in particular.
    /// A bare greeting with a single present talker is routed to them ("hi" -> the NPC). Kept tight
    /// to unambiguous greetings so an ordinary command is never mistaken for one.
    /// </summary>
    private static readonly string[] BareGreetings =
        ["hello", "hi", "hey", "yo", "greetings", "howdy", "hiya", "hey there", "hello there", "hi there"];

    /// <summary>
    /// Prepositions that, right after a speak-aloud verb, name a *recipient* ("say TO guard …",
    /// "whisper TO ghost …", "yell AT them", "speak WITH her"). That is directed address to a
    /// specific (here, unknown or absent) party, not untargeted speech, so it must not be put into
    /// the present NPC's mouth. When the recipient is the present NPC, the name-based path already
    /// handled it and we never reach the nameless route.
    ///
    /// Deliberately broad: it also rejects the rare untargeted phrasing that happens to begin with
    /// one of these words ("say with feeling"). That only costs a harmless fall-through to normal
    /// parsing, which is the safe failure for an ambiguous line — better than risking a directed
    /// address being spoken at the wrong NPC.
    /// </summary>
    private static readonly string[] DirectedAddressPrepositions = ["to", "at", "with"];

    /// <summary>
    /// Recognizes the nameless conversational forms and yields the words to hand to the NPC: bare
    /// quoted speech ("…"), an untargeted speak-aloud verb ("say …"), or a bare greeting ("hi").
    /// Anything else (a real command) yields false so the input falls through to normal parsing.
    /// </summary>
    internal static bool TryExtractNamelessSpeech(string input, out string speech)
    {
        speech = string.Empty;
        var trimmed = input.Trim();
        if (trimmed.Length == 0)
            return false;

        // 1. Bare quoted speech: "you are a fool" -> you are a fool. The surrounding double quotes
        //    are a deterministic, collision-free signal — no game command is written inside quotes.
        if (TryStripQuotedSpeech(trimmed, out var quoted))
        {
            speech = quoted;
            return true;
        }

        // 2. Untargeted speak-aloud verb: "say hello" -> hello. ("say to floyd …" names a target and
        //    is handled by the name paths, so by the time we get here no name was found.) Quotes
        //    around the remainder are stripped too, so 'say "hello"' reaches the NPC as hello.
        foreach (var verb in NamelessSpeechVerbs)
        {
            if (!StartsWithWholeWord(trimmed, verb))
                continue;

            // Strip a leading comma/punctuation after the verb ("say, hello" -> hello), mirroring
            // TryStripDirectAddress. This also lets the directed-address guard below see the real
            // first word, so "say, to guard …" is recognized as directed and not routed.
            var rest = trimmed[verb.Length..].TrimStart(' ', ',', '.', '!', '?').Trim();

            // "say to guard …" / "whisper to ghost …" / "yell at X" name a recipient — directed
            // address to someone else, not untargeted speech — so leave it for normal parsing
            // instead of routing it to the present NPC.
            if (DirectedAddressPrepositions.Any(prep => StartsWithWholeWord(rest, prep)))
                return false;

            if (TryStripQuotedSpeech(rest, out var innerQuoted))
                rest = innerQuoted;

            if (rest.Length > 0)
            {
                speech = rest;
                return true;
            }
        }

        // 3. A bare greeting on its own ("hello", "hey there").
        if (BareGreetings.Any(greeting => trimmed.Equals(greeting, StringComparison.OrdinalIgnoreCase)))
        {
            speech = trimmed;
            return true;
        }

        return false;
    }

    /// <summary>
    /// If <paramref name="text" /> begins with a double quote, returns the text inside the quotes (a
    /// trailing quote is optional, so an unterminated <c>"hello</c> reaches the NPC too). Only double
    /// quotes — straight or smart — count; an apostrophe is too common in ordinary words to treat as
    /// the start of speech. Returns false (with an empty result) when there is no opening quote or
    /// nothing inside.
    /// </summary>
    internal static bool TryStripQuotedSpeech(string text, out string inner)
    {
        inner = string.Empty;
        if (text.Length == 0 || !SpeechQuotes.IsDoubleQuote(text[0]))
            return false;

        var body = text[1..];
        if (body.Length > 0 && SpeechQuotes.IsDoubleQuote(body[^1]))
            body = body[..^1];

        inner = body.Trim();
        return inner.Length > 0;
    }

    /// <summary>
    /// True when any of the item's nouns appears in the input as a whole word (so "robot" is a hit
    /// in "the robot, go" but not in "robotics").
    /// </summary>
    internal static bool Mentions(string input, IItem item) =>
        item.NounsForMatching.Any(noun => ContainsWholeWord(input, noun));

    /// <summary>
    /// The index of the earliest whole-word mention of any of the item's nouns in the input, or
    /// <see cref="int.MaxValue"/> if none — used to attribute an ambiguous classifier-detected
    /// address to the talker named first.
    /// </summary>
    internal static int FirstMentionIndex(string input, IItem item)
    {
        var earliest = int.MaxValue;
        foreach (var noun in item.NounsForMatching)
        {
            var index = WholeWordIndex(input, noun);
            if (index >= 0 && index < earliest)
                earliest = index;
        }

        return earliest;
    }

    internal static bool ContainsWholeWord(string text, string word) => WholeWordIndex(text, word) >= 0;

    /// <summary>
    /// The index of the first whole-word occurrence of <paramref name="word"/> in
    /// <paramref name="text"/> (case-insensitive), or -1 if not present.
    /// </summary>
    internal static int WholeWordIndex(string text, string word)
    {
        var index = 0;
        while ((index = text.IndexOf(word, index, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            var startOk = index == 0 || !char.IsLetterOrDigit(text[index - 1]);
            var end = index + word.Length;
            var endOk = end == text.Length || !char.IsLetterOrDigit(text[end]);
            if (startOk && endOk)
                return index;
            index = end;
        }

        return -1;
    }

    /// <summary>
    /// The imperative verbs that introduce a character when the player addresses them by name
    /// ("tell Floyd to ...", "ask the ambassador ...", "talk to Blather"). Kept here so that
    /// recognizing an absent NPC is deterministic and does not require the AI rewriter.
    /// </summary>
    private static readonly string[] AddressLeadIns =
    [
        "tell ", "ask ", "order ", "command ", "instruct ", "remind ",
        "say to ", "talk to ", "speak to ", "speak with ", "yell at ", "yell to ",
        "shout at ", "shout to ", "greet ", "call to "
    ];

    /// <summary>
    /// Casual openers that can precede a name in direct address ("hey floyd", "yo robot"). Longest
    /// first so "hey there" is stripped before "hey".
    /// </summary>
    private static readonly string[] InterjectionOpeners =
    [
        "hey there ", "hey ", "yo ", "hi ", "hello "
    ];

    /// <summary>
    /// A conservative, deterministic test for whether the player directly addressed this character.
    /// Recognizes the name at the start of the command — bare ("floyd go up"), vocative ("floyd, go
    /// up"), alone ("floyd"), or behind a casual/article opener ("hey robot", "the ambassador, ...")
    /// — and the imperative forms ("tell/ask/talk to ... floyd"). Almost nothing legitimately starts
    /// a command with a character's name, so the leading-name form counts as address even without a
    /// comma (this closes the bare "floyd go up" leak). Any of the character's nouns count, including
    /// synonyms like "robot"/"alien" (Floyd IS the robot). Names must match at a word boundary, so
    /// commands that merely mention the name ("examine floyd", "ask about the ambassador") are NOT
    /// hijacked here; the classifier in <see cref="FindAddressedAbsentCharacter"/> is the backstop
    /// for less explicit phrasings.
    /// </summary>
    internal static bool IsGenuineDirectAddress(string input, ICanBeTalkedTo target)
    {
        if (target is not IItem item)
            return false;

        var trimmed = input.TrimStart();

        // Longest noun first so "ensign blather" wins over "blather".
        var names = item.NounsForMatching.OrderByDescending(n => n.Length).ToArray();

        // Leading address: optional opener ("hey"/"yo"/...) and/or article ("the"), then the name.
        var leading = StripLeadingAddressPrefix(trimmed);
        if (names.Any(name => StartsWithWholeWord(leading, name)))
            return true;

        // Imperative: "<address verb> [the] Name ...".
        foreach (var lead in AddressLeadIns)
        {
            if (!trimmed.StartsWith(lead, StringComparison.OrdinalIgnoreCase))
                continue;

            var rest = StripLeadingArticle(trimmed[lead.Length..].TrimStart());

            if (names.Any(name => StartsWithWholeWord(rest, name)))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Strips one leading casual opener ("hey "/"yo "/...) and then one leading article ("the "), so
    /// "hey the robot" / "the ambassador, ..." are recognized as addressing the character.
    /// </summary>
    internal static string StripLeadingAddressPrefix(string text)
    {
        foreach (var opener in InterjectionOpeners)
        {
            if (text.StartsWith(opener, StringComparison.OrdinalIgnoreCase))
            {
                text = text[opener.Length..].TrimStart();
                break;
            }
        }

        return StripLeadingArticle(text);
    }

    /// <summary>
    /// Removes a single leading "the " so "the ambassador, go up" is recognized as addressing the
    /// ambassador, mirroring how "tell the ambassador ..." is handled.
    /// </summary>
    internal static string StripLeadingArticle(string text) =>
        text.StartsWith("the ", StringComparison.OrdinalIgnoreCase)
            ? text["the ".Length..].TrimStart()
            : text;

    /// <summary>
    /// True when <paramref name="text"/> begins with <paramref name="word"/> at a word boundary, so
    /// "floyd" matches "floyd go up" and "floyd, go" but not "floydian".
    /// </summary>
    internal static bool StartsWithWholeWord(string text, string word)
    {
        if (!text.StartsWith(word, StringComparison.OrdinalIgnoreCase))
            return false;

        return text.Length == word.Length || !char.IsLetterOrDigit(text[word.Length]);
    }

    /// <summary>
    /// Detects whether the player directly addressed the present character by name and, if so, returns
    /// the text that follows the name to route to <see cref="ICanBeTalkedTo.OnBeingTalkedTo"/>. This is
    /// a strong, deterministic signal independent of the AI rewriter, which only reliably recognizes
    /// imperative commands. Recognizes the name at the start of the utterance — bare ("blather you are
    /// a fool"), vocative ("blather, ..."), the name alone ("blather"), or behind a casual/article
    /// opener ("hey blather", "the ambassador ...") — mirroring the absent-NPC check in
    /// <see cref="IsGenuineDirectAddress"/>.
    ///
    /// A comma is deliberately NOT required. Requiring one was the #286 gap: the bare no-comma form had
    /// no deterministic backstop, so detection fell entirely to the nondeterministic classifier and
    /// intermittently (~3-5%) deflected to the narrator. Almost nothing legitimately starts a command
    /// with a character's name, so the leading-name form is genuine address. Names match at a word
    /// boundary, so a mere mention ("examine blather") is not hijacked (it never starts with the name
    /// anyway). Imperative lead-ins ("ask blather ...") are left to the classifier, which handles
    /// commands reliably; only the leading-name form needs the deterministic guard.
    /// </summary>
    internal static bool TryStripDirectAddress(string input, ICanBeTalkedTo targetCharacter, out string remainder)
    {
        remainder = input;

        if (targetCharacter is not IItem item)
            return false;

        // Strip one leading casual opener ("hey "/"yo "/...) and/or article ("the ") so "hey blather,
        // ..." and "the ambassador ..." are recognized, exactly as the absent-NPC path does.
        var leading = StripLeadingAddressPrefix(input.TrimStart());

        // Prefer the longest matching noun so "ensign blather" wins over "blather".
        foreach (var noun in item.NounsForMatching.OrderByDescending(n => n.Length))
        {
            if (!StartsWithWholeWord(leading, noun))
                continue;

            remainder = leading[noun.Length..].TrimStart(',', ' ', '.', '!', '?').Trim();

            // "blather" / "blather," on its own: pass the whole utterance through.
            if (string.IsNullOrWhiteSpace(remainder))
                remainder = input.Trim();

            return true;
        }

        return false;
    }
}
