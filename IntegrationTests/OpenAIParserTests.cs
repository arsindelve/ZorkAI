using GameEngine;
using Model.Intent;
using Model.Interface;
using Model.Location;
using Moq;
using OpenAI;
using Planetfall.Location.Kalamontee;
using ZorkAI.OpenAI;
using ZorkOne.Item;
using ZorkOne.Location;
using ZorkOne.Location.CoalMineLocation;
using Kitchen = ZorkOne.Location.Kitchen;

namespace IntegrationTests;

[TestFixture]
[Explicit]
[Parallelizable(ParallelScope.Children)]
public class OpenAIParserTests
{
    [SetUp]
    public void Setup()
    {
        var homePath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var resolvedPath = Path.Combine(homePath, "RiderProjects/ZorkAI/.env");
        Console.WriteLine($"Resolved path: {resolvedPath}");
        if (!File.Exists(resolvedPath))
        {
            Console.WriteLine($"File does not exist at path: {resolvedPath}");
        }
        else
        {
            Console.WriteLine($"File exists at path: {resolvedPath}");
            // NoClobber: the assembly-wide IntegrationTestSetup has already loaded the current keys;
            // a stale key in a repo-root .env must not overwrite them.
            Env.NoClobber().Load(resolvedPath);
        }
    }

    private readonly object _lockObject = new();

    // A reply to the game is not a command. Read as one, a bare "no" became "go north-west" at North of House.
    [TestCase(typeof(NorthOfHouse), "no")]
    [TestCase(typeof(NorthOfHouse), "No.")]
    [TestCase(typeof(NorthOfHouse), "nope")]
    [TestCase(typeof(NorthOfHouse), "yes")]
    [TestCase(typeof(WestOfHouse), "no")]
    [TestCase(typeof(LivingRoom), "no")]
    [TestCase(typeof(Kitchen), "no")]
    [TestCase(typeof(Kitchen), "ok")]
    [TestCase(typeof(Cellar), "no thanks")]
    [TestCase(typeof(EastOfChasm), "no")]
    [TestCase(typeof(EastOfChasm), "sure")]
    public async Task Should_NotReadAReplyAsACommand(Type location, string sentence)
    {
        string description;
        lock (_lockObject)
        {
            Repository.Reset();
            description = ((ILocation)Activator.CreateInstance(location)!).GetDescription(Mock.Of<IContext>());
        }

        var intent = await new OpenAIParser(null).AskTheAIParser(sentence, description, string.Empty);
        Console.WriteLine(intent.Message);

        intent.Should().BeOfType<NullIntent>();
    }

    [Test]
    public async Task SipTheWater()
    {
        string locationObjectDescription;
        var sentence = "sip the water";

        lock (_lockObject)
        {
            Repository.Reset();
            Repository.GetItem<KitchenWindow>().IsOpen = true;
            var locationObject = (ILocation)Activator.CreateInstance(typeof(WestOfHouse))!;
            locationObjectDescription = locationObject.GetDescription(Mock.Of<IContext>());
        }

        var target = new OpenAIParser(null);
        var intent = await target.AskTheAIParser(sentence, locationObjectDescription, string.Empty);
        Console.WriteLine(intent.Message);

        if (intent.Message is null)
            throw new Exception("Intent message is null");

        var containsString1 = intent.Message.Contains("<verb>sip");
        var containsString2 = intent.Message.Contains("<verb>drink");

        (containsString1 || containsString2).Should().BeTrue();
    }


    [Test]

    // Wear, put on
    [TestCase(typeof(WestOfHouse), "put on the hat",
        new[] { "<intent>act</intent>", "<verb>don</verb>", "<noun>hat</noun>" })]
    [TestCase(typeof(WestOfHouse), "wear the hat",
        new[] { "<intent>act</intent>", "<verb>don</verb>", "<noun>hat</noun>" })]
    [TestCase(typeof(WestOfHouse), "don the hat",
        new[] { "<intent>act</intent>", "<verb>don</verb>", "<noun>hat</noun>" })]
    [TestCase(typeof(WestOfHouse), "dress in the hat",
        new[] { "<intent>act</intent>", "<verb>don</verb>", "<noun>hat</noun>" })]

