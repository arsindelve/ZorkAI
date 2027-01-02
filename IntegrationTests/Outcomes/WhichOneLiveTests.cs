using GameEngine;
using Model.Interface;
using Model.Item;
using Planetfall.Item.Feinstein;
using Planetfall.Item.Kalamontee.Admin;
using Planetfall.Location.Kalamontee;
using ZorkOne.Item;
using ZorkOne.Location;

namespace IntegrationTests.Outcomes;

/// <summary>
///     What a player says after "Do you mean the nasty knife or the rusty knife?": an adjective, the full name, a
///     count, a new command, or a way of saying never mind. By what the player is left holding and where they stand.
///     The whole fixture runs again with Jev silent, when the reply is matched by its words alone.
/// </summary>
[TestFixture(false)]
[TestFixture(true)]
[Explicit("Calls the live OpenAI command parser and Jev")]
[Category("LiveOutcomes")]
[NonParallelizable]
public class WhichOneLiveTests(bool jevSilent)
{
    [TearDown]
    public void TearDown() => Repository.Reset();

    private static T Get<T>() where T : class, IItem, new() => Repository.GetItem<T>();

    private async Task<(IGameEngine Engine, IContext Context)> AskedWhichKnife()
    {
        var (engine, context) = LiveWorld.Start(Game.Zork, jevSilent);
        LiveWorld.StandIn(context, Game.Zork, typeof(WestOfHouse));
        LiveWorld.PutHere(context, Get<NastyKnife>(), Get<RustyKnife>());

        var question = await LiveGame.Play(engine, "take the knife");
        question.Should().Contain("Do you mean").And.Contain("nasty knife").And.Contain("rusty knife");
        return (engine, context);
    }

    [TestCase("nasty", nameof(NastyKnife))]
    [TestCase("the nasty one", nameof(NastyKnife))]
    [TestCase("the nasty knife", nameof(NastyKnife))]
    [TestCase("nasty knife", nameof(NastyKnife))]
    [TestCase("take the nasty knife", nameof(NastyKnife))]
    [TestCase("I mean the nasty one", nameof(NastyKnife))]
    [TestCase("the first one", nameof(NastyKnife))]
    [TestCase("the former", nameof(NastyKnife))]
    [TestCase("rusty", nameof(RustyKnife))]
    [TestCase("the rusty one", nameof(RustyKnife))]
    [TestCase("the rusty knife", nameof(RustyKnife))]
    [TestCase("the second one", nameof(RustyKnife))]
    [TestCase("the latter", nameof(RustyKnife))]
    [TestCase("the one with the rust on it", nameof(RustyKnife))]
    public async Task AnAnswer_TakesThatOne(string answer, string taken)
    {
        var (engine, context) = await AskedWhichKnife();

        var reply = await LiveGame.Play(engine, answer);

        LiveWorld.Held(context).Should().Equal([taken], reply);
        context.CurrentLocation.Should().BeOfType<WestOfHouse>();
    }

    [TestCase("both")]
    [TestCase("both of them")]
    [TestCase("take both knives")]
    public async Task Both_TakesBoth(string answer)
    {
        var (engine, context) = await AskedWhichKnife();

        var reply = await LiveGame.Play(engine, answer);

        LiveWorld.Held(context).Should().Equal([nameof(NastyKnife), nameof(RustyKnife)], reply);
    }

    [TestCase("never mind")]
    [TestCase("nevermind")]
    [TestCase("neither")]
    [TestCase("forget it")]
    [TestCase("no")]
    [TestCase("what?")]
    [TestCase("cancel")]
    [TestCase("examine the rusty knife")]
    [TestCase("look")]
    [TestCase("inventory")]
    [TestCase("open the mailbox")]
    public async Task NotAnAnswer_TakesNothing_AndStaysPut(string said)
    {
        var (engine, context) = await AskedWhichKnife();

        var reply = await LiveGame.Play(engine, said);

        LiveWorld.Held(context).Should().BeEmpty(reply);
        context.CurrentLocation.Should().BeOfType<WestOfHouse>(reply);
    }

    [TestCase("go north", typeof(NorthOfHouse))]
    [TestCase("north", typeof(NorthOfHouse))]
    [TestCase("n", typeof(NorthOfHouse))]
    [TestCase("walk south", typeof(SouthOfHouse))]
    public async Task AMove_IsANewCommand(string said, Type endsIn)
    {
        var (engine, context) = await AskedWhichKnife();

        var reply = await LiveGame.Play(engine, said);

        context.CurrentLocation.Should().BeOfType(endsIn, reply);
        LiveWorld.Held(context).Should().BeEmpty(reply);
    }

    [Test]
    public async Task TheQuestionIsForgotten_AfterANewCommand()
    {
        var (engine, context) = await AskedWhichKnife();

        await LiveGame.Play(engine, "look");
        var reply = await LiveGame.Play(engine, "nasty");

        LiveWorld.Held(context).Should().BeEmpty(reply);
    }

    [TestCase("kitchen", nameof(UpperElevatorAccessCard))]
    [TestCase("the kitchen one", nameof(UpperElevatorAccessCard))]
    [TestCase("the kitchen access card", nameof(UpperElevatorAccessCard))]
    [TestCase("upper", nameof(KitchenAccessCard))]
    [TestCase("the upper elevator card", nameof(KitchenAccessCard))]
    [TestCase("the one for the elevator", nameof(KitchenAccessCard))]
    public async Task DroppingOneOfTwoCards_TheAnswerDropsThatOne(string answer, string kept)
    {
        var (engine, context) = LiveWorld.Start(Game.Planetfall, jevSilent);
        LiveWorld.StandIn(context, Game.Planetfall, typeof(MessHall));
        foreach (var item in context.Items.ToList())
            context.RemoveItem(item);
        LiveWorld.Hold(context, Get<KitchenAccessCard>(), Get<UpperElevatorAccessCard>());

        var question = await LiveGame.Play(engine, "drop the access card");
        question.Should().Contain("Do you mean");

        var reply = await LiveGame.Play(engine, answer);

        LiveWorld.Held(context).Should().Equal([kept], reply);
    }
}
