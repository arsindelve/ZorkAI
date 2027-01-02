using ChatLambda;
using Microsoft.Extensions.Logging;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model;
using Model.Interface;
using Model.Item;

namespace GameEngine;

/// <summary>
/// Handles conversation detection and processing between the player and talkable entities.
/// </summary>
public class ConversationHandler(
    ILogger? logger,
    IParseConversation parseConversation,
    IGenerationClient generationClient,
    IReadOnlyList<Type>? knownTalkerTypes = null)
{
    /// <summary>
    /// Checks if the input represents a conversation with a talkable entity and processes it if so.
    /// </summary>
    /// <param name="input">The player's input</param>
    /// <param name="context">The current game context</param>
    /// <returns>The conversation response if a conversation was detected, null otherwise</returns>
    public async Task<string?> CheckForConversation(string input, IContext context)
    {
        logger?.LogDebug($"[CONVERSATION DEBUG] Checking input: '{input}'");

        var present = CollectTalkableEntities(context);
        var targetCharacter = FindTargetCharacter(input, present);

        if (targetCharacter == null)
        {
            // No talkable NPC is present BY NAME. If the player nonetheless addressed a KNOWN but
            // absent one, tell them the character isn't here instead of letting the leftover command
            // fall through to normal player parsing. Falling through is the #264 bug: it would
            // silently move the player ("floyd, go up"), drop their items ("floyd, drop diary"), or
            // let the narrator hallucinate the absent NPC acting. Detection mirrors the present path:
            // a deterministic fast path catches the common forms (and works offline), and anything
            // else defers to the same conversation classifier, so any phrasing works. See
            // FindAddressedAbsentCharacter.
            var absentTarget = await FindAddressedAbsentCharacter(input);
            if (absentTarget != null)
                return await NarrateAbsence(absentTarget, context);

            // #284: the player named no one, but if the utterance is plainly conversational speech
            // (bare quoted "…", or an untargeted "say …"/greeting) and EXACTLY ONE talkable NPC is
            // present, route it to them — the same outcome "blather, …" already produces. Requiring a
            // single present talker means we never have to guess WHOM a nameless line addresses;
            // requiring unambiguous speech (never a real command) means we never hijack puzzle input
            // like Zork's "say treasure" (Zork has no talkable NPCs, so this branch can't fire there
            // anyway). See TryRouteNamelessSpeech.
            return await TryRouteNamelessSpeech(input, present, context);
        }

        // A character who is gone for good is present in body only, and answers with one fixed line
        // whatever was said to them. That makes the whole rewriter pipeline below pointless for them,
        // so they get the deterministic route instead (#545 follow-up). Skipping it is not merely an
        // optimization: ProcessConversation opens with an AWS Lambda round-trip that can only rewrite
        // words the character will ignore, and the kill-switch below used to return null for a corpse,
        // which meant addressing one in NoGeneratedResponses mode produced a blank response rather
        // than the mourning line.
        if (targetCharacter.IsGoneForGood)
            return await RespondForGoneForGoodTalker(input, targetCharacter, context);

        // A talkable character is present. Routing the player's utterance to them relies on the AI
        // rewriter, so respect the generation kill-switch exactly as before (#182 behavior).
        if (generationClient.IsDisabled)
        {
            logger?.LogDebug("[CONVERSATION DEBUG] Conversations disabled via NoGeneratedResponses flag");
            return null;
        }

        return await ProcessConversation(input, targetCharacter, context);
    }

    /// <summary>
    /// Answers the player who addressed a PRESENT character who is gone for good (a corpse in the
    /// room). Their reply does not depend on what was said, so this deliberately does NOT consult the
    /// <c>ParseConversation</c> rewriter the living path uses - that call is an AWS Lambda round-trip
    /// whose only product is a command the character will never act on.
    ///
    /// Address detection is two-tier, mirroring the absent path exactly: the deterministic
    /// <see cref="IsGenuineDirectAddress"/> first - which covers leading names AND imperative
    /// lead-ins, so the common phrasings answer offline and without any round-trip - and the
    /// classifier only as a backstop for what it misses.
    ///
    /// The backstop is not optional. An earlier version of this method used IsGenuineDirectAddress
    /// alone, on the reasoning that it is strictly broader than <see cref="TryStripDirectAddress"/>.
    /// That compared against the wrong thing: the pipeline actually replaced was the classifier OR
    /// the strip, and looser phrasings the classifier alone recognized ("could you let floyd know
    /// ...", which leads with neither a name nor a lead-in) stopped reaching the character and leaked
    /// to the narrator - the exact outcome this route exists to prevent.
    ///
    /// Returns null when the input merely NAMES the character rather than addressing them ("examine
    /// floyd", "take floyd"), so those keep falling through to the item's own handlers.
    /// </summary>
    private async Task<string?> RespondForGoneForGoodTalker(string input, ICanBeTalkedTo target, IContext context)
    {
        // && short-circuits, so the classifier is never consulted for a phrasing the deterministic
        // test already recognized - which is the overwhelming majority, and keeps the "no Lambda
        // round-trip for a constant reply" win this route was created for.
        if (!DirectAddress.IsGenuineDirectAddress(input, target) && !await ClassifierSaysAddressed(input))
        {
            logger?.LogDebug("[CONVERSATION DEBUG] Gone-for-good talker named but not addressed; falling through");
            return null;
        }

        // The remainder is immaterial - the reply is a constant - but pass the words after the name
        // when we can strip them, so the character still receives what was actually said to them.
        DirectAddress.TryStripDirectAddress(input, target, out var remainder);

        logger?.LogDebug($"[CONVERSATION DEBUG] Gone-for-good talker addressed with '{remainder}'; answering directly");
        return await target.OnBeingTalkedTo(remainder, context, generationClient);
    }

    /// <summary>
    /// Backstop for address phrasings <see cref="IsGenuineDirectAddress"/> cannot recognize. Two
    /// guards keep it from eating the ordinary commands the caller's doc promises will fall through:
    /// <list type="bullet">
    /// <item>Skipped when the input opens with a game verb. "examine floyd" / "take floyd" /
    /// "search robot" are commands for the item's own handlers, and the whole point of the
    /// gone-for-good route is that they reach them WITHOUT a network call. Letting the classifier
    /// judge those made the corpse's examine/take/search output depend on a remote LLM whose decode
    /// is fail-open (anything but the literal string "No" counts as conversational) - so an
    /// unlucky call replaced the examine description with the mourning line. That regression is
    /// what this guard exists to prevent; the phrasings actually being recovered here ("could you
    /// let floyd know ...") never start with a verb.</item>
    /// <item>Skipped when generation is disabled, so the guard stays deterministic and offline-safe
    /// in NoGeneratedResponses mode - the same rule <see cref="FindAddressedAbsentCharacter"/>
    /// follows.</item>
    /// </list>
    /// </summary>
    private async Task<bool> ClassifierSaysAddressed(string input)
    {
        if (generationClient.IsDisabled || DirectAddress.OpensWithAGameVerb(input))
            return false;

        var parseResult = await parseConversation.ParseAsync(input);
        logger?.LogDebug($"[CONVERSATION DEBUG] Gone-for-good classifier isConversational: {parseResult.isConversational}");
        return parseResult.isConversational;
    }

    /// <summary>
    /// Routes plainly-conversational speech that names no one to the sole present talkable NPC
    /// (#284). Two forms were falling through to the narrator instead of reaching the NPC in the
    /// room: bare quoted speech (<c>"you are a fool"</c>) and an untargeted speak-aloud verb
    /// (<c>say hello</c>). Both contain no name, so neither the present-name nor the absent-name
    /// lookup matches them, and the input used to leak to the third-person narrator.
    ///
    /// The guards are deliberately conservative:
    /// <list type="bullet">
    /// <item>EXACTLY ONE talker must be present. With no name to disambiguate, a single present
    /// talker is the only case where we know who is being addressed (Feinstein can hold Blather AND
    /// the Ambassador at once; that ambiguous case falls through, as the issue allows).</item>
    /// <item>The input must read as unambiguous speech, never a real command — so puzzle input such
    /// as Zork's "say treasure" is never hijacked. Zork has no talkable NPCs, so the single-talker
    /// gate already keeps this branch dormant there; the speech test is a second line of defense.</item>
    /// <item>Routing relies on the NPC's AI conversation backend, so it honors the generation
    /// kill-switch exactly like the present-name path, staying deterministic in NoGeneratedResponses
    /// mode - EXCEPT for a gone-for-good talker, who answers with a constant and so deliberately
    /// bypasses the kill-switch below. Hoisting that check back to the top of the method would look
    /// equivalent and would silently restore the blank-response bug.</item>
    /// </list>
    /// Returns the NPC's reply, or null to fall through to normal parsing.
    /// </summary>
    private async Task<string?> TryRouteNamelessSpeech(string input, List<ICanBeTalkedTo> present, IContext context)
    {
        if (present.Count != 1)
        {
            logger?.LogDebug($"[CONVERSATION DEBUG] Nameless speech: {present.Count} present talker(s), not routing");
            return null;
        }

        if (!DirectAddress.TryExtractNamelessSpeech(input, out var speech))
        {
            logger?.LogDebug("[CONVERSATION DEBUG] Input is not nameless conversational speech; returning null");
            return null;
        }

        var target = present[0];

        // Same reasoning as the named branch in CheckForConversation, which this one was missed by
        // (#545 round-2 review): a gone-for-good talker answers with a constant, so their reply owes
        // generation nothing. Without this gate, saying "hello" over the body with
        // NoGeneratedResponses set returned null at the kill-switch below and leaked the utterance
        // back into normal parsing instead of mourning.
        if (target.IsGoneForGood)
        {
            logger?.LogDebug("[CONVERSATION DEBUG] Nameless speech to a gone-for-good talker; answering directly");
            return await target.OnBeingTalkedTo(speech, context, generationClient);
        }

        if (generationClient.IsDisabled)
        {
            logger?.LogDebug("[CONVERSATION DEBUG] Conversations disabled via NoGeneratedResponses flag");
            return null;
        }

        logger?.LogDebug($"[CONVERSATION DEBUG] Routing nameless speech '{speech}' to the sole present talker");
        return await target.OnBeingTalkedTo(speech, context, generationClient);
    }

    /// <summary>
    /// Produces the response when the player addressed an absent known character. The narrator tells
    /// them the character isn't here in its own voice (the owner wants this generated, not a fixed
    /// line). The static <see cref="ICanBeTalkedTo.NotHereDescription"/> is used only as a fallback
    /// when generation is unavailable (NoGeneratedResponses mode) or returns nothing — so the guard
    /// is still deterministic in those modes and never leaks back into player parsing.
    /// </summary>
    private async Task<string> NarrateAbsence(ICanBeTalkedTo target, IContext context)
    {
        var fallback = target.NotHereDescription;

        // A character who is gone for good is never handed to the narrator: asked where they are, it
        // answers by inventing a whereabouts ("off on his own little adventure"), which reads as a
        // joke one turn after the player watched them die. Their own static line mourns instead (#545).
        if (target.IsGoneForGood)
        {
            logger?.LogDebug($"[CONVERSATION DEBUG] Talker is gone for good; static line: '{fallback}'");
            return fallback;
        }

        if (generationClient.IsDisabled)
        {
            logger?.LogDebug($"[CONVERSATION DEBUG] Generation disabled; absent talker fallback: '{fallback}'");
            return fallback;
        }

        var characterName = (target as IItem)?.Name ?? "that character";
        var request = new TalkingToAbsentCharacterRequest(
            context.CurrentLocation.GetDescriptionForGeneration(context), characterName);

        var narration = await generationClient.GenerateNarration(request, context.SystemPromptAddendum);
        logger?.LogDebug($"[CONVERSATION DEBUG] Narrated absent talker '{characterName}': '{narration}'");

        return string.IsNullOrWhiteSpace(narration) ? fallback : narration;
    }

    /// <summary>
    /// Decides whether the player addressed a KNOWN but absent talkable character, and returns that
    /// character if so. Only considers characters whose name or synonym is actually mentioned (so we
    /// know who is being addressed). A deterministic fast path (<see cref="IsGenuineDirectAddress"/>)
    /// recognizes the common explicit forms and works even when generation is disabled; for anything
    /// else, it defers to the same <c>ParseConversation</c> classifier used for present NPCs, so
    /// arbitrary phrasing ("could you let floyd know to move") is handled too. Real commands that
    /// merely mention the name ("examine floyd") are rejected by both checks and fall through.
    /// </summary>
    private async Task<ICanBeTalkedTo?> FindAddressedAbsentCharacter(string input)
    {
        var referenced = CollectAllKnownTalkers()
            .Where(talker => talker is IItem item && DirectAddress.Mentions(input, item))
            .ToList();
        if (referenced.Count == 0)
            return null;

        // Fast, deterministic, offline-safe path. Scanning all referenced talkers means the one
        // actually addressed wins when a sentence names more than one.
        var direct = referenced.FirstOrDefault(talker => DirectAddress.IsGenuineDirectAddress(input, talker));
        if (direct != null)
            return direct;

        // Otherwise let the conversation classifier decide. Skipped when generation is disabled so
        // the guard stays deterministic in NoGeneratedResponses mode.
        if (generationClient.IsDisabled)
            return null;

        var parseResult = await parseConversation.ParseAsync(input);
        logger?.LogDebug($"[CONVERSATION DEBUG] Absent-talker classifier isConversational: {parseResult.isConversational}");
        if (!parseResult.isConversational)
            return null;

        // The classifier confirms the input is address but not WHOM it addresses. When more than one
        // absent talker is named, attribute to the one whose name appears earliest in the input (the
        // addressed party in "tell floyd that blather left" phrasings) rather than arbitrary roster
        // order.
        return referenced
            .OrderBy(talker => DirectAddress.FirstMentionIndex(input, (IItem)talker))
            .First();
    }

    /// <summary>
    /// Collects every talkable character the game knows about, regardless of where they currently
    /// are, by resolving the game's declared roster. Lazily instantiates each so an NPC who has not
    /// been touched yet is still "known" — without this, addressing an absent, not-yet-loaded NPC
    /// (e.g. Floyd while still on Deck Nine) would slip through to player parsing.
    ///
    /// Note: this runs whenever no talker is present in scope (most turns), so every roster NPC is
    /// force-instantiated into the <see cref="Repository"/> early — and its <c>Init()</c> runs then.
    /// That is fine for the current roster (Init only seeds an item inside the not-yet-placed NPC),
    /// but any future talkable NPC whose Init() has an observable side effect on the context/score
    /// must not assume "not yet in the Repository" means "not yet introduced by the story".
    /// </summary>
    private List<ICanBeTalkedTo> CollectAllKnownTalkers()
    {
        var talkers = new List<ICanBeTalkedTo>();
        foreach (var type in knownTalkerTypes ?? [])
        {
            if (Repository.GetItem(type) is ICanBeTalkedTo talker)
                talkers.Add(talker);
        }

        return talkers;
    }

    /// <summary>
    /// Collects all talkable entities from the player's inventory and current location.
    /// </summary>
    private List<ICanBeTalkedTo> CollectTalkableEntities(IContext context)
    {
        var talkers = new List<ICanBeTalkedTo>();
        talkers.AddRange(context.Items.OfType<ICanBeTalkedTo>());

        if (context.CurrentLocation is ICanContainItems container)
        {
            talkers.AddRange(container.Items.OfType<ICanBeTalkedTo>());
        }

        LogTalkableEntities(talkers);
        return talkers;
    }

    /// <summary>
    /// Logs information about all discovered talkable entities for debugging.
    /// </summary>
    private void LogTalkableEntities(List<ICanBeTalkedTo> talkers)
    {
        logger?.LogDebug($"[CONVERSATION DEBUG] Found {talkers.Count} talkable entities in total");
        foreach (var talkable in talkers)
        {
            if (talkable is IItem item)
            {
                logger?.LogDebug($"[CONVERSATION DEBUG] - {item.Name} (nouns: {string.Join(", ", item.NounsForMatching)})");
            }
            else
            {
                logger?.LogDebug($"[CONVERSATION DEBUG] - {talkable.GetType().Name} (not an IItem)");
            }
        }
    }

    /// <summary>
    /// Finds the target character for conversation based on noun matching in the input. Matches on a
    /// whole-word boundary (consistent with the absent-NPC path) so a present NPC is not matched by a
    /// partial-word hit (e.g. "robot" inside "robotics").
    /// </summary>
    private ICanBeTalkedTo? FindTargetCharacter(string input, List<ICanBeTalkedTo> talkers)
    {
        var targetCharacter = talkers
            .OfType<IItem>()
            .FirstOrDefault(item => item.NounsForMatching.Any(noun => DirectAddress.ContainsWholeWord(input, noun)))
            as ICanBeTalkedTo;

        if (targetCharacter != null)
        {
            logger?.LogDebug($"[CONVERSATION DEBUG] Found target character: {(targetCharacter as IItem)?.Name ?? targetCharacter.GetType().Name}");
        }

        return targetCharacter;
    }

    /// <summary>
    /// Processes the conversation by parsing the input and sending it to the target character.
    /// </summary>
    private async Task<string?> ProcessConversation(string input, ICanBeTalkedTo targetCharacter, IContext context)
    {
        // Use ParseConversation to determine if this is actually communication
        logger?.LogDebug($"[CONVERSATION DEBUG] Calling ParseConversation.ParseAsync with input: '{input}'");
        var parseResult = await parseConversation.ParseAsync(input);
        logger?.LogDebug($"[CONVERSATION DEBUG] ParseConversation result - isConversational: {parseResult.isConversational}, response: '{parseResult.response}'");

        string textForCharacter;
        if (parseResult.isConversational)
        {
            // The rewriter recognized a command/speech directed at the character; use its
            // second-person rewrite (e.g. "floyd, go north" -> "go north").
            textForCharacter = parseResult.response;
        }
        else if (DirectAddress.TryStripDirectAddress(input, targetCharacter, out var remainder))
        {
            // The player explicitly addressed the character by name (e.g. "blather, ...").
            // That is an unambiguous signal of conversation even when the rewriter doesn't
            // recognize a command, so route what they said (minus the leading name) to the
            // character rather than dropping it back into normal command parsing.
            logger?.LogDebug($"[CONVERSATION DEBUG] Direct address detected; using remainder: '{remainder}'");
            textForCharacter = remainder;
        }
        else
        {
            logger?.LogDebug("[CONVERSATION DEBUG] Not conversational, continuing with normal processing");
            return null;
        }

        logger?.LogDebug($"[CONVERSATION DEBUG] Sending message '{textForCharacter}' to character");
        var result = await targetCharacter.OnBeingTalkedTo(textForCharacter, context, generationClient);
        logger?.LogDebug($"[CONVERSATION DEBUG] Character response: '{result}'");
        return result;
    }
}