    // Remove, take off
    [TestCase(typeof(WestOfHouse), "take off the hat",
        new[] { "<intent>act</intent>", "<verb>doff</verb>", "<noun>hat</noun>" })]
    [TestCase(typeof(WestOfHouse), "remove the hat",
        new[] { "<intent>act</intent>", "<verb>doff</verb>", "<noun>hat</noun>" })]
    [TestCase(typeof(WestOfHouse), "doff the hat",
        new[] { "<intent>act</intent>", "<verb>doff</verb>", "<noun>hat</noun>" })]

    // Turn on 
    [TestCase(typeof(WestOfHouse), "light the lamp",
        new[] { "<intent>act</intent>", "<verb>activate</verb>", "<noun>lamp</noun>" })]
    [TestCase(typeof(WestOfHouse), "turn on lamp",
        new[] { "<intent>act</intent>", "<verb>activate</verb>", "<noun>lamp</noun>" })]
    [TestCase(typeof(WestOfHouse), "turn lamp on ",
        new[] { "<intent>act</intent>", "<verb>activate</verb>", "<noun>lamp</noun>" })]
    [TestCase(typeof(WestOfHouse), "turn on the lamp",
        new[] { "<intent>act</intent>", "<verb>activate</verb>", "<noun>lamp</noun>" })]
    [TestCase(typeof(WestOfHouse), "turn the lamp on ",
        new[] { "<intent>act</intent>", "<verb>activate</verb>", "<noun>lamp</noun>" })]

    // Turn off
    [TestCase(typeof(WestOfHouse), "extinguish the lamp",
        new[] { "<intent>act</intent>", "<verb>deactivate</verb>", "<noun>lamp</noun>" })]
    [TestCase(typeof(WestOfHouse), "turn off lamp",
        new[] { "<intent>act</intent>", "<verb>deactivate</verb>", "<noun>lamp</noun>" })]
    [TestCase(typeof(WestOfHouse), "turn lamp off ",
        new[] { "<intent>act</intent>", "<verb>deactivate</verb>", "<noun>lamp</noun>" })]
    [TestCase(typeof(WestOfHouse), "turn off the lamp",
        new[] { "<intent>act</intent>", "<verb>deactivate</verb>", "<noun>lamp</noun>" })]
    [TestCase(typeof(WestOfHouse), "turn the lamp off ",
        new[] { "<intent>act</intent>", "<verb>deactivate</verb>", "<noun>lamp</noun>" })]

    // Direction
    [TestCase(typeof(WestOfHouse), "walk north", new[] { "<intent>move</intent>", "<direction>north</direction>" })]
    [TestCase(typeof(WestOfHouse), "let's head north",
        new[] { "<intent>move</intent>", "<direction>north</direction>" })]
    [TestCase(typeof(WestOfHouse), "i am going to go north",
        new[] { "<intent>move</intent>", "<direction>north</direction>" })]
    [TestCase(typeof(WestOfHouse), "let's saunter north",
        new[] { "<intent>move</intent>", "<direction>north</direction>" })]
    [TestCase(typeof(WestOfHouse), "crawl northly", new[] { "<intent>move</intent>", "<direction>north</direction>" })]
    [TestCase(typeof(Cellar), "follow the crawlway", new[] { "<intent>move</intent>", "<direction>south</direction>" })]
    [TestCase(typeof(Cellar), "follow the passageway",
        new[] { "<intent>move</intent>", "<direction>north</direction>" })]
    [TestCase(typeof(Kitchen), "climb the staircase", new[] { "<intent>move</intent>", "<direction>up</direction>" })]
    [TestCase(typeof(Kitchen), "go up the staircase", new[] { "<intent>move</intent>", "<direction>up</direction>" })]
    [TestCase(typeof(Kitchen), "ascend the staircase", new[] { "<intent>move</intent>", "<direction>up</direction>" })]
    [TestCase(typeof(Kitchen), "climb the stairs", new[] { "<intent>move</intent>", "<direction>up</direction>" })]
    [TestCase(typeof(Kitchen), "climb down", new[] { "<intent>move</intent>", "<direction>down</direction>" })]
    [TestCase(typeof(Attic), "descend down", new[] { "<intent>move</intent>", "<direction>down</direction>" })]
    [TestCase(typeof(Attic), "descend the stairs", new[] { "<intent>move</intent>", "<direction>down</direction>" })]
    [TestCase(typeof(Attic), "let's descend the staircase",
        new[] { "<intent>move</intent>", "<direction>down</direction>" })]
    [TestCase(typeof(EastOfChasm), "follow the path", new[] { "<intent>move</intent>", "<direction>east</direction>" })]
    [TestCase(typeof(EastOfChasm), "follow the narrow passage",
        new[] { "<intent>move</intent>", "<direction>north</direction>" })]
    [TestCase(typeof(EastOfChasm), "choose the narrow passage",
        new[] { "<intent>move</intent>", "<direction>north</direction>" })]
    [TestCase(typeof(EastOfChasm), "continue down the path",
        new[] { "<intent>move</intent>", "<direction>east</direction>" })]
    // A named place is a "goto", which finds the way in (the window, when it is open).
    [TestCase(typeof(BehindHouse), "enter the house", new[] { "<intent>goto</intent>", "<noun>house</noun>" })]
    [TestCase(typeof(BehindHouse), "enter the house through the window",
        new[] { "<intent>goto</intent>", "<noun>house</noun>" })]
    [TestCase(typeof(BehindHouse), "go through the window",
        new[] { "<intent>goto</intent>", "<noun>window</noun>" })]
    [TestCase(typeof(BehindHouse), "use the window to go into the house", new[] { "<intent>goto</intent>" })]
    [TestCase(typeof(BehindHouse), "go into the house", new[] { "<intent>goto</intent>", "<noun>house</noun>" })]

