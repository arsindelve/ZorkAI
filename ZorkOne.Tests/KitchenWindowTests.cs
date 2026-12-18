using FluentAssertions;
using GameEngine;
using GameEngine.Item.ItemProcessor;
using Model;
using Model.AIParsing;
using Model.Intent;
using Model.Interaction;
using Moq;
using ZorkOne.GlobalCommand;
using ZorkOne.Item;
using ZorkOne.Location;

namespace ZorkOne.Tests;

public class KitchenWindowTests : EngineTestsBase
{
    /// <summary>
    ///     An engine whose AI parser answers every command with <paramref name="aiResponse" />, run through
    ///     the production <see cref="ParsingHelper.GetIntent" />. Each case below is a shape the live parser
    ///     (gpt-5.4) was observed to return for the phrasing it is paired with, plus the gpt-4o shapes it
    ///     replaced. The shapes drift between runs and models, so the engine has to get the player into
    ///     the house from every one of them - and CI must not depend on which one the model picks today.
    /// </summary>
    private GameEngine<ZorkI, ZorkIContext> GetTargetParsedAs(string aiResponse)
    {
        var ai = new Mock<IAIParser>();
        ai.Setup(p => p.AskTheAIParser(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync((string input, string _, string _) => ParsingHelper.GetIntent(input, aiResponse, null));

        var target = GetTarget(new IntentParser(ai.Object, new ZorkOneGlobalCommandFactory()));
        target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
        return target;
    }

    // (player input, what the AI parser answered)
    protected static readonly object[] EnterTheHouseShapes =
    [
        // "enter the house" / "go into the house": goto the house, with and without the direction.
        new object[] { "enter the house", "<intent>goto</intent><verb>enter</verb><noun>house</noun><direction>enter</direction>" },
        new object[] { "enter the house", "<intent>goto</intent><verb>enter</verb><noun>house</noun>" },
        new object[] { "go into the house", "<intent>goto</intent><verb>go</verb><noun>house</noun><direction>in</direction>" },
        new object[] { "go into the house", "<intent>goto</intent><verb>go</verb><noun>house</noun>" },
        new object[] { "go into the house", "<intent>move</intent><verb>go</verb><direction>in</direction>" },
        new object[] { "enter the house", "<intent>move</intent><verb>enter</verb><noun>house</noun><direction>enter</direction>" },
        new object[] { "enter the house", "<intent>board</intent><verb>enter</verb><noun>house</noun>" },

        // Through the window: goto the window (with and without a direction), a move tagged with the
        // window, boarding the window, or an action on the window.
        new object[] { "go through the window", "<intent>goto</intent><verb>go</verb><noun>window</noun><direction>enter</direction>" },
        new object[] { "go through the window", "<intent>goto</intent><verb>go</verb><noun>window</noun>" },
        new object[] { "enter window", "<intent>goto</intent><verb>enter</verb><noun>window</noun>" },
        new object[] { "enter window", "<intent>board</intent><verb>enter</verb><noun>window</noun>" },
        new object[] { "climb through the window", "<intent>goto</intent><verb>climb</verb><noun>window</noun>" },
        new object[] { "climb through the window", "<intent>move</intent><verb>climb</verb><noun>window</noun><direction>enter</direction>" },
        new object[] { "climb through the window", "<intent>act</intent><verb>climb</verb><noun>window</noun><preposition>through</preposition>" },
        new object[] { "walk through the window", "<intent>act</intent><verb>walk</verb><noun>window</noun><preposition>through</preposition>" },
        new object[] { "crawl through the window", "<intent>move</intent><verb>crawl</verb><noun>window</noun><direction>enter</direction>" },
        new object[] { "squeeze through the window", "<intent>goto</intent><verb>enter</verb><noun>window</noun><direction>enter</direction>" },
        new object[] { "jump through the window", "<intent>goto</intent><verb>jump</verb><noun>window</noun>" },

        // The house AND the window, in either order, with and without a direction.
        new object[] { "enter the house through the window", "<intent>goto</intent><verb>enter</verb><noun>house</noun><noun>window</noun><preposition>through</preposition><direction>enter</direction>" },
        new object[] { "enter the house through the window", "<intent>goto</intent><verb>enter</verb><noun>house</noun><noun>window</noun><preposition>through</preposition>" },
        new object[] { "use the window to go into the house", "<intent>goto</intent><verb>go</verb><noun>window</noun><noun>house</noun>" },
        new object[] { "use the window to go into the house", "<intent>goto</intent><verb>go</verb><noun>house</noun><direction>in</direction>" },
        new object[] { "use the window to go into the house", "<intent>move</intent><verb>go</verb><noun>window</noun><preposition>into</preposition><noun>house</noun><direction>in</direction>" },
        new object[] { "get in the house through the window", "<intent>goto</intent><verb>enter</verb><noun>house</noun><noun>window</noun><preposition>through</preposition><direction>in</direction>" },
        new object[] { "get in the house through the window", "<intent>goto</intent><verb>enter</verb><noun>house</noun><noun>window</noun><preposition>through</preposition>" },
        new object[] { "go in", "<intent>move</intent><verb>go</verb><direction>in</direction>" },

        // The shape the parser's own prompt asks for: rule 4 omits <preposition> when there is only one
        // noun, so the preposition survives only in the player's words.
        new object[] { "climb through the window", "<intent>act</intent><verb>climb</verb><noun>window</noun>" },
        new object[] { "climb in the window", "<intent>act</intent><verb>climb</verb><noun>window</noun>" },
        new object[] { "crawl into the window", "<intent>act</intent><verb>crawl</verb><noun>window</noun>" },

        // The window by its full name: rule 3 keeps adjectives inside <noun>. The original's window is
        // ADJECTIVE KITCHEN SMALL (zork1/1dungeon.zil:96).
        new object[] { "climb through the kitchen window", "<intent>act</intent><verb>climb</verb><noun>kitchen window</noun><preposition>through</preposition>" },
        new object[] { "squeeze through the small window", "<intent>act</intent><verb>squeeze</verb><noun>small window</noun>" },
        new object[] { "go through the kitchen window", "<intent>goto</intent><verb>go</verb><noun>kitchen window</noun>" }
    ];

    // (player input, what the AI parser answered) for leaving the house the same way, from the Kitchen.
    protected static readonly object[] LeaveTheHouseShapes =
    [
        new object[] { "crawl out the window", "<intent>act</intent><verb>crawl</verb><noun>window</noun><preposition>out</preposition>" },
        new object[] { "crawl out the window", "<intent>act</intent><verb>crawl</verb><noun>window</noun>" },
        new object[] { "jump out of the window", "<intent>act</intent><verb>jump</verb><noun>window</noun><preposition>out of</preposition>" },
        new object[] { "climb out the window", "<intent>act</intent><verb>climb</verb><noun>window</noun>" },
        new object[] { "exit window", "<intent>act</intent><verb>exit</verb><noun>window</noun>" },
        new object[] { "climb through the kitchen window", "<intent>act</intent><verb>climb</verb><noun>kitchen window</noun><preposition>through</preposition>" }
    ];

    /// <summary>
    ///     From Behind House, entering the house means climbing in through the kitchen window. The original
    ///     game does this for the window (KITCHEN-WINDOW-F walks west on WALK/BOARD/THROUGH,
    ///     zork1/1actions.zil:251-256) and for the house itself (WHITE-HOUSE-F goes to the Kitchen on
    ///     THROUGH when standing at EAST-OF-HOUSE, zork1/1actions.zil:117-123), and gives the window's
    ///     closed message instead when it is shut.
    /// </summary>
    [TestFixture]
    public class EnteringTheHouseFromBehindHouse : KitchenWindowTests
    {
        [TestCaseSource(typeof(KitchenWindowTests), nameof(EnterTheHouseShapes))]
        public async Task WindowOpen_EndsUpInTheKitchen(string input, string aiResponse)
        {
            var target = GetTargetParsedAs(aiResponse);
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            var response = await target.GetResponse(input);

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>(response);
        }

        [TestCaseSource(typeof(KitchenWindowTests), nameof(EnterTheHouseShapes))]
        public async Task WindowClosed_StaysOutside_AndSaysTheWindowIsClosed(string input, string aiResponse)
        {
            var target = GetTargetParsedAs(aiResponse);

            var response = await target.GetResponse(input);

            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>(response);
            response.Should().Contain("The kitchen window is closed.");
        }

        [TestCase("in")]
        [TestCase("west")]
        [TestCase("w")]
        public async Task BareDirection_WindowOpen_EndsUpInTheKitchen(string input)
        {
            var target = GetTargetParsedAs("<intent>act</intent>");
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            await target.GetResponse(input);

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>();
        }

        // Approaching the window, or walking around it, is not passing through it: the original's WALK TO
        // is V-WALK-TO and WALK AROUND is V-WALK-AROUND, not V-WALK (zork1/gsyntax.zil:538-539).
        [TestCase("walk to the window", "<intent>act</intent><verb>walk</verb><noun>window</noun><preposition>to</preposition>")]
        [TestCase("walk around the window", "<intent>act</intent><verb>walk</verb><noun>window</noun><preposition>around</preposition>")]
        [TestCase("step toward the window", "<intent>act</intent><verb>step</verb><noun>window</noun><preposition>toward</preposition>")]
        [TestCase("walk to the window", "<intent>act</intent><verb>walk</verb><noun>window</noun>")]
        public async Task Should_StayOutside_When_WalkingToOrAroundTheOpenWindow(string input, string aiResponse)
        {
            var target = GetTargetParsedAs(aiResponse);
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            var response = await target.GetResponse(input);

            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>(response);
        }
    }

    /// <summary>
    ///     The way back out is the same window: KITCHEN-WINDOW-F walks east from the Kitchen
    ///     (zork1/1actions.zil:251-256). The Kitchen side speaks of going OUT of it.
    /// </summary>
    [TestFixture]
    public class LeavingTheHouseFromTheKitchen : KitchenWindowTests
    {
        [TestCaseSource(typeof(KitchenWindowTests), nameof(LeaveTheHouseShapes))]
        public async Task Should_EndUpBehindTheHouse_When_TheWindowIsOpen(string input, string aiResponse)
        {
            var target = GetTargetParsedAs(aiResponse);
            target.Context.CurrentLocation = Repository.GetLocation<Kitchen>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            var response = await target.GetResponse(input);

            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>(response);
        }

        [TestCaseSource(typeof(KitchenWindowTests), nameof(LeaveTheHouseShapes))]
        public async Task Should_StayInTheKitchen_AndSayTheWindowIsClosed_When_TheWindowIsShut(string input,
            string aiResponse)
        {
            var target = GetTargetParsedAs(aiResponse);
            target.Context.CurrentLocation = Repository.GetLocation<Kitchen>();

            var response = await target.GetResponse(input);

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>(response);
            response.Should().Contain("The kitchen window is closed.");
        }

        [Test]
        public async Task Should_StayOutside_When_ClimbingOutOfTheWindowFromBehindHouse()
        {
            // Out of the window, said from outside, is not a way into the house.
            var target = GetTargetParsedAs(
                "<intent>act</intent><verb>climb</verb><noun>window</noun><preposition>out of</preposition>");
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            var response = await target.GetResponse("climb out of the window");

            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>(response);
        }
    }

    /// <summary>
    ///     Looking through the window looks; it never moves you. The original answers with what is on the
    ///     far side (KITCHEN-WINDOW-F, LOOK-INSIDE, zork1/1actions.zil:257-262), open or not.
    /// </summary>
    [TestFixture]
    public class LookingThroughTheWindow : KitchenWindowTests
    {
        [TestCase("look through the window", "<intent>act</intent><verb>look</verb><noun>window</noun><preposition>through</preposition>", true)]
        [TestCase("look through the window", "<intent>act</intent><verb>look</verb><noun>window</noun><preposition>through</preposition>", false)]
        [TestCase("peer through the window", "<intent>act</intent><verb>peer</verb><noun>window</noun><preposition>through</preposition>", true)]
        [TestCase("look in the window", "<intent>look</intent><verb>look</verb><noun>window</noun><preposition>in</preposition>", false)]
        // Rule 4's one-noun shape (no <preposition>), and the window by its full name.
        [TestCase("look through the window", "<intent>act</intent><verb>look</verb><noun>window</noun>", true)]
        [TestCase("look through the small window", "<intent>act</intent><verb>look</verb><noun>small window</noun><preposition>through</preposition>", false)]
        [TestCase("try to look through the small window", "<intent>act</intent><verb>look</verb><noun>small window</noun>", false)]
        [TestCase("peer into the kitchen window", "<intent>act</intent><verb>peer</verb><noun>kitchen window</noun>", true)]
        public async Task FromBehindHouse_SeesTheKitchen_AndStaysPut(string input, string aiResponse, bool open)
        {
            var target = GetTargetParsedAs(aiResponse);
            Repository.GetItem<KitchenWindow>().IsOpen = open;

            var response = await target.GetResponse(input);

            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>();
            response.Should().Contain("what appears to be a kitchen");
        }

        [TestCase("look through the window", "<intent>act</intent><verb>look</verb><noun>window</noun><preposition>through</preposition>")]
        [TestCase("look out the window", "<intent>act</intent><verb>look</verb><noun>window</noun><preposition>out</preposition>")]
        [TestCase("look out of the window", "<intent>act</intent><verb>look</verb><noun>window</noun>")]
        public async Task FromTheKitchen_SeesTheForestSide_AndStaysPut(string input, string aiResponse)
        {
            var target = GetTargetParsedAs(aiResponse);
            target.Context.CurrentLocation = Repository.GetLocation<Kitchen>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            var response = await target.GetResponse(input);

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>();
            response.Should().Contain("a clear area leading towards a forest");
        }

        [Test]
        public async Task ExamineWindow_IsStillAnExamine()
        {
            var target = GetTargetParsedAs("<intent>act</intent><verb>examine</verb><noun>window</noun>");
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            var response = await target.GetResponse("examine the window");

            response.Should().Contain("The kitchen window is open");
        }
    }


    /// <summary>
    ///     The window only walks you through when the command says to go through it. Climbing, moving or
    ///     jumping the window with no "through"/"into", and opening, closing or examining it, leave you
    ///     where you are - with the window wide open, the case where a wrong move would be easiest to miss.
    /// </summary>
    [TestFixture]
    public class CommandsThatDoNotGoThroughTheWindow : KitchenWindowTests
    {
        [TestCase("climb the window", "<intent>act</intent><verb>climb</verb><noun>window</noun>")]
        [TestCase("move the window", "<intent>act</intent><verb>move</verb><noun>window</noun>")]
        [TestCase("jump on the window", "<intent>act</intent><verb>jump</verb><noun>window</noun><preposition>on</preposition>")]
        [TestCase("squeeze the window", "<intent>act</intent><verb>squeeze</verb><noun>window</noun>")]
        [TestCase("look at the window", "<intent>act</intent><verb>look</verb><noun>window</noun><preposition>at</preposition>")]
        [TestCase("examine the window", "<intent>act</intent><verb>examine</verb><noun>window</noun>")]
        [TestCase("close the window", "<intent>act</intent><verb>close</verb><noun>window</noun>")]
        [TestCase("touch the window", "<intent>act</intent><verb>touch</verb><noun>window</noun>")]
        public async Task WindowOpen_StaysBehindTheHouse(string input, string aiResponse)
        {
            var target = GetTargetParsedAs(aiResponse);
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            var response = await target.GetResponse(input);

            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>(response);
        }

        [Test]
        public async Task OpenTheWindow_OpensIt_AndStaysPut()
        {
            var target = GetTargetParsedAs("<intent>act</intent><verb>open</verb><noun>window</noun>");

            var response = await target.GetResponse("open the window");

            response.Should().Contain("With great effort, you open the window far enough to allow entry.");
            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>();
        }

        [Test]
        public async Task LookThroughTheWindow_InARoomWithoutIt_DoesNotDescribeTheKitchen()
        {
            // The window answers look-through only where it is in scope; elsewhere it isn't there to see
            // through, and nothing moves.
            var target = GetTargetParsedAs(
                "<intent>act</intent><verb>look</verb><noun>window</noun><preposition>through</preposition>");
            target.Context.CurrentLocation = Repository.GetLocation<WestOfHouse>();

            var response = await target.GetResponse("look through the window");

            target.Context.CurrentLocation.Should().BeOfType<WestOfHouse>();
            response.Should().NotContain("what appears to be a kitchen");
        }
    }

    // (player input, what the AI parser answered) - the way back out, from the Kitchen.
    protected static readonly object[] LeaveThroughTheWindowShapes =
    [
        new object[] { "go through the window", "<intent>goto</intent><verb>go</verb><noun>window</noun>" },
        new object[] { "go through the window", "<intent>goto</intent><verb>go</verb><noun>window</noun><direction>out</direction>" },
        new object[] { "climb out the window", "<intent>move</intent><verb>climb</verb><noun>window</noun><direction>out</direction>" },
        new object[] { "go out", "<intent>move</intent><verb>go</verb><direction>out</direction>" },
        new object[] { "exit through the window", "<intent>disembark</intent><verb>exit</verb><noun>window</noun>" },
        new object[] { "board the window", "<intent>board</intent><verb>board</verb><noun>window</noun>" },
        new object[] { "climb through the window", "<intent>act</intent><verb>climb</verb><noun>window</noun><preposition>through</preposition>" },
        new object[] { "walk through the window", "<intent>act</intent><verb>walk</verb><noun>window</noun><preposition>through</preposition>" }
    ];

    /// <summary>
    ///     The same rules from the other side: the window is the gating item of the Kitchen's exit east, so
    ///     every shape that took you in from Behind House takes you back out (KITCHEN-WINDOW-F walks east
    ///     from the Kitchen, zork1/1actions.zil:252-253).
    /// </summary>
    [TestFixture]
    public class LeavingTheKitchenThroughTheWindow : KitchenWindowTests
    {
        [TestCaseSource(typeof(KitchenWindowTests), nameof(LeaveThroughTheWindowShapes))]
        public async Task WindowOpen_EndsUpBehindTheHouse(string input, string aiResponse)
        {
            var target = GetTargetParsedAs(aiResponse);
            target.Context.CurrentLocation = Repository.GetLocation<Kitchen>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            var response = await target.GetResponse(input);

            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>(response);
        }

        [TestCaseSource(typeof(KitchenWindowTests), nameof(LeaveThroughTheWindowShapes))]
        public async Task WindowClosed_StaysInTheKitchen_AndSaysTheWindowIsClosed(string input, string aiResponse)
        {
            var target = GetTargetParsedAs(aiResponse);
            target.Context.CurrentLocation = Repository.GetLocation<Kitchen>();

            var response = await target.GetResponse(input);

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>(response);
            response.Should().Contain("The kitchen window is closed.");
        }
    }

    /// <summary>
    ///     Inside the house, "the house" is where you already are. "Behind House" - the room outside the
    ///     Kitchen window - merely has the word in its name, so "go into the house" from the Kitchen used
    ///     to walk you back out of it. The original never moves you here: the white house isn't even in
    ///     scope in the Kitchen (zork1/1dungeon.zil:1441, its GLOBALs are the window, chimney and stairs).
    /// </summary>
    [TestFixture]
    public class InsideTheHouse : KitchenWindowTests
    {
        private static readonly object[] GoIntoTheHouseShapes =
        [
            new object[] { "go into the house", "<intent>goto</intent><verb>go</verb><noun>house</noun>" },
            new object[] { "go into the house", "<intent>goto</intent><verb>go</verb><noun>house</noun><direction>in</direction>" },
            new object[] { "enter the white house", "<intent>goto</intent><verb>enter</verb><noun>white house</noun>" },
            new object[] { "enter the house", "<intent>board</intent><verb>enter</verb><noun>house</noun>" },
            new object[] { "go to the house", "<intent>goto</intent><verb>go</verb><noun>the house</noun>" }
        ];

        [TestCaseSource(nameof(GoIntoTheHouseShapes))]
        public async Task FromTheKitchen_StaysPut_AndSaysYouAreAlreadyInside(string input, string aiResponse)
        {
            var target = GetTargetParsedAs(aiResponse);
            target.Context.CurrentLocation = Repository.GetLocation<Kitchen>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            var response = await target.GetResponse(input);

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>(response);
            response.Should().MatchRegex("You're already in the (white )?house\\.");
        }

        [Test]
        public async Task FromTheLivingRoom_StaysPut_AndSaysYouAreAlreadyInside()
        {
            var target = GetTargetParsedAs("<intent>goto</intent><verb>go</verb><noun>house</noun>");
            target.Context.CurrentLocation = Repository.GetLocation<LivingRoom>();

            var response = await target.GetResponse("go into the house");

            target.Context.CurrentLocation.Should().BeOfType<LivingRoom>(response);
            response.Should().Contain("You're already in the house.");
        }

        [Test]
        public async Task FromTheAttic_StaysPut_AndSaysYouAreAlreadyInside()
        {
            var target = GetTargetParsedAs("<intent>goto</intent><verb>go</verb><noun>house</noun>");
            target.Context.CurrentLocation = Repository.GetLocation<Attic>();

            var response = await target.GetResponse("go into the house");

            target.Context.CurrentLocation.Should().BeOfType<Attic>(response);
            response.Should().Contain("You're already in the house.");
        }

        [Test]
        public async Task LeavingTheHouse_FromTheKitchen_StillGoesOutThroughTheWindow()
        {
            // Only "the house" as a destination means "here"; going OUT of it still uses the window.
            var target = GetTargetParsedAs(
                "<intent>move</intent><verb>leave</verb><noun>house</noun><direction>out</direction>");
            target.Context.CurrentLocation = Repository.GetLocation<Kitchen>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            var response = await target.GetResponse("leave the house");

            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>(response);
        }

        [Test]
        public async Task GoToTheKitchen_FromTheLivingRoom_StillWalksThere()
        {
            // Rooms inside the house still answer to their own names.
            var target = GetTargetParsedAs("<intent>goto</intent><verb>go</verb><noun>kitchen</noun>");
            target.Context.CurrentLocation = Repository.GetLocation<LivingRoom>();

            await target.GetResponse("go to the kitchen");

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>();
        }
    }

    [TestFixture]
    public class NormalWindowInteractions : EngineTestsBase
    {
        [Test]
        public async Task ExamineWindow_Closed()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();

            var response = await target.GetResponse("examine window");

            response.Should().Contain("The window is slightly ajar, but not enough to allow entry");
            response.Should().NotContain("permit entry");
        }

        [Test]
        public async Task ExamineWindow_Open()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            var response = await target.GetResponse("examine window");

            response.Should().Contain("The kitchen window is open");
        }

        [Test]
        public async Task OpenWindow_FirstTime()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();

            var response = await target.GetResponse("open window");

            response.Should().Contain("With great effort, you open the window far enough to allow entry.");
            Repository.GetItem<KitchenWindow>().IsOpen.Should().BeTrue();
        }

