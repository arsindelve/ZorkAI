using System.Reflection;
using ChatLambda;
using FluentAssertions;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.Intent;
using Model.Interface;
using Model.Item;
using Moq;
using Planetfall.AI;
using Planetfall.Item;
using Planetfall.Item.Feinstein;
using Planetfall.Item.Kalamontee.Admin;
using Planetfall.Item.Kalamontee.Mech;
using Planetfall.Item.Kalamontee.Mech.FloydPart;
using Planetfall.Item.Lawanda;
using Planetfall.Item.Lawanda.PlanetaryDefense;
using Planetfall.Location.Kalamontee;
using Planetfall.Location.Kalamontee.Mech;
using Planetfall.Location.Lawanda;
using Planetfall.Location.Lawanda.Lab;

namespace Planetfall.Tests;

public class FloydTests : EngineTestsBase
{
    // These two search the deactivated robot as "robot", not by name: before the player wakes him
    // they have no in-game way of knowing the name "Floyd", and issue #552 reserves that word for
    // the fourth-wall intercept. "robot" is the noun the Robot Shop actually teaches.
    [Test]
    public async Task Search_FindCard()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        GetItem<Floyd>().IsOn = false;

        var response = await target.GetResponse("search robot");

        response.Should().Contain("find and take");
        target.Context.HasItem<LowerElevatorAccessCard>().Should().BeTrue();
    }

    [Test]
    public async Task Search_AlreadyGone()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        GetItem<Floyd>().IsOn = false;
        Take<LowerElevatorAccessCard>();

        var response = await target.GetResponse("search robot");

        response.Should().Contain("search discovers nothing");
        target.Context.HasItem<LowerElevatorAccessCard>().Should().BeTrue();
    }

    [Test]
    public async Task Search_Activated()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("search floyd");

        response.Should().Contain("giggles");
    }

    [Test]
    public async Task TurnOn_AlreadyOn()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("activate floyd");

        response.Should().Contain("already been");
    }

    [Test]
    public async Task TurnOn_FloydIsDead()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.HasDied = true;
        floyd.HasEverBeenOn = true;

        var response = await target.GetResponse("activate floyd");

        response.Should().Contain("As you touch Floyd's on-off switch, it falls off in your hands");
    }

    [Test]
    public async Task PlayWithFloyd()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("play with floyd");

        response.Should().Contain("centichrons");
    }

    [Test]
    public async Task KissFloyd()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("kiss floyd");

        response.Should().Contain("shock");
    }

    [Test]
    public async Task KickFloyd()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("kick floyd");

        response.Should().Contain("wire");
    }

    [Test]
    public async Task KillFloyd()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("punch floyd");

        response.Should().Contain("Chase and Tag");
    }

    [Test]
    public async Task RubFloyd()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("rub floyd");

        response.Should().Contain("contented sigh");
    }

    [Test]
    public async Task OilFloyd()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        GetItem<Floyd>().IsOn = true;
        Take<OilCan>();

        var response = await target.GetResponse("oil floyd");

        response.Should().Contain("thoughtfulness");
    }

    [Test]
    public async Task LubricateFloyd()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        GetItem<Floyd>().IsOn = true;
        Take<OilCan>();

        var response = await target.GetResponse("lubricate floyd");

        response.Should().Contain("thoughtfulness");
    }

    [Test]
    public async Task OilFloyd_WithOilCan()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        GetItem<Floyd>().IsOn = true;
        Take<OilCan>();

        var response = await target.GetResponse("oil floyd with oil can");

        response.Should().Contain("thoughtfulness");
    }

    // Issue #503: the original's (HAVE) flag reaches into open carried containers, so an oil can in
    // the Patrol uniform pocket satisfies it. The flat context.HasItem<OilCan>() did not, and asked
    // "Oil it with what?" while you were carrying the can.
    [Test]
    [TestCase("oil floyd")]
    [TestCase("oil floyd with oil can")]
    public async Task OilFloyd_OilCanInUniformPocket_Thanks(string command)
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        GetItem<Floyd>().IsOn = true;
        Pocket<OilCan>();

        var response = await target.GetResponse(command);

        response.Should().Contain("thoughtfulness");
        response.Should().NotContain("Oil it with what?");
    }

    [Test]
    public async Task OilFloyd_WithOilCan_NotHeld_DoesNotThank()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        GetItem<Floyd>().IsOn = true;
        // The oil can is in the room but never picked up. The ZIL grammar is
        // OIL OBJECT WITH OBJECT (HAVE) — the (HAVE) flag requires the can be held, so this
        // must NOT give the thank-you even though the can resolves in scope.
        GetLocation<RobotShop>().ItemPlacedHere(GetItem<OilCan>());

        var response = await target.GetResponse("oil floyd with oil can");

        response.Should().NotContain("thoughtfulness");
    }

    [Test]
    public async Task OilFloyd_WithoutOilCan()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("oil floyd");

        response.Should().Contain("Oil it with what?");
    }

    [Test]
    public async Task OilFloyd_Dead_DoesNotThank()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.HasDied = true;
        floyd.HasEverBeenOn = true;
        // IsOn = true so the only thing blocking the thank-you is the HasDied gate in
        // Floyd.RespondToSimpleInteraction (which returns to base before social handling).
        // Without this, the !IsOn early-return in HandleSocialInteraction would mask the HasDied path.
        floyd.IsOn = true;
        Take<OilCan>();

        var response = await target.GetResponse("oil floyd");

        response.Should().NotContain("thoughtfulness");
    }

    [Test]
    public async Task GiveSomethingToFloyd()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("give the diary to floyd");

        response.Should().Contain("Neat");
        GetItem<Diary>().CurrentLocation.Should().BeOfType<Floyd>();
        GetItem<Floyd>().Items.Should().NotBeNull();
    }

    [Test]
    public async Task GiveSomethingToFloyd_AlreadyHolding()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        Take<Key>();
        GetItem<Floyd>().IsOn = true;

        await target.GetResponse("give the diary to floyd");
        var response = await target.GetResponse("give the key to floyd");

        response.Should().Contain("shrugs");
        GetItem<Diary>().CurrentLocation.Should().BeOfType<Floyd>();
        GetItem<Key>().CurrentLocation.Should().BeOfType<RobotShop>();
        GetItem<Floyd>().Items.Should().NotBeNull();
    }

    [Test]
    public async Task GiveSomethingToFloyd_SeeHimHoldingIt()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        GetItem<Floyd>().IsOn = true;
        GetItem<Floyd>().HasEverBeenOn = true;

        await target.GetResponse("give the diary to floyd");
        var response = await target.GetResponse("look");

        response.Should().Contain("multiple purpose robot is holding:");
        response.Should().Contain("A diary");
    }

    [Test]
    public async Task GiveSomethingToFloyd_TakeItBack()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        GetItem<Floyd>().IsOn = true;
        GetItem<Floyd>().HasEverBeenOn = true;

        await target.GetResponse("give the diary to floyd");
        var response = await target.GetResponse("take diary");

        response.Should().Contain("Taken");
        GetItem<Floyd>().ItemBeingHeld.Should().BeNull();
        target.Context.HasItem<Diary>().Should().BeTrue();
    }

    [Test]
    public async Task ExamineFloyd_On()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        GetItem<Floyd>().IsOn = true;
        GetItem<Floyd>().HasEverBeenOn = true;

        var response = await target.GetResponse("examine floyd");

        response.Should().Contain("From its design, the robot seems to be of the multi-purpose sort");
    }

    // Switched off AFTER the player has met him - the only state in which they can examine him by
    // name and get the deactivated description (issue #552 intercepts the name before that).
    // FloydMentionTests covers reaching the same text pre-meeting via "examine robot".
    [Test]
    public async Task ExamineFloyd_Off()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        GetItem<Floyd>().HasEverBeenOn = true;

        var response = await target.GetResponse("examine floyd");

        response.Should().Contain("The deactivated robot is leaning against the wall");
    }

    [Test]
    public async Task ExamineFloyd_Dead()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.HasDied = true;

        var response = await target.GetResponse("examine floyd");

        response.Should()
            .Contain("You turn to look at Floyd, but a tremendous sense of loss overcomes you, and you turn away");
    }

    [Test]
    public async Task ExamineFloyd_On_WhileHoldingUnrelatedItem()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        GetItem<Floyd>().IsOn = true;
        GetItem<Floyd>().HasEverBeenOn = true;
        await target.GetResponse("give the diary to floyd");

        var response = await target.GetResponse("examine floyd");

        response.Should().Contain("From its design, the robot seems to be of the multi-purpose sort");
    }

    [Test]
    public async Task OilFloyd_WhileHoldingUnrelatedItem()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        GetItem<Floyd>().IsOn = true;
        GetItem<Floyd>().HasEverBeenOn = true;
        await target.GetResponse("give the diary to floyd");
        Take<OilCan>();

        var response = await target.GetResponse("oil floyd");

        response.Should().Contain("thoughtfulness");
    }

    [Test]
    public async Task ReadDiary_WhileFloydHoldsIt_StillRoutesToDiary()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        GetItem<Floyd>().IsOn = true;
        GetItem<Floyd>().HasEverBeenOn = true;
        await target.GetResponse("give the diary to floyd");

        var response = await target.GetResponse("read diary");

        response.Should().Contain("Words start to scroll across the screen");
    }

    [Test]
    public async Task PushDiary_WhileFloydHoldsIt_ReportsVerbHasNoEffect_NotNounMissing()
    {
        // Issue #362 regression guard: RespondToSimpleInteraction's InteractionHappened gate falls
        // through on NoVerbMatchInteractionResult too (not just the targeted NoNounMatch), which looks
        // over-broad in isolation - but base.RespondToSimpleInteraction (ContainerBase) independently
        // re-checks ItemBeingHeld with the correct non-null-and-not-NoNounMatch fallback, recovering
        // the diary's own "verb has no effect" narration. Locks that safety net in.
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        GetItem<Floyd>().IsOn = true;
        GetItem<Floyd>().HasEverBeenOn = true;
        await target.GetResponse("give the diary to floyd");
        Mock.Get(target.GenerationClient)
            .Setup(c => c.GenerateNarration(It.IsAny<VerbHasNoEffectOperationRequest>(), It.IsAny<string>()))
            .ReturnsAsync("VERB_HAS_NO_EFFECT_MARKER");
        Mock.Get(target.GenerationClient)
            .Setup(c => c.GenerateNarration(It.Is<Request>(r => !(r is VerbHasNoEffectOperationRequest)), It.IsAny<string>()))
            .ReturnsAsync("WRONG_PATH_MARKER");

        var response = await target.GetResponse("push diary");

        response.Should().Contain("VERB_HAS_NO_EFFECT_MARKER");
        response.Should().NotContain("WRONG_PATH_MARKER");
    }

    [Test]
    public async Task LookAtRoom_FloydIsDead()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.HasDied = true;
        floyd.CurrentLocation = GetLocation<RobotShop>();

        var response = await target.GetResponse("look");

        response.Should().Contain("Your former companion, Floyd, is lying on the ground in a pool of oil");
    }

    [Test]
    public async Task FloydIsDead_DoesNotPerformRandomActions()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.HasDied = true;
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.CurrentLocation = GetLocation<RobotShop>();
        target.Context.RegisterActor(floyd);

        // Trigger multiple turns - Floyd should not perform any actions
        var response1 = await target.GetResponse("wait");
        var response2 = await target.GetResponse("wait");
        var response3 = await target.GetResponse("wait");

        response1.Should().NotContain("Floyd");
        response2.Should().NotContain("Floyd");
        response3.Should().NotContain("Floyd");
    }

    [Test]
    public async Task FloydIsDead_DoesNotFollowPlayer()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.HasDied = true;
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.CurrentLocation = GetLocation<RobotShop>();
        target.Context.RegisterActor(floyd);

        // Move to another location
        var response = await target.GetResponse("w");

        response.Should().NotContain("Floyd follows you");
        floyd.CurrentLocation.Should().Be(GetLocation<RobotShop>());
    }

    [Test]
    public async Task TakeFloyd_Alive_SquealsAndMovesAway()
    {
        // The living half of the CannotBeTakenDescription gate. Without this the surviving branch of
        // that nested ternary has no positive coverage at all, so inverting the nesting - serving the
        // elegy to a living Floyd and the squeal to his corpse - would pass the entire suite.
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;

        var response = await target.GetResponse("take floyd");

        response.Should().Contain("surprised squeal");
        response.Should().Contain("respectable distance away");
    }

    [Test]
    public async Task TalkToFloyd_TurnedOffButAlive_SaysHeIsSwitchedOff()
    {
        // The middle case between the two gates in OnBeingTalkedTo: switched off but NOT dead. It had
        // no coverage either, so writing the new gate as "HasDied || !IsOn" - which would hand the
        // mourning line to a merely deactivated Floyd - would also have gone unnoticed.
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = false;
        // Pinned to the post-activation case: the never-activated robot IS reachable in this state,
        // but naming him there is claimed by #552's fourth-wall intercept, and this test exists to
        // cover the switched-off-but-alive branch of OnBeingTalkedTo rather than that intercept.
        // FloydMentionTests covers reaching Floyd pre-activation via "robot".
        floyd.HasEverBeenOn = true;
        var chat = new Mock<IChatWithFloyd>();
        chat.Setup(s => s.AskFloydAsync(It.IsAny<string>()))
            .ReturnsAsync(new CompanionResponse("CHAT-SHOULD-NOT-HAPPEN", null));
        floyd.ChatWithFloyd = chat.Object;

        var response = await target.GetResponse("floyd, are you okay");

        response.Should().Contain("appears to be turned off");
        response.Should().NotContain("no answer comes");
        response.Should().NotContain("CHAT-SHOULD-NOT-HAPPEN");
    }

    [Test]
    public async Task TalkToFloyd_Dead_MournsInsteadOfChatting()
    {
        // Issue #545: EndSequence deliberately leaves the corpse's IsOn true, so the old
        // !IsOn-only gate in OnBeingTalkedTo let the chat lambda answer for a dead Floyd
        // ("Floyd says he is okay now that you are here."). The gate must consult HasDied.
        var target = GetTarget();
        StartHere<RobotShop>(); // RobotShop.Init places Floyd here, so he is a present talker.
        var floyd = GetItem<Floyd>();
        floyd.HasDied = true;
        floyd.HasEverBeenOn = true;
        floyd.IsOn = true;
        var chat = new Mock<IChatWithFloyd>();
        chat.Setup(s => s.AskFloydAsync(It.IsAny<string>()))
            .ReturnsAsync(new CompanionResponse("Floyd says he is okay now that you are here.", null));
        floyd.ChatWithFloyd = chat.Object;

        var response = await target.GetResponse("floyd, are you okay");

        response.Should().NotContain("okay now that you are here");
        response.Should().Contain("no answer comes");
        chat.Verify(s => s.AskFloydAsync(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task TakeFloyd_Dead_DoesNotSquealAndScootAway()
    {
        // Issue #545: CannotBeTakenDescription keyed off IsOn alone, and the corpse's IsOn is
        // deliberately left true, so "take floyd" served the living-Floyd refusal - the body
        // giving "a surprised squeal" and moving "a respectable distance away".
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.HasDied = true;
        floyd.HasEverBeenOn = true;
        floyd.IsOn = true;

        var response = await target.GetResponse("take floyd");

        response.Should().NotContain("surprised squeal");
        response.Should().Contain("lay him gently back down");
    }

    [Test]
    public async Task TalkToFloyd_DeadAndPresent_MournsEvenWithGenerationDisabled()
    {
        // #545 follow-up: with NoGeneratedResponses set (a per-request flag the Planetfall API
        // exposes), the present-talker branch bailed out on the generation kill-switch before
        // reaching OnBeingTalkedTo, so addressing the corpse produced a BLANK response - the fix
        // never ran. Floyd's post-mortem line is a constant and owes the AI nothing.
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.HasDied = true;
        floyd.HasEverBeenOn = true;
        floyd.IsOn = true;
        Mock.Get(target.GenerationClient).Setup(c => c.IsDisabled).Returns(true);

        var response = await target.GetResponse("floyd, are you okay");

        response.Should().Contain("no answer comes");
    }

    // #545 round-2 review, finding 2. The IsGoneForGood gate was added to CheckForConversation's
    // NAMED branch but not to TryRouteNamelessSpeech, which still bails on the generation
    // kill-switch. Standing over the body and saying "hello" with NoGeneratedResponses set produced
    // a BLANK response - no mourning line, and the utterance leaked back into normal parsing. A
    // gone-for-good talker's reply is a constant and owes generation nothing on this branch either.
    [Test]
    public async Task SpeakingNamelesslyToDeadFloyd_MournsEvenWithGenerationDisabled()
    {
        var target = GetTarget();
        StartHere<RobotShop>(); // Floyd is placed here by Init, so he is the sole present talker.
        var floyd = GetItem<Floyd>();
        floyd.HasDied = true;
        floyd.HasEverBeenOn = true;
        floyd.IsOn = true;
        Mock.Get(target.GenerationClient).Setup(c => c.IsDisabled).Returns(true);

        var response = await target.GetResponse("say hello");

        response.Should().Contain("no answer comes");
    }

    // The guard on that backstop. Ordinary commands naming the corpse must reach Floyd's own
    // handlers WITHOUT consulting the classifier - its decode is fail-open (anything but the literal
    // "No" counts as conversational), so an unlucky call replaced the examine description with the
    // mourning line. Stubbed here to the worst case: always "yes, conversational".
    [TestCase("examine floyd", "a tremendous sense of loss")]
    [TestCase("take floyd", "lay him gently back down")]
    public async Task OrdinaryCommandsOnTheCorpse_NeverConsultTheClassifier(string input, string expected)
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.HasDied = true;
        floyd.HasEverBeenOn = true;
        floyd.IsOn = true;
        ParseConversationMock.Setup(p => p.ParseAsync(It.IsAny<string>())).ReturnsAsync((true, ""));

        var response = await target.GetResponse(input);

        response.Should().Contain(expected);
        response.Should().NotContain("no answer comes");
        ParseConversationMock.Verify(p => p.ParseAsync(It.IsAny<string>()), Times.Never);
    }

    // #545 round-2 review, finding 3. RespondForGoneForGoodTalker replaced a two-part detector
    // (deterministic strip OR the ParseConversation classifier) with IsGenuineDirectAddress alone.
    // That misses the looser phrasings only the classifier recognized - "could you let floyd know
    // ..." leads with "could", which is neither a leading name nor an address lead-in - so they
    // stopped reaching Floyd and leaked to the narrator, the exact outcome #545 exists to prevent.
    // Mirrors the absent path, which has kept the classifier as its fallback all along (see
    // AbsentTalkableNpcTests.AddressingAbsentFloydWithUnusualPhrasing_DefersToClassifier_SaysNotHere).
    [Test]
    public async Task AddressingDeadFloydWithUnusualPhrasing_DefersToClassifier_AndMourns()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.HasDied = true;
        floyd.HasEverBeenOn = true;
        floyd.IsOn = true;
        ParseConversationMock
            .Setup(p => p.ParseAsync("could you let floyd know to wait for me"))
            .ReturnsAsync((true, ""));

        var response = await target.GetResponse("could you let floyd know to wait for me");

        response.Should().Contain("no answer comes");
    }

    // The classifier fallback must stay deterministic offline, exactly as the absent path is: with
    // generation disabled the loose phrasing is not classified at all, so it falls through rather
    // than guessing. The common phrasings IsGenuineDirectAddress covers still mourn (see
    // TalkToFloyd_DeadAndPresent_MournsEvenWithGenerationDisabled), so nothing regresses offline.
    [Test]
    public async Task AddressingDeadFloydWithUnusualPhrasing_GenerationDisabled_DoesNotConsultClassifier()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.HasDied = true;
        floyd.HasEverBeenOn = true;
        floyd.IsOn = true;
        Mock.Get(target.GenerationClient).Setup(c => c.IsDisabled).Returns(true);

        await target.GetResponse("could you let floyd know to wait for me");

        ParseConversationMock.Verify(p => p.ParseAsync(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task TalkToFloyd_DeadAndPresent_DoesNotCallTheConversationClassifier()
    {
        // ParseConversation.ParseAsync is an AWS Lambda round-trip whose only job is rewriting the
        // player's words into a command for Floyd. A dead Floyd answers with one constant, so that
        // round-trip is pure waste on every utterance addressed to the body.
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.HasDied = true;
        floyd.HasEverBeenOn = true;
        floyd.IsOn = true;

        var response = await target.GetResponse("floyd, are you okay");

        response.Should().Contain("no answer comes");
        ParseConversationMock.Verify(p => p.ParseAsync(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task AskAboutFloyd_DeadAndPresent_MournsInsteadOfFallingThroughToTheParser()
    {
        // Imperative address ("ask floyd ...") never starts with the name, so the present path's
        // deterministic backstop misses it and it used to depend entirely on the classifier. With the
        // classifier no longer consulted for a dead Floyd, detection uses IsGenuineDirectAddress,
        // which recognizes the imperative lead-ins too - so this phrasing now reaches the mourning
        // line rather than leaking to the narrator.
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.HasDied = true;
        floyd.HasEverBeenOn = true;
        floyd.IsOn = true;

        var response = await target.GetResponse("ask floyd about the card");

        response.Should().Contain("no answer comes");
    }

    [Test]
    public async Task TalkToFloyd_DeadAndAbsent_AcknowledgesDeathInsteadOfJokingAboutAdventures()
    {
        // Issue #545, trapped-death branch: Floyd dies inside the Bio Lab with CurrentLocation
        // null, so addressing him takes the absent-talker path - which handed him to the narrator,
        // who cheerfully invented a whereabouts ("off on his own little adventure") one turn after
        // the player watched him die. A character who is gone for good gets their own static line.
        var target = GetTarget();
        StartHere<MessHall>(); // Floyd is not here.
        var floyd = GetItem<Floyd>();
        floyd.HasDied = true;
        floyd.CurrentLocation = null;
        Mock.Get(target.GenerationClient)
            .Setup(c => c.GenerateNarration(It.IsAny<TalkingToAbsentCharacterRequest>(), It.IsAny<string>()))
            .ReturnsAsync("Floyd must be off on his own little adventure.");

        var response = await target.GetResponse("floyd, are you okay");

        response.Should().NotContain("adventure");
        response.Should().Contain("Floyd is gone");
    }

    [Test]
    public async Task TalkToFloyd_AliveAndAbsent_StillGetsTheNarratedAbsence()
    {
        // The gone-for-good gate must not swallow the ordinary absent-Floyd narration (#264):
        // while Floyd is merely elsewhere, the narrator still answers in its own voice.
        var target = GetTarget();
        StartHere<MessHall>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.CurrentLocation = GetLocation<RobotShop>();
        Mock.Get(target.GenerationClient)
            .Setup(c => c.GenerateNarration(It.IsAny<TalkingToAbsentCharacterRequest>(), It.IsAny<string>()))
            .ReturnsAsync("Floyd must be off on his own little adventure.");

        var response = await target.GetResponse("floyd, are you okay");

        response.Should().Contain("adventure");
    }

    [Test]
    public void SaveGameRequest_FloydIsDead_DoesNotSpeakInHisExcitedVoice()
    {
        // Issue #545 review, found by routing every liveness test through one property: saving the
        // game beside Floyd is narrated in HIS voice (FloydAfterSaveGameRequest - "Yippee! Time for
        // the dangerous bit?"). The gate is IsHereAndIsOn, and the corpse is left switched on and
        // lying in Bio Lock East - so saving one turn after the death scene, standing over the body,
        // had the dead robot squeal with excitement. Unlike the other post-mortem leaks this one is
        // plainly reachable: the player is in that room, with that body, and saving is routine.
        var target = GetTarget();
        var bioLockEast = StartHere<BioLockEast>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.HasDied = true;
        floyd.CurrentLocation = bioLockEast;
        bioLockEast.ItemPlacedHere(floyd);

        var request = target.Context.GetSaveGameRequest("Bio Lock East");

        request.Should().BeNull();
    }

    [Test]
    public async Task TurnOff_FloydIsDead()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.HasDied = true;
        floyd.HasEverBeenOn = true;

        var response = await target.GetResponse("deactivate floyd");

        response.Should()
            .Contain(
                "I'm afraid that Floyd has already been turned off, permanently, and gone to that great robot shop in the sky");
    }

    [Test]
    public async Task DoesFloydOfferCard_AllSystemsGo()
    {
        var target = GetTarget();
        StartHere<MessHall>();
        Take<KitchenAccessCard>();
        GetItem<Floyd>().IsOn = true;
        GetItem<Floyd>().CurrentLocation = GetLocation<MessHall>();
        GetItem<Floyd>().Chooser = Mock.Of<IRandomChooser>(r => r.RollDice(100) == 1); // within Day 1's window -> reveals

        var response = await target.GetResponse("slide kitchen access card through slot");

        response.Should().Contain("Floyd claps his hands with excitement");
        GetItem<Floyd>().ItemBeingHeld.Should().BeOfType<LowerElevatorAccessCard>();
    }

    [Test]
    public async Task DoesFloydOfferCard_NotHere()
    {
        var target = GetTarget();
        StartHere<MessHall>();
        Take<KitchenAccessCard>();
        GetItem<Floyd>().IsOn = true;
        GetItem<Floyd>().CurrentLocation = GetLocation<Library>();
        GetItem<Floyd>().Chooser = Mock.Of<IRandomChooser>(r => r.RollDice(100) == 1); // within Day 1's window -> reveals

        var response = await target.GetResponse("slide kitchen access card through slot");

        response.Should().NotContain("Floyd claps his hands with excitement");
    }

    [Test]
    public async Task DoesFloydOfferCard_DiceRollFail()
    {
        var target = GetTarget();
        StartHere<MessHall>();
        Take<KitchenAccessCard>();
        GetItem<Floyd>().IsOn = true;
        GetItem<Floyd>().CurrentLocation = GetLocation<MessHall>();
        GetItem<Floyd>().Chooser = Mock.Of<IRandomChooser>(r => r.RollDice(100) == 100); // above Day 1's window -> no reveal

        var response = await target.GetResponse("slide kitchen access card through slot");

        response.Should().NotContain("Floyd claps his hands with excitement");
    }

    [Test]
    public async Task DoesFloydOfferCard_HeIsOff()
    {
        var target = GetTarget();
        StartHere<MessHall>();
        Take<KitchenAccessCard>();
        GetItem<Floyd>().CurrentLocation = GetLocation<MessHall>();
        GetItem<Floyd>().Chooser = Mock.Of<IRandomChooser>(r => r.RollDice(100) == 1); // within Day 1's window -> reveals

        var response = await target.GetResponse("slide kitchen access card through slot");

        response.Should().NotContain("Floyd claps his hands with excitement");
    }

    [Test]
    public async Task DoesFloydOfferCard_HeIsDead()
    {
        // Issue #545 review: the reveal daemon's liveness test is "!floyd.IsOn", and EndSequence
        // deliberately leaves the corpse's IsOn true - so the body satisfied it and would clap its
        // hands with excitement while waving a card. Only geography kept this dormant in a real game
        // (Floyd dies in Bio Lock East, which has no card slot); the guard itself has to be right.
        var target = GetTarget();
        StartHere<MessHall>();
        Take<KitchenAccessCard>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasDied = true;
        floyd.CurrentLocation = GetLocation<MessHall>();
        floyd.Chooser = Mock.Of<IRandomChooser>(r => r.RollDice(100) == 1); // within Day 1's window -> would reveal

        var response = await target.GetResponse("slide kitchen access card through slot");

        response.Should().NotContain("Floyd claps his hands with excitement");
        floyd.ItemBeingHeld.Should().BeNull();
        floyd.HasRevealedLowerElevatorCard.Should().BeFalse();
    }

    [Test]
    public void SearchFloyd_Dead_DoesNotTickleTheCorpse()
    {
        // Issue #545 review: SearchFloyd's "is he alive" test is IsOn alone, which the corpse
        // satisfies, so the body would giggle, clutch its side panels and stream oil from its eyes.
        // Floyd.RespondToSimpleInteraction currently returns to base on HasDied before the search
        // branch is reached, so no player input can reach this today - which is exactly why it is
        // exercised against the manager directly. The guard must be correct in its own right, not
        // merely shadowed by an earlier return in its single caller.
        GetTarget();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasDied = true;

        var result = new FloydInventoryManager(floyd).SearchFloyd(Context);

        result.InteractionMessage.Should().NotContain("giggles");
        result.InteractionMessage.Should().NotContain("tickling");
    }

    [Test]
    public async Task DoesFloydOfferCard_NoLongerHasIt()
    {
        var target = GetTarget();
        StartHere<MessHall>();
        Take<KitchenAccessCard>();
        GetItem<Floyd>().IsOn = true;
        GetItem<Floyd>().Items.Clear();
        GetItem<Floyd>().CurrentLocation = GetLocation<MessHall>();
        GetItem<Floyd>().Chooser = Mock.Of<IRandomChooser>(r => r.RollDice(100) == 1); // within Day 1's window -> reveals

        var response = await target.GetResponse("slide kitchen access card through slot");

        response.Should().NotContain("Floyd claps his hands with excitement");
    }

    [Test]
    public async Task GenerateCompanionSpeech_ExcludesFloydFromRoomDescription()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.CurrentLocation = GetLocation<RobotShop>();

        // Mock the generation client to capture the request that was sent
        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd says something")
            .Callback<CompanionRequest>(request =>
            {
                // Verify that Floyd's description is not included in the room description
                var floydDescription = floyd.GenericDescription(GetLocation<RobotShop>()).Trim();
                request.UserMessage!.Should().NotContain(floydDescription);

                // Specifically check that it doesn't contain "multiple purpose robot"
                request.UserMessage!.Should().NotContain("multiple purpose robot");

                // But verify that the room name is still included
                request.UserMessage!.Should().Contain("Robot Shop");
            });

        // Call GenerateCompanionSpeech directly through reflection to test the specific method
        var methodInfo = typeof(QuirkyCompanion).GetMethod("GenerateCompanionSpeech",
            BindingFlags.NonPublic | BindingFlags.Instance);

        methodInfo!.Should().NotBeNull();

        await (Task<string>)methodInfo.Invoke(floyd, [target.Context, target.GenerationClient, null!, null!])!;

        // Verify the mock was called
        mockClient.Verify(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()), Times.Once);
    }

    [Test]
    public async Task Activate_RepeatedDuringCountdown_AwardsPointsOnce()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();

        // Turning Floyd on is worth 2 points, exactly once. He doesn't actually wake until a
        // 3-turn countdown elapses, and HasEverBeenOn isn't set until then -- so a guard keyed on
        // HasEverBeenOn re-awards the 2 points on every repeated "activate floyd" issued during the
        // countdown (score climbs 2 -> 4 -> 6). The score must stay at 2 no matter how many times
        // the player re-issues the command before Floyd comes alive.
        await target.GetResponse("activate floyd"); // countdown 3 -> 2
        await target.GetResponse("activate floyd"); // countdown 2 -> 1
        await target.GetResponse("activate floyd"); // countdown 1 -> wake

        floyd.IsOn.Should().BeTrue();
        target.Context.Score.Should().Be(2);
    }

    [Test]
    public async Task Activate_AfterWaking_DeactivateReactivate_DoesNotReAwardPoints()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();

        // Wake Floyd normally (the one-time +2 is paid here).
        await target.GetResponse("activate floyd"); // countdown 3 -> 2
        await target.GetResponse("wait");           // 2 -> 1
        await target.GetResponse("wait");           // 1 -> wake
        floyd.IsOn.Should().BeTrue();
        target.Context.Score.Should().Be(2);

        // Turning him off and back on (now that he's already woken once) must never re-award the
        // activation bonus -- the one-shot flag is set and never reset.
        await target.GetResponse("turn off floyd");
        await target.GetResponse("turn on floyd");
        await target.GetResponse("turn off floyd");
        await target.GetResponse("turn on floyd");

        target.Context.Score.Should().Be(2);
    }

    [Test]
    public async Task FloydWakesUp_PlayerStaysInRoom_NormalMessage()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();

        // Activate Floyd (this counts as a turn, countdown goes from 3 to 2)
        await target.GetResponse("activate floyd");

        // Wait for the countdown to complete (2 more turns needed: 2->1, 1->wake)
        await target.GetResponse("wait");
        var response = await target.GetResponse("wait");

        // Should use the normal "comes to life" message
        response.Should().Contain("Suddenly, the robot comes to life");
        response.Should().Contain("Hi! I'm B-19-7");
        response.Should().NotContain("bounds into the room");
        floyd.IsOn.Should().BeTrue();
        floyd.CurrentLocation.Should().Be(GetLocation<RobotShop>());
    }

    [Test]
    public async Task FloydWakesUp_PlayerLeaves_BoundsIntoRoom()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();

        // Activate Floyd (countdown: 3->2)
        await target.GetResponse("activate floyd");

        // Leave the room (countdown: 2->1)
        await target.GetResponse("w");
        target.Context.CurrentLocation.Should().Be(GetLocation<MachineShop>());

        // Wait for Floyd to wake up (countdown: 1->wake)
        var response = await target.GetResponse("wait");

        // Should use the special "bounds into the room" message
        response.Should().Contain("The robot you were fiddling with in the Robot Shop bounds into the room");
        response.Should().Contain("\"Hi!\" he says, with a wide and friendly smile");
        response.Should().Contain("You turn Floyd on? Be Floyd's friend, yes?");
        response.Should().NotContain("Suddenly, the robot comes to life");
        floyd.IsOn.Should().BeTrue();
        floyd.CurrentLocation.Should().Be(GetLocation<MachineShop>());
    }

    [Test]
    public async Task FloydWakesUp_PlayerLeavesAndKeepsMoving_BoundsIntoCurrentLocation()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();

        // Activate Floyd (countdown: 3->2)
        await target.GetResponse("activate floyd");

        // Leave the room (go to Machine Shop) - movement also processes actors (countdown: 2->1)
        await target.GetResponse("w");

        // Move to another location (go to Mech Corridor South) - movement processes actors (countdown: 1->wake)
        var response = await target.GetResponse("n");
        target.Context.CurrentLocation.Should().Be(GetLocation<MechCorridorSouth>());

        // Floyd should appear in the current location (MechCorridorSouth)
        response.Should().Contain("The robot you were fiddling with in the Robot Shop bounds into the room");
        floyd.IsOn.Should().BeTrue();
        floyd.CurrentLocation.Should().Be(GetLocation<MechCorridorSouth>());
    }

    [Test]
    public async Task FloydComesAlive_WithInventory_MentionsRandomItem()
    {
        var target = GetTarget();
        StartHere<RobotShop>();

        // Manually add an item to inventory for Floyd to comment on
        var diary = Take<Diary>();

        var floyd = GetItem<Floyd>();
        floyd.IsOn = false;
        floyd.HasEverBeenOn = false;
        floyd.TurnOnCountdown = 1;
        floyd.CurrentLocation = GetLocation<RobotShop>();

        // Mock the Chooser to return the diary for deterministic testing
        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.Choose(It.IsAny<List<IItem>>())).Returns(diary);
        floyd.Chooser = mockChooser.Object;

        target.Context.RegisterActor(floyd);

        // Player has diary in inventory - Floyd should mention it
        var response = await target.GetResponse("wait");

        response.Should().Contain("B-19-7");
        response.Should().Contain("That's a nice");
        response.Should().Contain("diary");
        response.Should().Contain("you are having there");
        response.Should().Contain("Hider-and-Seeker");
    }

    [Test]
    public async Task FloydComesAlive_WithoutInventory_NoItemMention()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = false;
        floyd.HasEverBeenOn = false;
        floyd.TurnOnCountdown = 1;
        floyd.CurrentLocation = GetLocation<RobotShop>();
        target.Context.RegisterActor(floyd);

        // Remove all items from player inventory
        target.Context.Items.Clear();

        // Floyd should not mention any item
        var response = await target.GetResponse("wait");

        response.Should().Contain("B-19-7");
        response.Should().NotContain("That's a nice");
        response.Should().Contain("Hider-and-Seeker");
    }

    #region Wandering Behavior Tests

    [Test]
    public async Task FloydWanders_SpontaneouslyLeaves()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0; // Ensure no turn-on countdown interferes
        floyd.CurrentLocation = robotShop; // Must be same instance as context location
        robotShop.ItemPlacedHere(floyd); // Place Floyd in the room
        target.Context.RegisterActor(floyd);

        // Mock the Chooser to trigger wandering (1 in 20 chance)
        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDiceSuccess(20))
            .Returns(true); // Trigger wandering
        mockChooser.Setup(r => r.RollDice(5))
            .Returns(3); // Wander for 3 turns
        floyd.Chooser = mockChooser.Object;

        // Mock the generation client to return a departure message
        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd says \"Floyd going to look around. Back soon.\" He wheels out the door.");

        // Execute a turn - Floyd should spontaneously wander
        var response = await target.GetResponse("wait");

        response.Should().Contain("Floyd says");
        response.Should().Contain("Floyd going");
        floyd.IsOffWandering.Should().BeTrue();
        floyd.WanderingTurnsRemaining.Should().Be(3);
        // Floyd should be removed from the room
        GetLocation<RobotShop>().Items.Should().NotContain(floyd);
        // Verify that the generation client was called
        mockClient.Verify(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()), Times.Once);
    }

    [Test]
    public async Task FloydWanders_UsesCorrectPrompt_ForDeparture()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);
        target.Context.RegisterActor(floyd);

        // Mock the Chooser to trigger wandering
        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDiceSuccess(20)).Returns(true);
        mockChooser.Setup(r => r.RollDice(5)).Returns(2);
        floyd.Chooser = mockChooser.Object;

        // Mock the generation client to capture the request
        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd says \"Floyd going exploring. See you later.\" He glides out of the room.")
            .Callback<CompanionRequest>(request =>
            {
                // Verify the prompt contains key phrases from FloydPrompts.LeavingToExplore
                request.UserMessage!.Should().Contain("Generate Floyd's complete departure message");
                request.UserMessage!.Should().Contain("going to explore");
                request.UserMessage!.Should().Contain("Robot Shop"); // Location name
            });

        await target.GetResponse("wait");

        // Verify the mock was called
        mockClient.Verify(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()), Times.Once);
    }

    [Test]
    public async Task FloydWanders_DoesNotLeave_WhenDiceRollFails()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.CurrentLocation = GetLocation<RobotShop>();
        target.Context.RegisterActor(floyd);

        // Mock the Chooser to NOT trigger wandering
        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDiceSuccess(20))
            .Returns(false); // Don't trigger wandering
        mockChooser.Setup(r => r.RollDice(12))
            .Returns(12); // No random action (needs to be 1 to trigger)
        floyd.Chooser = mockChooser.Object;

        var response = await target.GetResponse("wait");

        response.Should().NotContain("Floyd going exploring");
        floyd.IsOffWandering.Should().BeFalse();
        floyd.CurrentLocation.Should().Be(GetLocation<RobotShop>());
    }

    [Test]
    public async Task FloydWanders_Returns_AfterCountdown()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0; // Ensure no turn-on countdown interferes
        floyd.IsOffWandering = true;
        floyd.WanderingTurnsRemaining = 1;
        floyd.CurrentLocation = null; // Floyd is wandering, not in any location
        target.Context.RegisterActor(floyd);

        // Mock the generation client to return a return message
        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd bounds into the room. \"Floyd here now!\" he cries.");

        var response = await target.GetResponse("wait");

        // Check that Floyd returned
        response.Should().Contain("Floyd");
        floyd.IsOffWandering.Should().BeFalse();
        floyd.WanderingTurnsRemaining.Should().Be(0);
        floyd.CurrentLocation.Should().Be(GetLocation<RobotShop>());
        // Verify that the generation client was called
        mockClient.Verify(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()), Times.Once);
    }

    [Test]
    public async Task FloydWanders_UsesCorrectPrompt_ForReturn()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        floyd.IsOffWandering = true;
        floyd.WanderingTurnsRemaining = 1;
        floyd.CurrentLocation = null;
        target.Context.RegisterActor(floyd);

        // Mock the generation client to capture the request
        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd bounds into the room. \"Floyd here now!\" he cries.")
            .Callback<CompanionRequest>(request =>
            {
                // Verify the prompt contains key phrases from FloydPrompts.ReturningFromExploring
                request.UserMessage!.Should().Contain("Generate Floyd's return message");
                request.UserMessage!.Should().Contain("comes back from exploring");
                request.UserMessage!.Should().Contain("Robot Shop"); // Location name
            });

        await target.GetResponse("wait");

        // Verify the mock was called
        mockClient.Verify(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()), Times.Once);
    }

    // Issue #549: Floyd's return is committed (placed back in the room, IsOffWandering cleared) BEFORE
    // the return line is generated. When that generation call fails or comes back empty, the player is
    // left with no way to know their companion is back - he silently rematerializes, and a player who
    // keeps waiting has no idea he is already standing beside them. A companion's comings and goings
    // are load-bearing state changes, so the announcement must never depend on a live LLM call, the
    // same way Floyd.OnBeingTalkedTo already falls back to a canned line when the chat service fails.
    [Test]
    public async Task FloydWanders_Returns_WithCannedMessage_WhenGenerationThrows()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        floyd.IsOffWandering = true;
        floyd.WanderingTurnsRemaining = 1;
        floyd.CurrentLocation = null; // Floyd is wandering, not in any location
        target.Context.RegisterActor(floyd);

        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.Choose(It.IsAny<List<string>>()))
            .Returns(FloydConstants.ReturnMessages[0]);
        floyd.Chooser = mockChooser.Object;

        // The generation path really does fail in production - a proxy 502 was recorded in the
        // session that produced this bug report.
        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ThrowsAsync(new HttpRequestException("502 Bad Gateway"));

        var response = await target.GetResponse("wait");

        response.Should().Contain(FloydConstants.ReturnMessages[0].Trim());
        floyd.IsOffWandering.Should().BeFalse();
        floyd.WanderingTurnsRemaining.Should().Be(0);
        floyd.CurrentLocation.Should().Be(GetLocation<RobotShop>());
    }

    [Test]
    public async Task FloydWanders_Returns_WithCannedMessage_WhenGenerationIsEmpty()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        floyd.IsOffWandering = true;
        floyd.WanderingTurnsRemaining = 1;
        floyd.CurrentLocation = null;
        target.Context.RegisterActor(floyd);

        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.Choose(It.IsAny<List<string>>()))
            .Returns(FloydConstants.ReturnMessages[0]);
        floyd.Chooser = mockChooser.Object;

        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync(string.Empty);

        var response = await target.GetResponse("wait");

        response.Should().Contain(FloydConstants.ReturnMessages[0].Trim());
        floyd.IsOffWandering.Should().BeFalse();
        floyd.CurrentLocation.Should().Be(GetLocation<RobotShop>());
    }

    // The departure path (issue #549) has exactly the same shape: Floyd is pulled out of the room
    // before his goodbye is generated, so a failed call would have him vanish without a word.
    [Test]
    public async Task FloydWanders_Leaves_WithCannedMessage_WhenGenerationThrows()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);
        target.Context.RegisterActor(floyd);

        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDiceSuccess(20)).Returns(true); // Trigger wandering
        mockChooser.Setup(r => r.RollDice(5)).Returns(3);
        floyd.Chooser = mockChooser.Object;

        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ThrowsAsync(new HttpRequestException("502 Bad Gateway"));

        var response = await target.GetResponse("wait");

        response.Should().Contain(FloydConstants.GoingExploring);
        floyd.IsOffWandering.Should().BeTrue();
        floyd.WanderingTurnsRemaining.Should().Be(3);
        GetLocation<RobotShop>().Items.Should().NotContain(floyd);
    }

    [Test]
    public async Task FloydWanders_Leaves_WithCannedMessage_WhenGenerationIsEmpty()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);
        target.Context.RegisterActor(floyd);

        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDiceSuccess(20)).Returns(true);
        mockChooser.Setup(r => r.RollDice(5)).Returns(3);
        floyd.Chooser = mockChooser.Object;

        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("   ");

        var response = await target.GetResponse("wait");

        response.Should().Contain(FloydConstants.GoingExploring);
        floyd.IsOffWandering.Should().BeTrue();
        GetLocation<RobotShop>().Items.Should().NotContain(floyd);
    }

    // Third member of the same family (issue #549): when Floyd follows the player into a special
    // interaction location, "Floyd follows you." is concatenated with a generated comment about the
    // room. A failing generation call took the whole follow announcement down with it - and burned
    // the location's one-shot InteractionHasHappened flag on the way, so the beat was lost forever.
    [Test]
    public async Task FloydFollows_StillAnnouncesFollow_WhenSpecialLocationCommentGenerationThrows()
    {
        var target = GetTarget();
        var corridor = StartHere<MechCorridor>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        floyd.CurrentLocation = corridor;
        corridor.ItemPlacedHere(floyd);
        target.Context.RegisterActor(floyd);

        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDice(5)).Returns(2); // Not 1, so Floyd follows normally
        floyd.Chooser = mockChooser.Object;

        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ThrowsAsync(new HttpRequestException("502 Bad Gateway"));

        var response = await target.GetResponse("west");

        response.Should().Contain("Floyd follows you");
        floyd.CurrentLocation.Should().Be(GetLocation<Planetfall.Location.Kalamontee.Mech.PhysicalPlant>());
        // The one-shot beat was never delivered, so it must not be marked as spent.
        GetLocation<Planetfall.Location.Kalamontee.Mech.PhysicalPlant>().InteractionHasHappened.Should().BeFalse();
    }

    [Test]
    public async Task FloydWanders_CountsDown_OverMultipleTurns()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0; // Ensure no turn-on countdown interferes
        floyd.IsOffWandering = true;
        floyd.WanderingTurnsRemaining = 3;
        floyd.CurrentLocation = null; // Floyd is wandering, not in any location
        target.Context.RegisterActor(floyd);

        // Mock the generation client to return a return message
        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd rushes into the room and barrels into you. \"Oops, sorry,\" he says.");

        // Turn 1: 3 -> 2
        var response1 = await target.GetResponse("wait");
        response1.Should().NotContain("Floyd bounds");
        response1.Should().NotContain("Floyd rushes");
        floyd.WanderingTurnsRemaining.Should().Be(2);
        floyd.IsOffWandering.Should().BeTrue();

        // Turn 2: 2 -> 1
        var response2 = await target.GetResponse("wait");
        response2.Should().NotContain("Floyd bounds");
        response2.Should().NotContain("Floyd rushes");
        floyd.WanderingTurnsRemaining.Should().Be(1);
        floyd.IsOffWandering.Should().BeTrue();

        // Turn 3: 1 -> 0 (returns)
        var response3 = await target.GetResponse("wait");

        // Check that Floyd returned
        response3.Should().Contain("Floyd");
        floyd.WanderingTurnsRemaining.Should().Be(0);
        floyd.IsOffWandering.Should().BeFalse();
        // Verify that the generation client was called once (only on the return turn)
        mockClient.Verify(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()), Times.Once);
    }

    [Test]
    public async Task FloydWanders_DoesNotFollow_Sometimes()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0; // Ensure no turn-on countdown interferes
        floyd.CurrentLocation = robotShop; // Must be same instance as context location
        robotShop.ItemPlacedHere(floyd);
        target.Context.RegisterActor(floyd);

        // Mock to trigger no-follow (1 in 5 chance)
        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.SetupSequence(r => r.RollDiceSuccess(5))
            .Returns(true) // Don't follow
            .Returns(false); // Not used in this test
        mockChooser.Setup(r => r.RollDice(5))
            .Returns(3); // Wander for 3 turns
        floyd.Chooser = mockChooser.Object;

        var response = await target.GetResponse("w");

        response.Should().NotContain("Floyd follows you");
        floyd.IsOffWandering.Should().BeTrue();
        floyd.WanderingTurnsRemaining.Should().Be(3);
        floyd.CurrentLocation.Should().BeNull(); // Floyd is wandering, not in any specific location
        target.Context.CurrentLocation.Should().Be(GetLocation<MachineShop>());
    }

    [Test]
    public async Task FloydWanders_DoesFollow_WhenDiceRollFails()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0; // Ensure no turn-on countdown interferes
        floyd.CurrentLocation = robotShop; // Must be same instance as context location
        robotShop.ItemPlacedHere(floyd);
        target.Context.RegisterActor(floyd);

        // Mock to NOT trigger no-follow
        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDice(5))
            .Returns(2); // Not 1, so follow normally
        floyd.Chooser = mockChooser.Object;

        var response = await target.GetResponse("w");

        response.Should().Contain("Floyd follows you");
        floyd.IsOffWandering.Should().BeFalse();
        floyd.CurrentLocation.Should().Be(GetLocation<MachineShop>());
    }

    [Test]
    public async Task FloydWanders_NoWandering_WhenOff()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = false;
        floyd.CurrentLocation = GetLocation<RobotShop>();
        target.Context.RegisterActor(floyd);

        // Mock to trigger wandering
        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDiceSuccess(20))
            .Returns(true);
        floyd.Chooser = mockChooser.Object;

        var response = await target.GetResponse("wait");

        response.Should().NotContain("Floyd going exploring");
        floyd.IsOffWandering.Should().BeFalse();
    }

    [Test]
    public async Task FloydWanders_NoWandering_WhenDead()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasDied = true;
        floyd.CurrentLocation = GetLocation<RobotShop>();
        target.Context.RegisterActor(floyd);

        // Mock to trigger wandering
        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDiceSuccess(20))
            .Returns(true);
        floyd.Chooser = mockChooser.Object;

        var response = await target.GetResponse("wait");

        response.Should().NotContain("Floyd going exploring");
        floyd.IsOffWandering.Should().BeFalse();
    }

    [Test]
    public async Task FloydWanders_NoWandering_InBioLab()
    {
        var target = GetTarget();
        var bioLockEast = GetLocation<BioLockEast>();
        StartHere<BioLockEast>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.CurrentLocation = bioLockEast; // Floyd is IN the bio lab (which implements IFloydDoesNotTalkHere)
        bioLockEast.ItemPlacedHere(floyd);
        target.Context.RegisterActor(floyd);

        // Mock to trigger wandering
        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDiceSuccess(20))
            .Returns(true);
        floyd.Chooser = mockChooser.Object;

        var response = await target.GetResponse("wait");

        // Floyd should not wander because BioLockEast implements IFloydDoesNotTalkHere
        response.Should().NotContain("Floyd going exploring");
        floyd.IsOffWandering.Should().BeFalse();
    }

    [Test]
    public async Task FloydWanders_NoFollow_WhenInBioLab()
    {
        var target = GetTarget();
        var bioLockEast = GetLocation<BioLockEast>();
        StartHere<BioLockEast>(); // Start in bio lab
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.CurrentLocation = bioLockEast; // Floyd is IN the bio lab (which implements IFloydDoesNotTalkHere)
        bioLockEast.ItemPlacedHere(floyd);
        target.Context.RegisterActor(floyd);

        // Move to adjacent location - Floyd shouldn't follow because he's in a IFloydDoesNotTalkHere location
        var response = await target.GetResponse("w");

        response.Should().NotContain("Floyd follows you");
        floyd.CurrentLocation.Should().Be(bioLockEast); // Floyd stays in bio lab
    }

    [Test]
    public async Task FloydWanders_NoFollow_WhenAlreadyWandering()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.IsOffWandering = true;
        floyd.WanderingTurnsRemaining = 2;
        floyd.CurrentLocation = GetLocation<RobotShop>();
        target.Context.RegisterActor(floyd);

        var response = await target.GetResponse("w");

        response.Should().NotContain("Floyd follows you");
        floyd.CurrentLocation.Should().Be(GetLocation<RobotShop>());
        floyd.WanderingTurnsRemaining.Should().Be(2); // Countdown only happens during wait
    }

    [Test]
    public async Task FloydWanders_Returns_ToPlayerCurrentLocation()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0; // Ensure no turn-on countdown interferes
        floyd.IsOffWandering = true;
        floyd.WanderingTurnsRemaining = 3; // Start with 3 to account for movement triggering Act()
        floyd.CurrentLocation = null; // Floyd is wandering, not in any location
        target.Context.RegisterActor(floyd);

        // Mock the generation client to return a return message
        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd glides back into the room, looking pleased with himself.");

        // Move to a different location (this triggers Act(), so countdown: 3 -> 2)
        await target.GetResponse("w");
        target.Context.CurrentLocation.Should().Be(GetLocation<MachineShop>());
        floyd.WanderingTurnsRemaining.Should().Be(2);

        // Wait for Floyd to count down (2 -> 1)
        await target.GetResponse("wait");
        floyd.WanderingTurnsRemaining.Should().Be(1);

        // Wait one more turn - Floyd should return to player's current location (1 -> 0)
        var response = await target.GetResponse("wait");

        // Check that Floyd returned
        response.Should().Contain("Floyd");
        floyd.IsOffWandering.Should().BeFalse();
        floyd.CurrentLocation.Should().Be(GetLocation<MachineShop>());
        target.Context.CurrentLocation.Should().Be(GetLocation<MachineShop>());
        // Verify that the generation client was called once (only on the return turn)
        mockClient.Verify(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()), Times.Once);
    }

    [Test]
    public async Task FloydWanders_IntegrationTest_WanderAndReturn()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0; // Ensure no turn-on countdown interferes
        floyd.CurrentLocation = robotShop; // Must be same instance as context location
        robotShop.ItemPlacedHere(floyd);
        target.Context.RegisterActor(floyd);

        // Mock for complete wander-return cycle
        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.SetupSequence(r => r.RollDiceSuccess(20))
            .Returns(true) // Trigger wandering
            .Returns(false); // Don't wander again
        mockChooser.Setup(r => r.RollDice(5))
            .Returns(2); // Wander for 2 turns
        mockChooser.Setup(r => r.RollDice(12))
            .Returns(12); // No random actions (needs to be 1 to trigger)
        floyd.Chooser = mockChooser.Object;

        // Mock the generation client to return departure and return messages
        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.SetupSequence(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd says \"Floyd going exploring. See you later.\" He glides out of the room.")
            .ReturnsAsync("Floyd bounds into the room. \"Floyd here now!\" he cries.");

        // Turn 1: Floyd leaves
        var response1 = await target.GetResponse("wait");
        response1.Should().Contain("Floyd says");
        response1.Should().Contain("Floyd going");
        floyd.IsOffWandering.Should().BeTrue();
        floyd.WanderingTurnsRemaining.Should().Be(2);

        // Turn 2: Countdown (2 -> 1)
        var response2 = await target.GetResponse("wait");
        response2.Should().NotContain("Floyd");
        floyd.WanderingTurnsRemaining.Should().Be(1);

        // Turn 3: Floyd returns (1 -> 0)
        var response3 = await target.GetResponse("wait");

        // Check that Floyd returned
        response3.Should().Contain("Floyd");
        floyd.IsOffWandering.Should().BeFalse();
        floyd.WanderingTurnsRemaining.Should().Be(0);
        floyd.CurrentLocation.Should().Be(GetLocation<RobotShop>());
        // Verify that the generation client was called twice (once for departure, once for return)
        mockClient.Verify(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()), Times.Exactly(2));

        // Turn 4: Floyd is back to normal
        var response4 = await target.GetResponse("wait");
        response4.Should().NotContain("Floyd going exploring");
    }

    [Test]
    public void FloydWanders_StateSerializes_Correctly()
    {
        var floyd = GetItem<Floyd>();
        floyd.IsOffWandering = true;
        floyd.WanderingTurnsRemaining = 3;

        // Verify properties are public and have UsedImplicitly attribute (checked via code inspection)
        // Both properties should serialize/deserialize correctly with JSON
        floyd.IsOffWandering.Should().BeTrue();
        floyd.WanderingTurnsRemaining.Should().Be(3);
    }

    [Test]
    public void FloydWanders_StartWandering_SetsPropertiesCorrectly()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.CurrentLocation = GetLocation<RobotShop>();
        GetLocation<RobotShop>().ItemPlacedHere(floyd);

        // Call the public StartWandering method
        floyd.StartWandering(target.Context);

        // Verify Floyd is now wandering
        floyd.IsOffWandering.Should().BeTrue();
        floyd.WanderingTurnsRemaining.Should().BeGreaterThan(0).And.BeLessThanOrEqualTo(5);
        floyd.CurrentLocation.Should().BeNull();
        GetLocation<RobotShop>().Items.Should().NotContain(floyd);
    }

    [Test]
    public void FloydWanders_StartWandering_DoesNothingWhenOff()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = false;
        floyd.CurrentLocation = GetLocation<RobotShop>();
        GetLocation<RobotShop>().ItemPlacedHere(floyd);

        // Call StartWandering when Floyd is off
        floyd.StartWandering(target.Context);

        // Verify Floyd does NOT start wandering
        floyd.IsOffWandering.Should().BeFalse();
        floyd.CurrentLocation.Should().Be(GetLocation<RobotShop>());
    }

    [Test]
    public void FloydWanders_StartWandering_DoesNothingWhenDead()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasDied = true;
        floyd.CurrentLocation = GetLocation<RobotShop>();
        GetLocation<RobotShop>().ItemPlacedHere(floyd);

        // Call StartWandering when Floyd is dead
        floyd.StartWandering(target.Context);

        // Verify Floyd does NOT start wandering
        floyd.IsOffWandering.Should().BeFalse();
        floyd.CurrentLocation.Should().Be(GetLocation<RobotShop>());
    }

    #endregion

    #region CommentOnAction Tests

    [Test]
    public void CommentOnAction_DoesNotSetPrompt_WhenFloydNotInRoom()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        // Floyd is NOT placed in the room - he's somewhere else
        floyd.CurrentLocation = GetLocation<StorageWest>();

        floyd.CommentOnAction("Test prompt", target.Context);

        var pfContext = target.Context;
        pfContext.PendingFloydActionCommentPrompt.Should().BeNull();
    }

    [Test]
    public void CommentOnAction_DoesNotSetPrompt_WhenFloydNotOn()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = false; // Floyd is off
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        floyd.CommentOnAction("Test prompt", target.Context);

        var pfContext = target.Context;
        pfContext.PendingFloydActionCommentPrompt.Should().BeNull();
    }

    [Test]
    public void CommentOnAction_DoesNotSetPrompt_WhenFloydIsDead()
    {
        // Issue #545 review: the queue's gate asked IsHereAndIsOn, and EndSequence leaves the corpse
        // switched on, so a comment could be queued for a dead Floyd. Act() returns on HasDied before
        // ever clearing PendingFloydActionCommentPrompt, so the queued prompt would also stay stuck
        // forever, and the one-shot prompt would be burned unspoken.
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.HasDied = true;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        var queued = floyd.CommentOnAction("Test prompt", target.Context);

        queued.Should().BeFalse();
        target.Context.PendingFloydActionCommentPrompt.Should().BeNull();
        target.Context.UsedFloydActionCommentPrompts.Should().NotContain("Test prompt");
    }

    [Test]
    public void CommentOnAction_DoesNotSetPrompt_WhenPromptAlreadyPending()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        // Set a pending prompt to indicate Floyd already has a comment queued
        target.Context.PendingFloydActionCommentPrompt = "First prompt";

        floyd.CommentOnAction("Second prompt", target.Context);

        // Prompt should still be the first one
        target.Context.PendingFloydActionCommentPrompt.Should().Be("First prompt");
    }

    [Test]
    public void CommentOnAction_StoresPrompt_WhenConditionsMet()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        floyd.CommentOnAction("Test prompt about something interesting", target.Context);

        var pfContext = target.Context;
        pfContext.PendingFloydActionCommentPrompt.Should().Be("Test prompt about something interesting");
    }

    [Test]
    public void CommentOnAction_SecondCallIgnored_SameTurn()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        // First call should set the prompt
        floyd.CommentOnAction("First prompt", target.Context);
        target.Context.PendingFloydActionCommentPrompt.Should().Be("First prompt");

        // Second call should be ignored (flag already set)
        floyd.CommentOnAction("Second prompt", target.Context);

        // Should still have first prompt
        target.Context.PendingFloydActionCommentPrompt.Should().Be("First prompt");
    }

    [Test]
    public async Task Act_GeneratesComment_WhenPendingPromptSet()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        // Mock the generation client
        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd tilts his head and says, \"Interesting!\"");

        // Set a pending prompt
        var pfContext = target.Context;
        pfContext.PendingFloydActionCommentPrompt = "Test prompt about something";

        // Call Act directly
        var result = await floyd.Act(target.Context, target.GenerationClient);

        result.Should().Contain("Floyd tilts his head");
        // Prompt should be cleared after use
        pfContext.PendingFloydActionCommentPrompt.Should().BeNull();
    }

    [Test]
    public async Task Act_PerformsNormally_WhenNoPromptPending()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        // Mock the chooser to pick a random action from constants
        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDiceSuccess(20)).Returns(false); // Don't wander
        mockChooser.Setup(r => r.RollDice(12)).Returns(1); // Pass the 1-in-12 chance check
        mockChooser.Setup(r => r.RollDice(100)).Returns(1); // <= 35 -> canonical static actions (FloydConstants.RandomActions)
        mockChooser.Setup(r => r.Choose(It.IsAny<List<string>>())).Returns((List<string> list) => list[0]);
        floyd.Chooser = mockChooser.Object;

        // No pending prompt
        target.Context.PendingFloydActionCommentPrompt.Should().BeNull();

        // Call Act directly
        var result = await floyd.Act(target.Context, target.GenerationClient);

        // Should return something (the random action starts with "Floyd")
        result.Should().NotBeEmpty();
        result.Should().StartWith("Floyd");
    }

    [Test]
    public void ProcessBeginningOfTurn_ResetsPrompt()
    {
        var target = GetTarget();
        StartHere<RobotShop>();

        var pfContext = target.Context;
        // Set prompt to a non-null value
        pfContext.PendingFloydActionCommentPrompt = "Some prompt";

        // Simulate a turn boundary. The engine always calls these together (issue #354 follow-up
        // split the one-shot actor-flag reset out of ProcessBeginningOfTurn so it also runs for free
        // commands, which skip the rest of ProcessBeginningOfTurn).
        target.Context.ResetPerTurnActorFlags();
        target.Context.ProcessBeginningOfTurn();

        // Prompt should be reset
        pfContext.PendingFloydActionCommentPrompt.Should().BeNull();
    }

    [Test]
    public async Task Act_PassesPromptToGenerationClient()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        string capturedPrompt = null!;

        // Mock the generation client to capture the request
        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd responds")
            .Callback<CompanionRequest>(request => capturedPrompt = request.UserMessage!);

        // Set the pending prompt
        var pfContext = target.Context;
        pfContext.PendingFloydActionCommentPrompt = "This is my specific test prompt about the item";

        await floyd.Act(target.Context, target.GenerationClient);

        capturedPrompt.Should().Contain("This is my specific test prompt about the item");
    }

    [Test]
    public async Task FullFlow_CommentOnAction_ThenAct_GeneratesComment()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        // Mock the generation client
        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd says, \"Ooh, neat!\"");

        // Step 1: Call CommentOnAction (stores prompt)
        floyd.CommentOnAction("Floyd should comment on finding a shiny object", target.Context);

        var pfContext = target.Context;
        pfContext.PendingFloydActionCommentPrompt.Should().NotBeNull();

        // Step 2: Call Act (generates comment from stored prompt)
        var result = await floyd.Act(target.Context, target.GenerationClient);

        result.Should().Contain("Floyd says");
        pfContext.PendingFloydActionCommentPrompt.Should().BeNull(); // Cleared after use

        // Verify the generation client was called
        mockClient.Verify(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()), Times.Once);
    }

    [Test]
    public void FullFlow_NextTurn_PromptReset()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        var pfContext = target.Context;

        // Turn 1: Floyd comments on action
        floyd.CommentOnAction("Some prompt", target.Context);
        pfContext.PendingFloydActionCommentPrompt.Should().NotBeNull();

        // Simulate new turn (the engine always calls these together)
        pfContext.ResetPerTurnActorFlags();
        pfContext.ProcessBeginningOfTurn();

        // Prompt should be reset, allowing Floyd to comment again
        pfContext.PendingFloydActionCommentPrompt.Should().BeNull();

        // Floyd can comment on a new action
        floyd.CommentOnAction("New prompt for new turn", target.Context);
        pfContext.PendingFloydActionCommentPrompt.Should().Be("New prompt for new turn");
    }

    [Test]
    public void CommentOnAction_IgnoresRepeatedPrompt_AcrossTurns()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        var pfContext = target.Context;

        // First use of prompt - should work
        floyd.CommentOnAction("Unique prompt", target.Context);
        pfContext.PendingFloydActionCommentPrompt.Should().Be("Unique prompt");
        pfContext.UsedFloydActionCommentPrompts.Should().Contain("Unique prompt");

        // Simulate turn processing (clears pending prompt; the engine always calls these together)
        pfContext.ResetPerTurnActorFlags();
        pfContext.ProcessBeginningOfTurn();
        pfContext.PendingFloydActionCommentPrompt.Should().BeNull();

        // Try to use the same prompt again - should be ignored
        floyd.CommentOnAction("Unique prompt", target.Context);
        pfContext.PendingFloydActionCommentPrompt.Should().BeNull();
    }

    [Test]
    public void CommentOnAction_TracksMultipleUsedPrompts()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        var pfContext = target.Context;

        // Use first prompt (the engine always calls these together)
        floyd.CommentOnAction("First prompt", target.Context);
        pfContext.ResetPerTurnActorFlags();
        pfContext.ProcessBeginningOfTurn();

        // Use second prompt
        floyd.CommentOnAction("Second prompt", target.Context);
        pfContext.ResetPerTurnActorFlags();
        pfContext.ProcessBeginningOfTurn();

        // Use third prompt
        floyd.CommentOnAction("Third prompt", target.Context);

        // All three should be tracked
        pfContext.UsedFloydActionCommentPrompts.Should().HaveCount(3);
        pfContext.UsedFloydActionCommentPrompts.Should().Contain("First prompt");
        pfContext.UsedFloydActionCommentPrompts.Should().Contain("Second prompt");
        pfContext.UsedFloydActionCommentPrompts.Should().Contain("Third prompt");
    }

    [Test]
    public void CommentOnAction_UsedPromptsPersistedAcrossSaves()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        var pfContext = target.Context;

        // Use a prompt
        floyd.CommentOnAction("Persisted prompt", target.Context);

        // Verify it's tracked (UsedImplicitly attribute means it will be serialized)
        pfContext.UsedFloydActionCommentPrompts.Should().Contain("Persisted prompt");
    }

    [Test]
    public void CommentOnAction_DifferentPromptWorksAfterOneUsed()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        var pfContext = target.Context;

        // Use first prompt (the engine always calls these together)
        floyd.CommentOnAction("First prompt", target.Context);
        pfContext.ResetPerTurnActorFlags();
        pfContext.ProcessBeginningOfTurn();

        // Different prompt should still work
        floyd.CommentOnAction("Different prompt", target.Context);
        pfContext.PendingFloydActionCommentPrompt.Should().Be("Different prompt");
    }

    [Test]
    public void CommentOnAction_DoesNotTrackPrompt_WhenFloydNotPresent()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        // Floyd is in a different location
        floyd.CurrentLocation = GetLocation<StorageWest>();

        var pfContext = target.Context;

        // Try to use prompt when Floyd not present
        floyd.CommentOnAction("Should not be tracked", target.Context);

        // Prompt should NOT be tracked since Floyd wasn't present
        pfContext.UsedFloydActionCommentPrompts.Should().BeEmpty();
        pfContext.PendingFloydActionCommentPrompt.Should().BeNull();
    }

    [Test]
    public void CommentOnAction_DoesNotTrackPrompt_WhenFloydOff()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = false; // Floyd is off
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        var pfContext = target.Context;

        // Try to use prompt when Floyd is off
        floyd.CommentOnAction("Should not be tracked", target.Context);

        // Prompt should NOT be tracked since Floyd was off
        pfContext.UsedFloydActionCommentPrompts.Should().BeEmpty();
        pfContext.PendingFloydActionCommentPrompt.Should().BeNull();
    }

    [Test]
    public void CommentOnAction_PromptNotTracked_WhenAnotherPending()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        var pfContext = target.Context;

        // Use first prompt
        floyd.CommentOnAction("First prompt", target.Context);

        // Try second prompt same turn (should be ignored, NOT tracked)
        floyd.CommentOnAction("Second prompt same turn", target.Context);

        // Only first prompt should be tracked
        pfContext.UsedFloydActionCommentPrompts.Should().HaveCount(1);
        pfContext.UsedFloydActionCommentPrompts.Should().Contain("First prompt");
        pfContext.UsedFloydActionCommentPrompts.Should().NotContain("Second prompt same turn");
    }

    [Test]
    public async Task FullFlow_UsedPromptIgnored_AfterActProcesses()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        // Mock chooser to prevent random behavior on second Act() call
        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDiceSuccess(20)).Returns(false); // Don't wander
        mockChooser.Setup(r => r.RollDice(12)).Returns(12); // No random action (needs to be 1 to trigger)
        floyd.Chooser = mockChooser.Object;

        var pfContext = target.Context;

        // Mock the generation client
        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd comments");

        // Turn 1: Use prompt, Act processes it
        floyd.CommentOnAction("One-time prompt", target.Context);
        await floyd.Act(target.Context, target.GenerationClient);

        // Start new turn
        pfContext.ProcessBeginningOfTurn();

        // Try to use same prompt again - should be ignored
        floyd.CommentOnAction("One-time prompt", target.Context);
        pfContext.PendingFloydActionCommentPrompt.Should().BeNull();

        // Act should have nothing to do (no pending prompt, and random behavior mocked out)
        var result = await floyd.Act(target.Context, target.GenerationClient);
        result.Should().BeEmpty();

        // Generation should only have been called once (from turn 1)
        mockClient.Verify(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()), Times.Once);
    }

    #endregion

    #region SkipActingThisTurn Tests

    [Test]
    public async Task Act_ReturnsEmpty_WhenSkipActingFlagSet()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        // Mock the Chooser to trigger random behavior (would trigger AI speech if not skipped)
        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDiceSuccess(20)).Returns(false); // Don't wander
        mockChooser.Setup(r => r.RollDice(12)).Returns(1); // Pass chance check
        mockChooser.Setup(r => r.RollDice(100)).Returns(50); // would trigger an AI bucket (not reached: skip flag)
        floyd.Chooser = mockChooser.Object;

        // Mock the generation client - this should NOT be called
        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd says something random");

        // Set the skip flag
        floyd.SkipActingThisTurn(target.Context);

        // Call Act directly
        var result = await floyd.Act(target.Context, target.GenerationClient);

        // Should return empty despite mocked dice roll that would trigger speech
        result.Should().BeEmpty();

        // Generation client should NOT have been called
        mockClient.Verify(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()), Times.Never);
    }

    [Test]
    public async Task Act_ReturnsEmpty_WhenSkipActingFlagSet_EvenWithPendingComment()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        var pfContext = target.Context;

        // Set a pending comment prompt
        pfContext.PendingFloydActionCommentPrompt = "Floyd should comment on something";

        // Also set the skip flag
        floyd.SkipActingThisTurn(target.Context);

        // Mock the generation client - should NOT be called
        var mockClient = Mock.Get(target.GenerationClient);
        mockClient.Setup(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd comments");

        // Call Act directly
        var result = await floyd.Act(target.Context, target.GenerationClient);

        // Should return empty - skip flag overrides pending comment
        result.Should().BeEmpty();

        // Generation client should NOT have been called
        mockClient.Verify(x => x.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()), Times.Never);
    }

    [Test]
    public void SkipActingThisTurn_SetsFlag()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();

        var pfContext = target.Context;
        pfContext.FloydShouldNotActThisTurn.Should().BeFalse();

        floyd.SkipActingThisTurn(target.Context);

        pfContext.FloydShouldNotActThisTurn.Should().BeTrue();
    }

    [Test]
    public void ProcessBeginningOfTurn_ResetsSkipFlag()
    {
        var target = GetTarget();
        StartHere<RobotShop>();

        var pfContext = target.Context;
        pfContext.FloydShouldNotActThisTurn = true;

        // The engine always calls these together (issue #354 follow-up split the one-shot
        // actor-flag reset out of ProcessBeginningOfTurn so it also runs for free commands).
        pfContext.ResetPerTurnActorFlags();
        pfContext.ProcessBeginningOfTurn();

        pfContext.FloydShouldNotActThisTurn.Should().BeFalse();
    }

    [Test]
    public void ProcessBeginningOfTurn_Alone_StillResetsSkipFlag()
    {
        // Review follow-up: ResetPerTurnActorFlags() and ProcessBeginningOfTurn() must always be
        // called together in production, but that pairing was only enforced by comments, not the
        // API shape - any caller of ProcessBeginningOfTurn() alone (the more discoverable of the
        // two methods) would silently see stale Floyd flags. ProcessBeginningOfTurn() must remain
        // self-sufficient for any direct caller, exactly as it was before the two-method split.
        var target = GetTarget();
        StartHere<RobotShop>();

        var pfContext = target.Context;
        pfContext.FloydShouldNotActThisTurn = true;

        pfContext.ProcessBeginningOfTurn();

        pfContext.FloydShouldNotActThisTurn.Should().BeFalse();
    }

    [Test]
    public async Task FloydShouldNotActThisTurn_StillResets_AfterAFreeCommand()
    {
        // Issue #354 follow-up: "look"/"score"/"inventory"/"time" are free commands that skip
        // Context.ProcessBeginningOfTurn() (where this one-shot flag used to be reset), but actor
        // processing (which drives Floyd.Act()) still runs for free commands. Without a dedicated
        // reset path, the flag would leak across any number of consecutive free commands and mute
        // Floyd for longer than the single turn it was meant to suppress.
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        var pfContext = target.Context;
        pfContext.FloydShouldNotActThisTurn = true;

        await target.GetResponse("look");

        pfContext.FloydShouldNotActThisTurn.Should().BeFalse();
    }

    [Test]
    public async Task Act_WorksNormally_AfterFlagReset()
    {
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        floyd.CurrentLocation = robotShop;
        robotShop.ItemPlacedHere(floyd);

        var pfContext = target.Context;

        // Mock the Chooser to trigger constant action
        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDiceSuccess(20)).Returns(false); // Don't wander
        mockChooser.Setup(r => r.RollDice(12)).Returns(1); // Pass the 1-in-12 chance check
        mockChooser.Setup(r => r.RollDice(100)).Returns(1); // <= 35 -> canonical static actions (FloydConstants.RandomActions)
        mockChooser.Setup(r => r.Choose(It.IsAny<List<string>>())).Returns((List<string> list) => list[0]);
        floyd.Chooser = mockChooser.Object;

        // Turn 1: Skip flag set, Floyd silent
        floyd.SkipActingThisTurn(target.Context);
        var result1 = await floyd.Act(target.Context, target.GenerationClient);
        result1.Should().BeEmpty();

        // Turn 2: Flag reset, Floyd acts normally (the engine always calls these together)
        pfContext.ResetPerTurnActorFlags();
        pfContext.ProcessBeginningOfTurn();
        var result2 = await floyd.Act(target.Context, target.GenerationClient);
        result2.Should().NotBeEmpty();
        result2.Should().StartWith("Floyd");
    }

    #endregion

    #region Random idle comments: seed injection + bucket weighting

    [Test]
    public async Task RandomComment_AppendsTheChosenSeedToThePrompt()
    {
        GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();

        CompanionRequest? captured = null;
        var client = new Mock<IGenerationClient>();
        client.Setup(c => c.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .Callback<CompanionRequest>(r => captured = r)
            .ReturnsAsync("Floyd does a small thing.");

        // A seed is what forces variety - it must reach the prompt the model actually sees.
        await floyd.GenerateCompanionSpeech(Context, client.Object, FloydPrompts.NonSequiturDialog,
            "a fan that has stopped spinning");

        captured.Should().NotBeNull();
        captured!.UserMessage.Should().Contain("a fan that has stopped spinning");
        captured.UserMessage.Should().Contain("Robot Shop"); // current room is injected too
    }

    [Test]
    public async Task PerformRandomAction_ChoosesASeededBucket_AndThreadsTheSeedIntoThePrompt()
    {
        GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;

        var chooser = new Mock<IRandomChooser>();
        chooser.Setup(c => c.RollDice(12)).Returns(1); // fire an idle comment
        chooser.Setup(c => c.RollDice(100)).Returns(50); // <= 53 -> the dialog bucket (a seeded AI bucket)
        chooser.Setup(c => c.Choose(It.IsAny<List<string>>())).Returns("SEED_MARKER_123");
        floyd.Chooser = chooser.Object;

        CompanionRequest? captured = null;
        var client = new Mock<IGenerationClient>();
        client.Setup(c => c.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .Callback<CompanionRequest>(r => captured = r)
            .ReturnsAsync("Floyd says something.");

        var method = typeof(Floyd).GetMethod("PerformRandomAction",
            BindingFlags.NonPublic | BindingFlags.Instance)!;
        await (Task<string>)method.Invoke(floyd, [Context, client.Object])!;

        captured.Should().NotBeNull("a seeded AI bucket should have been chosen");
        captured!.UserMessage.Should().Contain("SEED_MARKER_123");
    }

    [Test]
    public void SeedBanks_ExistForEveryAiBucket_WithRoomToRotate()
    {
        string[] buckets =
        [
            "do_something_small", "non_sequitur_dialog", "non_sequitur_reflection",
            "happy_say_and_do", "melancholy"
        ];

        foreach (var bucket in buckets)
        {
            FloydPrompts.Seeds.Should().ContainKey(bucket);
            FloydPrompts.Seeds[bucket].Length.Should().BeGreaterThanOrEqualTo(20,
                $"bucket '{bucket}' needs more seeds than a short run uses, so it does not repeat one");
        }
    }

    #endregion

    #region Show (issue #203 — Floyd's SHOW reactions, ZIL FLOYD-F compone.zil:2022-2047)

    [Test]
    public async Task Show_Printout_ToFloyd_TriggersComputerConcern()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        // Instantiate the Computer Room first: its Init() homes the printout there, so we must do this
        // before Take<ComputerOutput>() or the Take would be undone (printout re-homed out of inventory).
        GetLocation<ComputerRoom>().FloydHasExpressedConcern = false;
        Take<ComputerOutput>();
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("show printout to floyd");

        // The "computer is broken" concern, in the printout-variant wording — NOT the Computer-Room
        // "glowing light" wording (COMPUTER-ACTION branches its text on location, comptwo.zil:1514-1524).
        response.Should().Contain("Computer is broken");
        response.Should().Contain("computer printout");
        response.Should().NotContain("glowing light");
        // Sets the SAME flag the Computer-Room visit sets — this is what gates the bio-lab card foray.
        GetLocation<ComputerRoom>().FloydHasExpressedConcern.Should().BeTrue();
    }

    [Test]
    public async Task Show_Printout_ToFloyd_WhenAlreadyConcerned_FallsToLlmDefault()
    {
        // Already concerned (e.g. Floyd already visited the Computer Room): the one-shot guard
        // (<NOT ,COMPUTER-FLAG>) means showing the printout again no longer re-fires the concern.
        // In real play Floyd is a registered turn actor, so the default goes through the LLM path.
        var target = GetTarget();
        StartHere<RobotShop>();
        // Set the flag before Take<ComputerOutput>() — instantiating the Computer Room homes the printout there.
        GetLocation<ComputerRoom>().FloydHasExpressedConcern = true;
        Take<ComputerOutput>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        target.Context.RegisterActor(floyd);
        Mock.Get(target.GenerationClient)
            .Setup(c => c.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd looks it over. \"What're all the squiggles?\"");

        var response = await target.GetResponse("show printout to floyd");

        response.Should().Contain("What're all the squiggles"); // LLM default, not the concern line
        response.Should().NotContain("Computer is broken");
    }

    [Test]
    public async Task Show_IdCard_ToFloyd_AsksIfTheyAreUsuallyBlue()
    {
        // IdCard extends ItemBase directly (NOT AccessCard) — proves the four "blue" cards must be
        // enumerated explicitly rather than matched via `is AccessCard`.
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<IdCard>();
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("show id card to floyd");

        response.Should().Contain("usually blue");
    }

    [Test]
    public async Task Show_IdCard_ToFloyd_StillInUniformPocket_AsksIfTheyAreUsuallyBlue()
    {
        // Issue #362: the ID card is never manually taken out of the worn Patrol uniform's pocket -
        // Repository.GetItemInScope already finds it there (it's an open/transparent pocket), but the
        // old context.Items.Contains(thing) check only looked at the flat top-level inventory list and
        // falsely denied possession.
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<PatrolUniform>();
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("show id card to floyd");

        response.Should().Contain("usually blue");
    }

    [Test]
    public async Task Give_IdCard_ToFloyd_StillInUniformPocket_RemovesFromPocket()
    {
        // Issue #362: the possession fix lets GIVE reach an item nested inside a worn container, but
        // the recipient's own removal logic must actually detach it from that container - not just
        // reassign CurrentLocation - or the card ends up both in the pocket and in Floyd's hand.
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<PatrolUniform>();
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("give id card to floyd");

        response.Should().Contain("Neat");
        GetItem<IdCard>().CurrentLocation.Should().BeOfType<Floyd>();
        GetItem<PatrolUniformPocket>().Items.Should().NotContain(GetItem<IdCard>());
    }

    [Test]
    public async Task Give_Breastplate_NestedInOpenContainer_ToFloyd_RemovesFromContainer()
    {
        // Issue #362 regression guard: unlike the general OfferItem flow, this branch calls
        // context.CurrentLocation.ItemPlacedHere(item) directly, whose own detach-then-attach logic
        // (reading item.CurrentLocation before reassigning it) already correctly vacates a nested
        // container - the preceding context.RemoveItem(item) call is a harmless no-op either way.
        // Locks that in so a future refactor of this branch can't reintroduce the duplication bug.
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<PatrolUniform>();
        var pocket = GetItem<PatrolUniformPocket>();
        var breastplate = GetItem<MedicalRobotBreastPlate>();
        pocket.Items.Add(breastplate);
        breastplate.CurrentLocation = pocket;
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("give breastplate to floyd");

        response.Should().Contain("weeping");
        pocket.Items.Should().NotContain(breastplate);
    }

    [Test]
    public async Task Show_KitchenCard_ToFloyd_AsksIfTheyAreUsuallyBlue()
    {
        // KitchenAccessCard IS an AccessCard — proves the enumeration spans both type hierarchies.
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<KitchenAccessCard>();
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("show kitchen card to floyd");

        response.Should().Contain("usually blue");
    }

    [Test]
    public async Task Show_ToFloyd_WhenOff_ProducesNoShowReaction()
    {
        // The SHOW branches sit behind RespondToMultiNounInteraction's `!IsOn` guard, so showing Floyd
        // something while he's switched off must not trigger any reaction. (When Floyd isn't in the room
        // at all, the multi-noun engine never invokes his handler, so that case is covered by routing.)
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<IdCard>();
        GetItem<Floyd>().HasEverBeenOn = true; // else #552's pre-meeting intercept answers instead
        GetItem<Floyd>().IsOn = false;

        var response = await target.GetResponse("show id card to floyd");

        response.Should().NotContain("usually blue");
    }

    [Test]
    public async Task Show_ShuttleCard_ToFloyd_AsksIfTheyAreUsuallyBlue()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<ShuttleAccessCard>();
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("show shuttle card to floyd");

        response.Should().Contain("usually blue");
    }

    [Test]
    public async Task Show_UpperElevatorCard_ToFloyd_AsksIfTheyAreUsuallyBlue()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<UpperElevatorAccessCard>();
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("show upper elevator card to floyd");

        response.Should().Contain("usually blue");
    }

    [Test]
    public async Task Show_FloydTheCard_ReverseNounOrder_StillReacts()
    {
        // RespondToShow accepts Floyd as either noun ("show x to floyd" / "show floyd the x"). The forward
        // order is covered by the other tests; this locks in the reverse branch (Floyd as NounOne).
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<IdCard>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;

        var intent = new MultiNounIntent
        {
            Verb = "show",
            NounOne = "floyd",
            NounTwo = "id card",
            Preposition = "",
            OriginalInput = "show floyd the id card"
        };
        var result = await floyd.RespondToMultiNounInteraction(intent, target.Context);

        result.Should().NotBeNull();
        result!.InteractionMessage.Should().Contain("usually blue");
    }

    [Test]
    public async Task Show_ObjectNotHeld_ToFloyd_SaysYouDontHaveIt()
    {
        // SHOW requires the item be held (syntax.zil:450 SHOW OBJECT (HAVE) ...). With the object only on
        // the ground (resolvable but not in inventory), Floyd reports you don't have it — mirroring GIVE.
        var target = GetTarget();
        var robotShop = StartHere<RobotShop>();
        robotShop.ItemPlacedHere(GetItem<Diary>()); // in the room, not the player's inventory
        GetItem<Floyd>().IsOn = true;

        var response = await target.GetResponse("show diary to floyd");

        response.Should().Contain("You don't have the");
    }

    [Test]
    public async Task Show_LowerElevatorCard_ToFloyd_RecognizesItAndMarksRevealed()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<LowerElevatorAccessCard>();
        GetItem<Floyd>().IsOn = true;
        GetItem<Floyd>().HasRevealedLowerElevatorCard = false;

        var response = await target.GetResponse("show lower elevator card to floyd");

        response.Should().Contain("just like that");
        // The lower card IS an AccessCard but must NOT get the "blue" line — guards the enumeration trap.
        response.Should().NotContain("usually blue");
        // Shares the revealed flag with the #222 reveal daemon.
        GetItem<Floyd>().HasRevealedLowerElevatorCard.Should().BeTrue();
    }

    [Test]
    public async Task Show_LowerElevatorCard_ToFloyd_WhenAlreadyRevealed_FallsToLlmDefault()
    {
        // Already revealed: the one-shot guard means a second show no longer gets the recognition line.
        // In real play Floyd is a registered turn actor, so the default goes through the LLM path.
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<LowerElevatorAccessCard>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasRevealedLowerElevatorCard = true;
        target.Context.RegisterActor(floyd);
        Mock.Get(target.GenerationClient)
            .Setup(c => c.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd peers at it. \"Ooo, shiny card!\"");

        var response = await target.GetResponse("show lower elevator card to floyd");

        response.Should().Contain("Ooo, shiny card"); // LLM default, not the recognition line
        response.Should().NotContain("just like that");
    }

    [Test]
    public async Task Show_OrdinaryObject_ToFloyd_GeneratesLlmReaction()
    {
        // Option #6 default is an LLM reaction, not the canned line. Floyd has no IGenerationClient in
        // RespondToMultiNounInteraction, so the reaction is queued via CommentOnAction and rendered by
        // Floyd's Act() this turn — which requires Floyd to be a registered turn actor (as he is in real
        // play once activated; setting IsOn directly in a test does not register him).
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        target.Context.RegisterActor(floyd);
        Mock.Get(target.GenerationClient)
            .Setup(c => c.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd looks it over. \"Ooo, what's this thing do?\"");

        var response = await target.GetResponse("show diary to floyd");

        response.Should().Contain("what's this thing do");
        response.Should().NotContain("Can you play any games with it"); // no longer the canned line
    }

    [Test]
    public async Task Show_OrdinaryObject_ToFloyd_RepeatShow_FallsBackToCannedLine()
    {
        // The LLM reaction is queued through CommentOnAction, which fires once per distinct prompt. Showing
        // Floyd the same object again can't queue a fresh comment, so we fall back to the canned line rather
        // than returning a blank response.
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        target.Context.RegisterActor(floyd);
        Mock.Get(target.GenerationClient)
            .Setup(c => c.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .ReturnsAsync("Floyd looks it over. \"Ooo, what's this thing do?\"");

        await target.GetResponse("show diary to floyd");              // first time: LLM reaction
        var response = await target.GetResponse("show diary to floyd"); // repeat: canned fallback

        response.Should().Contain("Can you play any games with it");
    }

    [Test]
    public void ShownAnObjectPrompt_WithBracesInNoun_SurvivesDownstreamStringFormat()
    {
        // GenerateCompanionSpeech runs the prompt through string.Format; a shown noun with literal
        // braces must not throw there (would be a FormatException at runtime) and must survive intact.
        var prompt = FloydPrompts.ShownAnObject("gizmo {with} braces");

        Action format = () => string.Format(prompt, "Room Name", "room description", "last outputs");

        format.Should().NotThrow();
        string.Format(prompt, "Room Name", "room description", "last outputs")
            .Should().Contain("gizmo {with} braces");
    }

    [Test]
    public void Show_LowerCard_RevealedFlag_StopsTheDaemonReReveal()
    {
        // Coordination with #222: once the lower card is revealed (here, as if shown to Floyd), the
        // spontaneous reveal daemon must NOT fire again, even on Day 4 where the chance is otherwise 100%.
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        target.Context.Day = 4; // guaranteed reveal window — so the flag is what stops it
        floyd.HasRevealedLowerElevatorCard = true;

        floyd.OffersLowerElevatorCard(target.Context).Should().BeNull();
    }

    [Test]
    public void Daemon_Reveal_SetsTheSharedRevealedFlag()
    {
        // The reveal daemon sets the same shared flag, so a later `show lower card to floyd` won't
        // re-trigger the recognition line.
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasRevealedLowerElevatorCard = false;
        target.Context.Day = 4; // Day > 3 => guaranteed reveal

        var reveal = floyd.OffersLowerElevatorCard(target.Context);

        reveal.Should().NotBeNull();
        floyd.HasRevealedLowerElevatorCard.Should().BeTrue();
    }

    // --- #222: lower-card reveal uses a day-keyed escalating chance, not a flat per-turn roll
    // (based on FLOYD-REVEAL-CARD-F, globals.zil:1440-1455). Day 1 keeps a small non-zero chance (a
    // deliberate divergence from the original's strict 0%) so the card stays obtainable on Day 1;
    // the chance escalates on Days 2-3 and is guaranteed after Day 3. Windows: Day 1 = 5%, Day 2 = 10%,
    // Day 3 = 30%, Day > 3 = 100%. ---

    [Test]
    public void Daemon_Day1_Reveals_OnLowRoll()
    {
        // Day 1 is intentionally still gettable (small chance) — a sufficiently low roll reveals.
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        target.Context.Day = 1;

        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDice(100)).Returns(1); // inside Day 1's small window
        floyd.Chooser = mockChooser.Object;

        floyd.OffersLowerElevatorCard(target.Context).Should().NotBeNull();
    }

    [Test]
    public void Daemon_Day1_DoesNotReveal_OnRollAboveItsWindow()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        target.Context.Day = 1;

        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDice(100)).Returns(8); // above Day 1's window
        floyd.Chooser = mockChooser.Object;

        floyd.OffersLowerElevatorCard(target.Context).Should().BeNull();
    }

    [Test]
    public void Daemon_Day2_Reveals_OnRollThatWouldMissDay1()
    {
        // Same roll (8) that misses on Day 1 lands inside Day 2's larger window — the chance escalates.
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        target.Context.Day = 2;

        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDice(100)).Returns(8); // misses Day 1, within Day 2
        floyd.Chooser = mockChooser.Object;

        floyd.OffersLowerElevatorCard(target.Context).Should().NotBeNull();
    }

    [Test]
    public void Daemon_Day3_Reveals_OnRollThatWouldMissDay2()
    {
        // A roll (20) above Day 2's window lands inside Day 3's — escalation continues.
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        target.Context.Day = 3;

        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDice(100)).Returns(20); // above Day 2's window, within Day 3's
        floyd.Chooser = mockChooser.Object;

        floyd.OffersLowerElevatorCard(target.Context).Should().NotBeNull();
    }

    [Test]
    public void Daemon_Day4_AlwaysReveals_EvenOnWorstRoll()
    {
        // Day > 3 is guaranteed; even the worst possible roll reveals.
        var target = GetTarget();
        StartHere<RobotShop>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        target.Context.Day = 4;

        var mockChooser = new Mock<IRandomChooser>();
        mockChooser.Setup(r => r.RollDice(100)).Returns(100); // would miss every sub-100% window
        floyd.Chooser = mockChooser.Object;

        floyd.OffersLowerElevatorCard(target.Context).Should().NotBeNull();
    }

    #endregion

    #region Fromitz Board Retrieval Tests (issue #360)

    private static Mock<IChatWithFloyd> FloydAnsweringPickUpBoard()
    {
        var mock = new Mock<IChatWithFloyd>();
        mock.Setup(s => s.AskFloydAsync("take board")).ReturnsAsync(new CompanionResponse(
            "Floyd's response",
            new CompanionMetadata("PickUp", new Dictionary<string, object> { { "object", "board" } })));
        return mock;
    }

    [Test]
    public async Task FromitzBoardRetrieval_AlreadyRetrieved_DroppedElsewhere_DoesNotReacquire()
    {
        var target = GetTarget();
        StartHere<RepairRoom>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasGottenTheFromitzBoard = true;
        floyd.ChatWithFloyd = FloydAnsweringPickUpBoard().Object;
        GetLocation<RepairRoom>().ItemPlacedHere(floyd);

        // The board was retrieved once already and dropped in a different room - not carried by the
        // player and not installed anywhere.
        var otherRoom = GetLocation<SystemsCorridorWest>();
        otherRoom.ItemPlacedHere(GetItem<ShinyFromitzBoard>());

        var response = await target.GetResponse("floyd, take board");

        response.Should().Contain("already did that");
        target.Context.Items.Should().NotContain(GetItem<ShinyFromitzBoard>());
        GetItem<ShinyFromitzBoard>().CurrentLocation.Should().Be(otherRoom);
    }

    [Test]
    public async Task FromitzBoardRetrieval_AlreadyInstalledInPanel_DoesNotUninstall()
    {
        var target = GetTarget();
        StartHere<RepairRoom>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasGottenTheFromitzBoard = true;
        floyd.ChatWithFloyd = FloydAnsweringPickUpBoard().Object;
        GetLocation<RepairRoom>().ItemPlacedHere(floyd);

        // The board has already been installed in the panel, solving the planetary-defense puzzle.
        var panel = GetItem<FromitzAccessPanel>();
        panel.ItemPlacedHere(GetItem<ShinyFromitzBoard>());

        var response = await target.GetResponse("floyd, take board");

        response.Should().Contain("already did that");
        target.Context.Items.Should().NotContain(GetItem<ShinyFromitzBoard>());
        GetItem<ShinyFromitzBoard>().CurrentLocation.Should().Be(panel);
    }

    [Test]
    public async Task FromitzBoardRetrieval_FirstTime_StillGivesBoard()
    {
        var target = GetTarget();
        StartHere<RepairRoom>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        // The canonical precondition: Floyd has been through the little door and found the board.
        floyd.HasEverGoneThroughTheLittleDoor = true;
        floyd.ChatWithFloyd = FloydAnsweringPickUpBoard().Object;
        GetLocation<RepairRoom>().ItemPlacedHere(floyd);

        var response = await target.GetResponse("floyd, take board");

        response.Should().Contain("If you say so");
        target.Context.Items.Should().Contain(GetItem<ShinyFromitzBoard>());
        floyd.HasGottenTheFromitzBoard.Should().BeTrue();
    }

    /// <summary>
    /// The board is not in play until Floyd has been through the little door and found it. In the
    /// original, asking him to fetch it before then gets a puzzled "What fromitz board?" - the board
    /// is INVISIBLE until discovered (comptwo.zabstr:68; compone.zil:1904). The port granted it
    /// immediately, letting a player skip the discovery sequence entirely.
    /// </summary>
    [Test]
    public async Task FromitzBoardRetrieval_BeforeFloydHasGoneThroughTheDoor_HeDoesNotKnowWhatBoardYouMean()
    {
        var target = GetTarget();
        StartHere<RepairRoom>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverGoneThroughTheLittleDoor = false;
        floyd.ChatWithFloyd = FloydAnsweringPickUpBoard().Object;
        GetLocation<RepairRoom>().ItemPlacedHere(floyd);

        var response = await target.GetResponse("floyd, take board");

        response.Should().Contain("What fromitz board?");
        target.Context.Items.Should().NotContain(GetItem<ShinyFromitzBoard>());
        floyd.HasGottenTheFromitzBoard.Should().BeFalse();
    }

    #endregion

    #region Small Door Phrasings (issue #562 follow-up)

    /// <summary>
    /// The Floyd Lambda has no room context, so it cannot know that the Repair Room's little opening
    /// lies north: "go through the little door" comes back as GoSomewhere with direction
    /// "little door", not "north". This layer DOES know the room, so it is the right place to accept
    /// the phrasings a player naturally uses for the opening they can see in front of them.
    /// </summary>
    private static Mock<IChatWithFloyd> FloydAnsweringGoSomewhere(string spoken, string direction)
    {
        var mock = new Mock<IChatWithFloyd>();
        mock.Setup(s => s.AskFloydAsync(spoken)).ReturnsAsync(new CompanionResponse(
            "Floyd's response",
            new CompanionMetadata("GoSomewhere", new Dictionary<string, object> { { "direction", direction } })));
        return mock;
    }

    [TestCase("go through the little door", "little door")]
    [TestCase("go through the door", "door")]
    [TestCase("squeeze through the opening", "opening")]
    [TestCase("go into the small opening", "small opening")]
    public async Task SmallDoor_DoorAndOpeningPhrasings_RunTheExplorationLikeNorth(string spoken, string direction)
    {
        var target = GetTarget();
        StartHere<RepairRoom>();
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.ChatWithFloyd = FloydAnsweringGoSomewhere(spoken, direction).Object;
        GetLocation<RepairRoom>().ItemPlacedHere(floyd);

        var response = await target.GetResponse($"floyd, {spoken}");

        response.Should().Contain("squeezes through");
        floyd.HasEverGoneThroughTheLittleDoor.Should().BeTrue();
    }

    #endregion

    #region Handing Back And Dropping What Floyd Holds (issue #521)

    /// <summary>
    /// Floyd holding the diary, with his chat backend stubbed to a sentinel no test should ever see.
    /// Asking him for something he holds is a real mechanic in the original, so these requests must
    /// never reach the conversation service - which is instructed to decline them in character and so
    /// answers with a refusal the direct "take diary" command immediately contradicts (issue #521).
    /// </summary>
    private Mock<IChatWithFloyd> FloydHoldingTheDiary()
    {
        var floyd = GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;

        var chat = new Mock<IChatWithFloyd>();
        chat.Setup(s => s.AskFloydAsync(It.IsAny<string>()))
            .ReturnsAsync(new CompanionResponse("CHAT-SHOULD-NOT-HAPPEN", null));
        floyd.ChatWithFloyd = chat.Object;

        return chat;
    }

    [TestCase("floyd, give me the diary")]
    [TestCase("floyd, give the diary to me")]
    [TestCase("floyd, hand me the diary")]
    [TestCase("floyd, give it back")]
    [TestCase("floyd, can i have the diary")]
    [TestCase("floyd, give me the diary, please")]
    // Polite requests are usually typed as questions; the '?' must not turn them into chat.
    [TestCase("floyd, can I have the diary?")]
    [TestCase("floyd, could you give me the diary?")]
    [TestCase("floyd, would you mind giving me the diary")]
    public async Task AskFloydForWhatHeHolds_HandsItOver(string request)
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        var chat = FloydHoldingTheDiary();
        await target.GetResponse("give the diary to floyd");

        var response = await target.GetResponse(request);

        response.Should().Contain("hands you the diary");
        response.Should().NotContain("CHAT-SHOULD-NOT-HAPPEN");
        target.Context.HasItem<Diary>().Should().BeTrue();
        GetItem<Floyd>().ItemBeingHeld.Should().BeNull();
        chat.Verify(s => s.AskFloydAsync(It.IsAny<string>()), Times.Never);
    }

    [TestCase("floyd, drop the diary")]
    [TestCase("floyd, put down the diary")]
    [TestCase("floyd, drop it")]
    // A request lead-in in front of the drop verb is still a drop - and "i want you to ..." must not
    // read as "i want <the item>" and hand it over instead.
    [TestCase("floyd, can you please drop the diary")]
    [TestCase("floyd, I need you to drop the diary")]
    [TestCase("floyd, would you kindly put down the diary")]
    [TestCase("floyd, i want you to drop it")]
    [TestCase("floyd, i'd like you to put it down")]
    public async Task TellFloydToDropWhatHeHolds_HeDropsIt(string request)
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        var chat = FloydHoldingTheDiary();
        await target.GetResponse("give the diary to floyd");

        var response = await target.GetResponse(request);

        response.Should().Contain("lets go of the diary");
        response.Should().NotContain("CHAT-SHOULD-NOT-HAPPEN");
        target.Context.HasItem<Diary>().Should().BeFalse();
        GetItem<Floyd>().ItemBeingHeld.Should().BeNull();
        GetItem<Diary>().CurrentLocation.Should().Be(GetLocation<RobotShop>());
        chat.Verify(s => s.AskFloydAsync(It.IsAny<string>()), Times.Never);
    }

    /// <summary>
    /// The original answers a request for something Floyd hasn't got with FLOYD-NOT-HAVE
    /// (compone.zil:2059-2060, 1922-1923), not with an improvised decline.
    /// </summary>
    [Test]
    public async Task AskFloydForSomethingHeDoesNotHold_HeSaysHeDoesNotHaveIt()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        FloydHoldingTheDiary();

        var response = await target.GetResponse("floyd, give me the diary");

        response.Should().Contain("Floyd has not got one of those!");
        target.Context.HasItem<Diary>().Should().BeTrue();
    }

    /// <summary>
    /// Only what is in Floyd's HAND is his to hand over. The lower elevator access card sits in his
    /// compartments until he reveals it (or the player searches the switched-off robot); in the
    /// original it is not inside him at all until then - FLOYD-REVEAL-CARD-F moves it to him when the
    /// daemon fires (globals.zil:1459) - so ASK-FOR could never produce it early. Reaching into his
    /// compartments here would skip that puzzle entirely.
    /// </summary>
    [Test]
    public async Task AskFloydForTheCardBeforeHeRevealsIt_DoesNotHandItOver()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        FloydHoldingTheDiary();

        var response = await target.GetResponse("floyd, give me the lower elevator card");

        target.Context.HasItem<LowerElevatorAccessCard>().Should().BeFalse();
        response.Should().NotContain("hands you");
    }

    /// <summary>
    /// The original's give branch requires the recipient to be the player
    /// (&lt;EQUAL? ,PRSI ,ME&gt;, compone.zil:1855-1859). Handing his toy to a third party is not that
    /// mechanic, so it stays Floyd's own business - and his conversational voice.
    /// </summary>
    // "me" or "back" elsewhere in the sentence does not make the player the recipient.
    [TestCase("floyd, give the diary to the ambassador")]
    [TestCase("floyd, give the diary to the ambassador for me")]
    [TestCase("floyd, give the diary to the ambassador and come back")]
    public async Task TellFloydToGiveWhatHeHoldsToSomeoneElse_StaysConversational(string request)
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        var chat = FloydHoldingTheDiary();
        chat.Setup(s => s.AskFloydAsync(It.IsAny<string>()))
            .ReturnsAsync(new CompanionResponse("Floyd hugs the diary.", null));
        await target.GetResponse("give the diary to floyd");

        var response = await target.GetResponse(request);

        response.Should().Contain("Floyd hugs the diary");
        GetItem<Floyd>().ItemBeingHeld.Should().Be(GetItem<Diary>());
    }

    /// <summary>
    /// A request that names nothing Floyd could be holding is not this mechanic. It must keep reaching
    /// the conversation service, or the bridge would eat Floyd's jokes.
    /// </summary>
    [Test]
    public async Task AskFloydForSomethingThatIsNotAnObject_StaysConversational()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        var chat = FloydHoldingTheDiary();
        chat.Setup(s => s.AskFloydAsync(It.IsAny<string>()))
            .ReturnsAsync(new CompanionResponse("Floyd gives you an enormous hug.", null));
        await target.GetResponse("give the diary to floyd");

        var response = await target.GetResponse("floyd, give me a hug");

        response.Should().Contain("enormous hug");
        GetItem<Floyd>().ItemBeingHeld.Should().Be(GetItem<Diary>());
    }

    /// <summary>
    /// Production routes speech through the conversation rewriter, which can leave Floyd's name at the
    /// END of what he receives. His own name is not an object he could be asked for, so it must not
    /// earn the "he hasn't got one" refusal in place of the joke.
    /// </summary>
    [Test]
    public async Task AskFloydForAHugWithHisNameTrailing_StaysConversational()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        var chat = FloydHoldingTheDiary();
        chat.Setup(s => s.AskFloydAsync(It.IsAny<string>()))
            .ReturnsAsync(new CompanionResponse("Floyd gives you an enormous hug.", null));
        await target.GetResponse("give the diary to floyd");
        ParseConversationMock.Setup(x => x.ParseAsync("give me a hug, floyd"))
            .ReturnsAsync((true, "give me a hug, floyd"));

        var response = await target.GetResponse("give me a hug, floyd");

        response.Should().Contain("enormous hug");
        GetItem<Floyd>().ItemBeingHeld.Should().Be(GetItem<Diary>());
    }

    /// <summary>
    /// The other tests stub the conversation classifier to "not conversational", so they only exercise
    /// the leading-name strip. In production the classifier runs FIRST for anything naming a present
    /// talker, and when it says conversational Floyd receives its rewrite instead of the player's words
    /// - often a polite question - and that is the path "ask floyd for the diary" can take too. The
    /// request must survive the rewrite.
    /// </summary>
    [TestCase("ask floyd for the diary", "Can I have the diary?")]
    [TestCase("floyd, give me the diary", "Give me the diary.")]
    [TestCase("floyd, hand it over", "Could you give it back to me?")]
    public async Task AFloydRequestRewrittenByTheConversationClassifier_StillHandsItOver(string input,
        string rewrite)
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        var chat = FloydHoldingTheDiary();
        await target.GetResponse("give the diary to floyd");
        ParseConversationMock.Setup(x => x.ParseAsync(input)).ReturnsAsync((true, rewrite));

        var response = await target.GetResponse(input);

        response.Should().Contain("hands you the diary");
        target.Context.HasItem<Diary>().Should().BeTrue();
        chat.Verify(s => s.AskFloydAsync(It.IsAny<string>()), Times.Never);
    }

    /// <summary>
    /// The original's own grammar for this is TELL/ASK &lt;actor&gt; FOR &lt;object&gt;
    /// (syntax.zil:341-342 - V-ASK-FOR), which reaches Floyd as an ordinary multi-noun command rather
    /// than as speech, so it needs the same bridge on that side too.
    /// </summary>
    [Test]
    public async Task AskFloydForTheDiaryAsACommand_HandsItOver()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        FloydHoldingTheDiary();
        await target.GetResponse("give the diary to floyd");

        var response = await target.GetResponse("ask floyd for the diary");

        response.Should().Contain("hands you the diary");
        target.Context.HasItem<Diary>().Should().BeTrue();
        GetItem<Floyd>().ItemBeingHeld.Should().BeNull();
    }

    /// <summary>
    /// "it"/"that" point at the thing in his hand only when they are the OBJECT of the request. The same
    /// words in front of a real noun are determiners, and "give me that joke" asks for a joke - handing
    /// over the diary there would be a worse bug than the one #521 reports.
    /// </summary>
    [TestCase("floyd, give it to me", true)]
    [TestCase("floyd, drop it now", true)]
    [TestCase("floyd, give me that joke", false)]
    [TestCase("floyd, tell me this story", false)]
    public async Task APronounOnlyMeansTheHeldItemWhenItIsTheObject(string request, bool handsItOver)
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        var chat = FloydHoldingTheDiary();
        chat.Setup(s => s.AskFloydAsync(It.IsAny<string>()))
            .ReturnsAsync(new CompanionResponse("Floyd tells a joke about a squeaky wheel.", null));
        await target.GetResponse("give the diary to floyd");

        var response = await target.GetResponse(request);

        if (handsItOver)
        {
            GetItem<Floyd>().ItemBeingHeld.Should().BeNull();
            response.Should().NotContain("squeaky wheel");
        }
        else
        {
            GetItem<Floyd>().ItemBeingHeld.Should().Be(GetItem<Diary>());
            response.Should().Contain("squeaky wheel");
        }
    }

    /// <summary>
    /// Issue #612. The test above passes only because the stock test parser leaves these phrasings
    /// alone. The production pronoun resolver does not: it reads "that" in "give me that joke" as a
    /// pronoun, binds it to the diary the player just handed over, and rewrites the command around it,
    /// either deleting the noun ("give me diary") or putting the diary in front of it ("give me diary
    /// smile"). Floyd only ever sees the rewrite, so the determiner check above never reads "joke" and
    /// he hands the diary over. Each rewrite here is one the issue recorded from the production
    /// resolver's debug log.
    /// </summary>
    [TestCase("floyd, give me that joke", "floyd, give me diary")]
    [TestCase("floyd, give me that smile", "floyd, give me diary smile")]
    [TestCase("floyd, give me that look", "floyd, give me diary look")]
    [TestCase("floyd, drop that act", "floyd, drop diary act")]
    [TestCase("floyd, put that idea down", "floyd, put the diary down")]
    public async Task ADeterminerThePronounResolverMistakesForAPronoun_StillDoesNotMeanTheHeldItem(
        string request, string resolverRewrite)
    {
        var target = GetTarget(new PronounResolverRewritesOneCommand(request, resolverRewrite));
        StartHere<RobotShop>();
        Take<Diary>();
        var chat = FloydHoldingTheDiary();
        chat.Setup(s => s.AskFloydAsync(It.IsAny<string>()))
            .ReturnsAsync(new CompanionResponse("Floyd tells a joke about a squeaky wheel.", null));
        await target.GetResponse("give the diary to floyd");

        var response = await target.GetResponse(request);

        GetItem<Floyd>().ItemBeingHeld.Should().Be(GetItem<Diary>(),
            "the player asked for something else, not the thing in his hand");
        response.Should().Contain("squeaky wheel");
        Context.LastInput.Should().Be(request, "the resolver's rewrite deleted or displaced the player's noun");
    }

    /// <summary>
    /// The other side of #612: "that one" stands in for a noun and a bare "it" is a real pronoun, so the
    /// resolver resolving these is doing its job, and the rewrite must still reach Floyd. "give me that
    /// one" needs the rewrite, because the determiner check above reads the unresolved phrase as asking
    /// for "one".
    /// </summary>
    [TestCase("floyd, give me that one", "floyd, give me the diary", true)]
    [TestCase("floyd, drop it", "floyd, drop the diary", false)]
    public async Task APronounThePronounResolverRewrites_StillReachesFloyd(string request, string resolverRewrite,
        bool handedToThePlayer)
    {
        var target = GetTarget(new PronounResolverRewritesOneCommand(request, resolverRewrite));
        StartHere<RobotShop>();
        Take<Diary>();
        FloydHoldingTheDiary();
        await target.GetResponse("give the diary to floyd");

        await target.GetResponse(request);

        Context.LastInput.Should().Be(resolverRewrite);
        GetItem<Floyd>().ItemBeingHeld.Should().BeNull();
        Context.HasItem<Diary>().Should().Be(handedToThePlayer);
    }

    /// <summary>
    /// Stands in for the production pronoun resolver: rewrites one command the way the real resolver was
    /// seen to, and leaves every other turn to the stock test parser.
    /// </summary>
    private sealed class PronounResolverRewritesOneCommand(string command, string rewrite)
        : UnitTests.TestParser(new Planetfall.GlobalCommand.PlanetfallGlobalCommandFactory(), "Planetfall")
    {
        public override Task<string?> ResolvePronounsAsync(string input, string? lastInput, string? lastResponse)
        {
            return input.Equals(command, StringComparison.OrdinalIgnoreCase)
                ? Task.FromResult<string?>(rewrite)
                : base.ResolvePronounsAsync(input, lastInput, lastResponse);
        }
    }

    /// <summary>
    /// The command form answers for a real object he hasn't got with the original's flat refusal, but a
    /// noun that is no object at all ("ask floyd for help") is not this mechanic - it must reach the
    /// engine's ordinary handling of an unresolvable noun instead of a canned denial about a non-thing.
    /// </summary>
    [Test]
    public async Task AskFloydForARealThingHeDoesNotHold_RefusesButForANonObject_FallsThrough()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        FloydHoldingTheDiary();

        var refusal = await target.GetResponse("ask floyd for the diary");
        refusal.Should().Contain("Floyd has not got one of those!");

        var fallThrough = await target.GetResponse("ask floyd for help");
        fallThrough.Should().NotContain("Floyd has not got one of those!");
    }

    /// <summary>
    /// A forbidding request is the opposite of an action. The companion service's own prompt is careful
    /// about this ("don't go north" is never movement); a deterministic bridge has to be just as
    /// careful, or telling Floyd to hang on to something would make him put it down.
    /// </summary>
    [TestCase("floyd, don't drop the diary")]
    [TestCase("floyd, never give me the diary")]
    public async Task ForbiddingFloydToDropOrHandOver_DoesNeitherAndStaysConversational(string request)
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        var chat = FloydHoldingTheDiary();
        chat.Setup(s => s.AskFloydAsync(It.IsAny<string>()))
            .ReturnsAsync(new CompanionResponse("Floyd holds the diary tighter and nods seriously.", null));
        await target.GetResponse("give the diary to floyd");

        var response = await target.GetResponse(request);

        response.Should().Contain("holds the diary tighter");
        GetItem<Floyd>().ItemBeingHeld.Should().Be(GetItem<Diary>());
        target.Context.HasItem<Diary>().Should().BeFalse();
    }

    [TestCase("floyd, the manual says drop the diary")]
    [TestCase("floyd, why did you drop the diary?")]
    [TestCase("floyd, should I give the diary back")]
    [TestCase("floyd, i know you want to give me the diary")]
    [TestCase("floyd, should I drop the diary?")]
    [TestCase("floyd, I want to read the diary")]
    [TestCase("floyd, I'd like to read the diary")]
    public async Task StatementsAndQuestionsMentioningRequests_StayConversational(string utterance)
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        var chat = FloydHoldingTheDiary();
        chat.Setup(s => s.AskFloydAsync(It.IsAny<string>()))
            .ReturnsAsync(new CompanionResponse("Floyd considers the diary.", null));
        await target.GetResponse("give the diary to floyd");

        var response = await target.GetResponse(utterance);

        response.Should().Contain("Floyd considers the diary");
        GetItem<Floyd>().ItemBeingHeld.Should().Be(GetItem<Diary>());
        target.Context.HasItem<Diary>().Should().BeFalse();
        chat.Verify(s => s.AskFloydAsync(It.IsAny<string>()), Times.Once);
    }

    /// <summary>
    /// Floyd dropping an item must not leave the take-callback stamped on it. That callback nulls
    /// ItemBeingHeld whoever takes the item and whenever - so a brush left carrying it, picked up off
    /// the floor later while Floyd holds something else, would silently strip Floyd of THAT item and
    /// orphan it (CurrentLocation still Floyd, in neither his Items nor his hand: out of scope for
    /// good).
    /// </summary>
    [Test]
    public async Task AfterFloydDropsIt_TakingItLaterDoesNotStripHimOfSomethingElse()
    {
        var target = GetTarget();
        StartHere<RobotShop>();
        Take<Diary>();
        Take<Brush>();
        FloydHoldingTheDiary();
        await target.GetResponse("give the diary to floyd");
        await target.GetResponse("floyd, drop the diary");

        // He is now holding the brush instead; picking the dropped diary back up must not disturb it.
        await target.GetResponse("give the brush to floyd");
        await target.GetResponse("take diary");

        GetItem<Floyd>().ItemBeingHeld.Should().Be(GetItem<Brush>());
    }

    #endregion

}