    // Single noun
    [TestCase(typeof(WestOfHouse), "drop the card",
        new[] { "<verb>drop</verb>", "<noun>card</noun>", "<intent>drop</intent>" })]
    [TestCase(typeof(WestOfHouse), "drop the access card",
        new[] { "<verb>drop</verb>", "<noun>access card</noun>", "<intent>drop</intent>" })]
    [TestCase(typeof(WestOfHouse), "drop access card",
        new[] { "<verb>drop</verb>", "<noun>access card</noun>", "<intent>drop</intent>" })]
    [TestCase(typeof(WestOfHouse), "drop upper elevator access card",
        new[] { "<verb>drop</verb>", "<noun>upper elevator access card</noun>", "<intent>drop</intent>" })]
    [TestCase(typeof(WestOfHouse), "hey, what do you say we open the mailbox",
        new[] { "<verb>open</verb>", "<noun>mailbox</noun>", "<intent>act</intent>" })]
    [TestCase(typeof(WestOfHouse), "next let's try opening the mailbox",
        new[] { "<verb>open</verb>", "<noun>mailbox</noun>", "<intent>act</intent>" })]
    [TestCase(typeof(WestOfHouse), "open the mailbox",
        new[] { "<verb>open</verb>", "<noun>mailbox</noun>", "<intent>act</intent>" })]
    [TestCase(typeof(WestOfHouse), "grab the bottle",
        new[] { "<intent>take</intent>" })]
    [TestCase(typeof(WestOfHouse), "please kick the mailbox",
        new[] { "<verb>kick</verb>", "<noun>mailbox</noun>", "<intent>act</intent>" })]
    [TestCase(typeof(WestOfHouse), "I want to hug the mailbox",
        new[] { "<verb>hug</verb>", "<noun>mailbox</noun>", "<intent>act</intent>" })]
    [TestCase(typeof(WestOfHouse), "take mailbox",
        new[] { "<verb>take</verb>", "<noun>mailbox</noun>", "<intent>take</intent>" })]
    [TestCase(typeof(WestOfHouse), "the mailbox, eat it",
        new[] { "<verb>eat</verb>", "<noun>mailbox</noun>", "<intent>act</intent>" })]
    [TestCase(typeof(WestOfHouse), "the mailbox, please smoke it",
        new[] { "<verb>smoke</verb>", "<noun>mailbox</noun>", "<intent>act</intent>" })]
    [TestCase(typeof(WestOfHouse), "let's steal the mailbox",
        new[] { "<intent>act</intent>" })]
    [TestCase(typeof(WestOfHouse), "it would be great if I can please lick the mailbox",
        new[] { "<verb>lick</verb>", "<noun>mailbox</noun>", "<intent>act</intent>" })]
    [TestCase(typeof(WestOfHouse), "light lantern",
        new[] { "<verb>activate</verb>", "<noun>lantern</noun>", "<intent>act</intent>" })]
    [TestCase(typeof(MachineRoom), "examine machine",
        new[] { "<verb>examine</verb>", "<noun>machine</noun>", "<intent>act</intent>" })]
    [TestCase(typeof(DamBase), "take plastic",
        new[] { "<verb>take</verb>", "<noun>plastic</noun>", "<intent>take</intent>" })]
    [TestCase(typeof(DamBase), "take pile",
        new[] { "<verb>take</verb>", "<noun>pile</noun>", "<intent>take</intent>" })]