        [Test]
        public async Task CloseWindow()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            var response = await target.GetResponse("close window");

            response.Should().Contain("The window closes (more easily than it opened).");
            Repository.GetItem<KitchenWindow>().IsOpen.Should().BeFalse();
        }
    }

    [TestFixture]
    public class EdgeCases : EngineTestsBase
    {
        [Test]
        public async Task GoIn_ActuallyEnters_WhenWindowOpen()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            var response = await target.GetResponse("go in");

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>();
        }

        [Test]
        public async Task GoWest_ActuallyEnters_WhenWindowOpen()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            var response = await target.GetResponse("west");

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>();
        }

        [Test]
        public async Task GoIn_Blocked_WhenWindowClosed()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();

            var response = await target.GetResponse("go in");

            response.Should().Contain("The kitchen window is closed.");
            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>();
        }

        /// <summary>
        /// issue #345: in production the AI parser classifies "take window" as a TakeIntent, routed to
        /// TakeOrDropInteractionProcessor.Process(TakeIntent, ...) -> TakeIt. The window is scenery (not
        /// ICanBeTakenAndDropped), so this must not mutate the structured inventory even though the
        /// player-facing response is a no-op ("no effect on the game").
        /// </summary>
        [Test]
        public async Task TakeWindow_ViaTakeIntent_DoesNotAddWindowToInventory()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();

            var processor = new TakeOrDropInteractionProcessor(TakeAndDropParser.Object);
            var (result, _) = await processor.Process(
                new TakeIntent { OriginalInput = "take window", Noun = "window" }, target.Context, Client.Object);

            result.Should().BeOfType<PositiveInteractionResult>();
            target.Context.Items.Should().NotContain(Repository.GetItem<KitchenWindow>());
        }
    }

    /// <summary>
    /// issue #262: "enter window" / "board window" name a real door (the kitchen window), not an
    /// ISubLocation. The window is declared as the GatingItem of Behind House's passage to the
    /// Kitchen, so they resolve the noun to it and walk its direction — the window's open-check and
    /// "closed" failure message apply — instead of a generic refusal the narrator turns into a mock.
    /// </summary>
    [TestFixture]
    public class EnterWindowDefersToMovement : EngineTestsBase
    {
        [Test]
        public async Task EnterWindow_ActuallyEnters_WhenWindowOpen()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            await target.GetResponse("enter window");

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>();
        }

        [Test]
        public async Task BoardWindow_ActuallyEnters_WhenWindowOpen()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            await target.GetResponse("board window");

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>();
        }

        [Test]
        public async Task EnterWindow_Blocked_WhenWindowClosed()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();

            var response = await target.GetResponse("enter window");

            response.Should().Contain("The kitchen window is closed.");
            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>();
        }

        [Test]
        public async Task BoardWindow_Blocked_WhenWindowClosed()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();

            var response = await target.GetResponse("board window");

            response.Should().Contain("The kitchen window is closed.");
            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>();
        }

        /// <summary>
        /// issue #344: bare "through window" (no leading verb) was intercepted by BehindHouse's raw
        /// input check and given only advisory text ("...just say so"), never actually moving the
        /// player, even though the window was open. It must move like "in"/"west" do.
        /// </summary>
        [Test]
        public async Task ThroughWindow_ActuallyEnters_WhenWindowOpen()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            await target.GetResponse("through window");

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>();
        }

        [Test]
        public async Task ThroughWindow_Blocked_WhenWindowClosed()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();

            var response = await target.GetResponse("through window");

            response.Should().Contain("The kitchen window is closed.");
            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>();
        }

        [Test]
        public async Task GoThroughWindow_ActuallyEnters_WhenWindowOpen()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            await target.GetResponse("go through window");

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>();
        }

        [Test]
        public async Task GoThroughWindow_Blocked_WhenWindowClosed()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();

            var response = await target.GetResponse("go through window");

            response.Should().Contain("The kitchen window is closed.");
            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>();
        }

        [Test]
        public async Task ExitWindow_FromKitchen_GoesToBehindHouse_WhenWindowOpen()
        {
            // Symmetric to "enter window": from the Kitchen side, "exit window" means "go out through
            // it" -> Move(Out). The Kitchen map already exposes the window passage as Direction.Out.
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<Kitchen>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            await target.GetResponse("exit window");

            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>();
        }

        [Test]
        public async Task ExitWindow_FromKitchen_Blocked_WhenWindowClosed()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<Kitchen>();

            var response = await target.GetResponse("exit window");

            response.Should().Contain("The kitchen window is closed.");
            target.Context.CurrentLocation.Should().BeOfType<Kitchen>();
        }

        /// <summary>
        /// issue #344: the same object-based ambiguity that broke entry from Behind House applies
        /// symmetrically to the outward trip from the Kitchen, so "board window" and "through window"
        /// must also walk back out when said from inside.
        /// </summary>
        [Test]
        public async Task BoardWindow_FromKitchen_GoesToBehindHouse_WhenWindowOpen()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<Kitchen>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            await target.GetResponse("board window");

            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>();
        }

        [Test]
        public async Task ThroughWindow_FromKitchen_GoesToBehindHouse_WhenWindowOpen()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<Kitchen>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            await target.GetResponse("through window");

            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>();
        }

        [Test]
        public async Task GoThroughWindow_FromKitchen_GoesToBehindHouse_WhenWindowOpen()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<Kitchen>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            await target.GetResponse("go through window");

            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>();
        }

        [TestCase("enter the house")]
        [TestCase("go into the house")]
        [TestCase("walk into the house")]
        public async Task EnterTheHouse_ActuallyEnters_WhenWindowOpen(string command)
        {
            // "enter the house" / "go into the house" from Behind House go IN through the (open) window like
            // "in"/"west" do. These never reach the AI: the production deterministic parser answers them
            // itself (a board of "house", or a goto "house"), and destination navigation then resolves
            // "house" here to the Kitchen through the window (#602). The AI-parser shapes for the same
            // phrasings are covered by EnteringTheHouseFromBehindHouse above.
            var target = GetTarget(new DeterministicFirstTestParser(new ZorkOneGlobalCommandFactory()));
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            await target.GetResponse(command);

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>();
        }

        [TestCase("enter the house")]
        [TestCase("go into the house")]
        public async Task EnterTheHouse_Blocked_WhenWindowClosed(string command)
        {
            var target = GetTarget(new DeterministicFirstTestParser(new ZorkOneGlobalCommandFactory()));
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();

            var response = await target.GetResponse(command);

            response.Should().Contain("The kitchen window is closed.");
            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>();
        }

        [Test]
        public async Task EnterCarriedSack_DoesNotTeleportThroughTheWindow_EvenWhenOpen()
        {
            // issue #262 review follow-up: GetItemInScope also searches inventory, so "enter sack"
            // while carrying the (openable) brown sack used to resolve the sack and hijack the window's
            // exit. Under the GatingItem model the sack is nobody's gating item, so DirectionGatedBy
            // finds no exit for it and the player can't teleport through the window with a sack.
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
            Repository.GetItem<KitchenWindow>().IsOpen = true; // the dangerous case
            target.Context.Take(Repository.GetItem<BrownSack>());

            var response = await target.GetResponse("enter sack");

            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>();
            response.Should().Contain("You can't enter that.");
        }
    }
}