    // Multi noun
    [TestCase(typeof(DomeRoom), "tie the rope to the railing",
        new[]
        {
            "<verb>tie</verb>", "<noun>rope</noun>", "<noun>railing</noun>", "<intent>act</intent>",
            "<preposition>to</preposition>"
        })]
    [TestCase(typeof(DomeRoom), "inflate the pile of plastic with the air pump",
        new[]
        {
            "<verb>inflate</verb>", "<noun>pile of plastic</noun>", "<noun>air pump</noun>", "<intent>act</intent>",
            "<preposition>with</preposition>"
        })]
    [TestCase(typeof(Dam), "Use the wrench to turn the bolt.",
        new[]
        {
            "<verb>turn</verb>", "<noun>bolt</noun>", "<noun>wrench</noun>", "<intent>act</intent>",
            "<preposition>to</preposition>"
        })]
    [TestCase(typeof(Dam), "With the wrench, turn the bolt",
        new[]
        {
            "<verb>turn</verb>", "<noun>bolt</noun>", "<noun>wrench</noun>", "<intent>act</intent>"
        })]
    [TestCase(typeof(Dam), "Turn the bolt using the wrench.",
        new[]
        {
            "<verb>turn</verb>", "<noun>bolt</noun>", "<noun>wrench</noun>", "<intent>act</intent>",
            "<preposition>using</preposition>"
        })]
    [TestCase(typeof(TrollRoom), "kill the troll with the sword",
        new[]
        {
            "<verb>kill</verb>", "<noun>troll</noun>", "<noun>sword</noun>", "<intent>act</intent>",
            "<preposition>with</preposition>"
        })]
    [TestCase(typeof(TrollRoom), "kill troll with sword",
        new[]
        {
            "<verb>kill</verb>", "<noun>troll</noun>", "<noun>sword</noun>", "<intent>act</intent>",
            "<preposition>with</preposition>"
        })]
    [TestCase(typeof(Dam), "let's turn the bolt with the wrench",
        new[]
        {
            "<verb>turn</verb>", "<noun>bolt</noun>", "<noun>wrench</noun>", "<intent>act</intent>",
            "<preposition>with</preposition>"
        })]
    [TestCase(typeof(LivingRoom), "I want to put the sword in the trophy case",
        new[]
        {
            "<verb>put</verb>", "<noun>trophy case</noun>", "<noun>sword</noun>", "<intent>act</intent>",
            "<preposition>in</preposition>"
        })]

    // Sub-locations
    [TestCase(typeof(DamBase), "get in the boat",
        new[]
        {
            "<intent>board</intent>", "<noun>boat</noun>"
        })]
    [TestCase(typeof(DamBase), "let's go for a ride in the magic boat",
        new[]
        {
            "<intent>board</intent>", "<noun>magic boat</noun>"
        })]
    [TestCase(typeof(DamBase), "get inside the boat",
        new[]
        {
            "<intent>board</intent>", "<noun>boat</noun>"
        })]
    [TestCase(typeof(DamBase), "enter the boat",
        new[]
        {
            "<intent>board</intent>", "<noun>boat</noun>"
        })]
    [TestCase(typeof(DamBase), "board the magic boat",
        new[]
        {
            "<intent>board</intent>", "<noun>magic boat</noun>"
        })]
    [TestCase(typeof(DamBase), "sit in the boat",
        new[]
        {
            "<intent>board</intent>", "<noun>boat</noun>"
        })]
    [TestCase(typeof(DamBase), "leave the boat",
        new[]
        {
            "<intent>disembark</intent>", "<noun>boat</noun>"
        })]
    [TestCase(typeof(DamBase), "get out of the boat",
        new[]
        {
            "<intent>disembark</intent>", "<noun>boat</noun>"
        })]
    [TestCase(typeof(DamBase), "exit the boat",
        new[]
        {
            "<intent>disembark</intent>", "<noun>boat</noun>"
        })]
    [TestCase(typeof(DamBase), "stand up and get out of the magic boat",
        new[]
        {
            "<intent>disembark</intent>", "<noun>magic boat</noun>"
        })]
    // A legitimate named-room goto must stay a goto (issue #268).
    [TestCase(typeof(BehindHouse), "go to the kitchen", new[] { "<intent>goto</intent>", "<noun>kitchen</noun>" })]
    [TestCase(typeof(LivingRoom), "head to the kitchen", new[] { "<intent>goto</intent>", "<noun>kitchen</noun>" })]
    [TestCase(typeof(Kitchen), "walk into the living room", new[] { "<intent>goto</intent>", "<noun>living room</noun>" })]
    [TestCase(typeof(DamBase), "set dial to 4775",
        new[]
        {
            "<intent>act</intent>", "<noun>dial</noun>", "<noun>4775</noun>", "<verb>set</verb>"
        })]
    [TestCase(typeof(DamBase), "turn dial to -1",
        new[]
        {
            "<intent>act</intent>", "<noun>dial</noun>", "<noun>-1</noun>", "<verb>turn</verb>"
        })]
    public async Task OpenAIParserTestCases(Type location, string sentence, string[] asserts)
    {
        string locationObjectDescription;

        lock (_lockObject)
        {
            Repository.Reset();
            Repository.GetItem<KitchenWindow>().IsOpen = true;
            Repository.GetItem<PileOfPlastic>().IsInflated = true;
            var locationObject = (ILocation)Activator.CreateInstance(location)!;
            locationObjectDescription = locationObject.GetDescription(Mock.Of<IContext>());
        }

        var target = new OpenAIParser(null);
        var intent = await target.AskTheAIParser(sentence, locationObjectDescription, string.Empty);
        var response = intent.Message;
        Console.WriteLine(response);

        foreach (var assert in asserts) response.Should().Contain(assert);
    }

    [Test]
    [TestCase("upper elevator access card")]
    [TestCase("lower elevator access card")]
    [TestCase("upper card")]
    [TestCase("lower card")]
    [TestCase("upper elevator card")]
    [TestCase("lower elevator card")]
    [TestCase("shuttle access card")]
    [TestCase("shuttle card")]
    [TestCase("kitchen card")]
    [TestCase("kitchen access card")]
    public async Task CardsInSlots(string card)
    {
        string locationObjectDescription;
        var sentence = $"slide the {card} through the slot";

        lock (_lockObject)
        {
            Repository.Reset();
            Repository.GetItem<KitchenWindow>().IsOpen = true;
            var locationObject = (ILocation)Activator.CreateInstance(typeof(WestOfHouse))!;
            locationObjectDescription = locationObject.GetDescription(Mock.Of<IContext>());
        }

        var target = new OpenAIParser(null);
        var intent = await target.AskTheAIParser(sentence, locationObjectDescription, string.Empty);
        var response = intent.Message;
        Console.WriteLine(response);

        response.Should().Contain("<verb>slide</verb>");
        response.Should().Contain($"<noun>{card}");
    }

    [Test]
    [TestCase("up")]
    [TestCase("down")]
    public async Task PressTheUpAndDownButton(string direction)
    {
        string locationObjectDescription;
        var sentence = $"press the {direction} button";

        lock (_lockObject)
        {
            Repository.Reset();
            Repository.GetItem<KitchenWindow>().IsOpen = true;
            var locationObject = (ILocation)Activator.CreateInstance(typeof(WestOfHouse))!;
            locationObjectDescription = locationObject.GetDescription(Mock.Of<IContext>());
        }

        var target = new OpenAIParser(null);
        var intent = await target.AskTheAIParser(sentence, locationObjectDescription, string.Empty);
        var response = intent.Message;
        Console.WriteLine(response);

        response.Should().Contain("<verb>press</verb>");
        response.Should().Contain($"<noun>{direction} button");
    }

    [Test]
    [TestCase("up")]
    [TestCase("down")]
    public async Task PressTheUpAndDownButton_V2(string direction)
    {
        string locationObjectDescription;
        var sentence = $"press {direction}";

        lock (_lockObject)
        {
            Repository.Reset();
            Repository.GetItem<KitchenWindow>().IsOpen = true;
            var locationObject = (ILocation)Activator.CreateInstance(typeof(UpperElevator))!;
            locationObjectDescription = locationObject.GetDescription(Mock.Of<IContext>());
        }

        var target = new OpenAIParser(null);
        var intent = await target.AskTheAIParser(sentence, locationObjectDescription, string.Empty);
        var response = intent.Message;
        Console.WriteLine(response);

        response.Should().Contain("<verb>press</verb>");
        response.Should().Contain($"<noun>{direction}");
    }

    [Test]
    [TestCase("yellow")]
    [TestCase("red")]
    [TestCase("green")]
    [TestCase("blue")]
    [TestCase("purple")]
    [TestCase("orange")]
    [TestCase("pink")]
    public async Task PressTheColoredButton(string color)
    {
        string locationObjectDescription;
        var sentence = $"press the {color} button";

        lock (_lockObject)
        {
            Repository.Reset();
            Repository.GetItem<KitchenWindow>().IsOpen = true;
            var locationObject = (ILocation)Activator.CreateInstance(typeof(WestOfHouse))!;
            locationObjectDescription = locationObject.GetDescription(Mock.Of<IContext>());
        }

        var target = new OpenAIParser(null);
        var intent = await target.AskTheAIParser(sentence, locationObjectDescription, string.Empty);
        var response = intent.Message;
        Console.WriteLine(response);

        response.Should().Contain("<verb>press</verb>");
        response.Should().Contain($"<noun>{color} button");
    }

    [Test]
    [TestCase("1")]
    [TestCase("2")]
    [TestCase("three")]
    [TestCase("four")]
    [TestCase("7")]
    [TestCase("8")]
    [TestCase("9")]
    public async Task TypeNumbers(string number)
    {
        var sentence = $"type {number}";

        var locationObject = (ILocation)Activator.CreateInstance(typeof(WestOfHouse))!;
        var locationObjectDescription = locationObject.GetDescription(Mock.Of<IContext>());

        var target = new OpenAIParser(null);
        var intent = await target.AskTheAIParser(sentence, locationObjectDescription, string.Empty);
        var response = intent.Message;
        Console.WriteLine(response);

        response.Should().Contain("<verb>type</verb>");
        response.Should().Contain($"<noun>{number}");
    }

    [Test]
    [TestCase("type", "type")]
    [TestCase("key in", "key")]
    [TestCase("key", "key")]
    [TestCase("punch in", "punch")]
    public async Task TypeSynonyms(string verb, string expected)
    {
        var sentence = $"{verb} 12";

        var locationObject = (ILocation)Activator.CreateInstance(typeof(WestOfHouse))!;
        var locationObjectDescription = locationObject.GetDescription(Mock.Of<IContext>());

        var target = new OpenAIParser(null);
        var intent = await target.AskTheAIParser(sentence, locationObjectDescription, string.Empty);
        var response = intent.Message;
        Console.WriteLine(response);

        response.Should().Contain($"<verb>{expected}</verb>");
        response.Should().Contain("<noun>12");
    }
    
    [Test]
    [TestCase("what is in my inventory")]
    [TestCase("what am I carrying?")]
    [TestCase("tell me everything I have on me")]
    [TestCase("inventory")]
    [TestCase("tell me all the items I am carrying")]
    public async Task Inventory(string input)
    {
        var locationObject = (ILocation)Activator.CreateInstance(typeof(WestOfHouse))!;
        var locationObjectDescription = locationObject.GetDescription(Mock.Of<IContext>());

        var target = new OpenAIParser(null);
        var intent = await target.AskTheAIParser(input, locationObjectDescription, string.Empty);

        intent.Should().BeOfType<InventoryIntent>();
    }
    
    [Test]
    [TestCase("where am I")]
    [TestCase("what is this place?")]
    [TestCase("look at my surroundings")]
    [TestCase("tell me about my location")]
    public async Task Look(string input)
    {
        var locationObject = (ILocation)Activator.CreateInstance(typeof(WestOfHouse))!;
        var locationObjectDescription = locationObject.GetDescription(Mock.Of<IContext>());

        var target = new OpenAIParser(null);
        var intent = await target.AskTheAIParser(input, locationObjectDescription, string.Empty);
        Console.WriteLine(intent.Message);

        intent.Should().BeOfType<LookIntent>();
    }
    
    [Test]
    [TestCase("look under the rug")]
    [TestCase("look under rug")]
    [TestCase("peek under rug")]
    
    public async Task LookUnderTheRug(string input)
    {
        string locationObjectDescription;
        lock (_lockObject)
        {
            Repository.Reset();
            Repository.GetItem<KitchenWindow>().IsOpen = true;
            var locationObject = (ILocation)Activator.CreateInstance(typeof(WestOfHouse))!;
            locationObjectDescription = locationObject.GetDescription(Mock.Of<IContext>());
        }

        var target = new OpenAIParser(null);
        var intent = await target.AskTheAIParser(input, locationObjectDescription, string.Empty);

        intent.Should().BeOfType<SimpleIntent>();
        var simpleIntent = intent as SimpleIntent;
        simpleIntent!.Noun.Should().Be("rug");
    }

    /// <summary>
    ///     Issue #538. The prepositional walkthrough commands ("set dial to 419", "slide card through
    ///     slot", "put bedistor in panel") intermittently reached no handler in production — roughly
    ///     20-40% of the time — because gpt-4o omits the &lt;preposition&gt; tag on some runs of the
    ///     SAME input, and the parser then substituted "with". The deterministic repair lives in
    ///     <c>ParsingHelper</c> and is proved by <c>ParsingHelperTests</c> and
    ///     <c>Planetfall.Tests.LiveParserShapeTests</c>; this test is the live counterpart, run against
    ///     the real model several times over so a future prompt or model change that reintroduces the
    ///     instability is visible here rather than in a player's session.
    /// </summary>
    [Test]
    [TestCase("set dial to 419", "set", "dial", "419", "to")]
    [TestCase("set laser to 1", "set", "laser", "1", "to")]
    [TestCase("slide teleportation card through slot", "slide", "card", "slot", "through")]
    public async Task MultiNounShapeIsStableAcrossRepeatedRuns(string input, string verb, string nounOne,
        string nounTwo, string preposition)
    {
        const int runs = 5;

        string locationObjectDescription;
        lock (_lockObject)
        {
            Repository.Reset();
            var locationObject = (ILocation)Activator.CreateInstance(typeof(RecArea))!;
            locationObjectDescription = locationObject.GetDescription(Mock.Of<IContext>());
        }

        var target = new OpenAIParser(null);

        for (var run = 1; run <= runs; run++)
        {
            var intent = await target.AskTheAIParser(input, locationObjectDescription, string.Empty);
            Console.WriteLine($"Run {run}: {intent.Message}");

            intent.Should().BeOfType<MultiNounIntent>($"run {run} of '{input}' must produce a two-noun intent");
            var multiNoun = (MultiNounIntent)intent;

            multiNoun.Verb.Should().Be(verb, $"run {run}");
            multiNoun.NounOne.Should().Contain(nounOne, $"run {run}");
            multiNoun.NounTwo.Should().Be(nounTwo, $"run {run}");
            multiNoun.Preposition.Should().Be(preposition, $"run {run}");
        }
    }

    /// <summary>
    ///     Issue #538. "press 3" was the only single-noun phrasing that reached no handler, because a
    ///     bare numeral is not the noun phrase rule 3 asks for and the model sometimes leaves it
    ///     untagged. The deterministic repair (recovering the noun from the player's own input) is
    ///     proved by <c>ParsingHelperTests</c> and
    ///     <c>Planetfall.Tests.LiveParserShapeTests</c>; this is the live counterpart. The teleport
    ///     booth's description is passed literally rather than built from the location, which is
    ///     internal to the Planetfall assembly.
    /// </summary>
    [Test]
    [TestCase("press 3")]
    [TestCase("press 1")]
    public async Task DigitButtonShapeIsStableAcrossRepeatedRuns(string input)
    {
        const int runs = 5;
        const string boothDescription =
            "Booth 2. This is a tiny room with a large \"2\" painted on the wall. A panel contains a " +
            "slot about ten centimeters wide, a brown button labelled \"1\" and a tan button labelled \"3.\"";

        var target = new OpenAIParser(null);

        for (var run = 1; run <= runs; run++)
        {
            var intent = await target.AskTheAIParser(input, boothDescription, string.Empty);
            Console.WriteLine($"Run {run}: {intent.Message}");

            intent.Should().BeOfType<SimpleIntent>($"run {run} of '{input}' must produce a single-noun intent");
            ((SimpleIntent)intent).Noun.Should().NotBeNullOrWhiteSpace($"run {run}");
        }
    }
}