using FluentAssertions;
using GameEngine;
using Model;
using Model.AIParsing;
using Moq;
using ZorkOne.GlobalCommand;
using ZorkOne.Item;
using ZorkOne.Location;
using ZorkOne.Location.RiverLocation;

namespace ZorkOne.Tests;

public class BoatTests : EngineTestsBase
{
    [Test]
    public async Task GetInTheBoat_SharpItem()
    {
        var target = GetTarget();
        Take<Sceptre>();
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;

        var response = await target.GetResponse("get in the boat");

        response.Should().Contain("Oops!");
        response.Should().Contain("hissing");
        target.Context.CurrentLocation.SubLocation.Should().BeNull();
        boat.IsPunctured.Should().BeTrue();
        boat.IsInflated.Should().BeFalse();
    }

    [Test]
    public async Task GetInTheBoat_Stiletto_Punctures()
    {
        // ZIL RBOAT-FUNCTION lists STILETTO among the sharp items that puncture the boat
        // on boarding (zork1/1actions.zil:2787-2799).
        var target = GetTarget();
        Take<Stiletto>();
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;

        var response = await target.GetResponse("get in the boat");

        response.Should().Contain("Oops!");
        response.Should().Contain("hissing");
        boat.IsPunctured.Should().BeTrue();
        boat.IsInflated.Should().BeFalse();
        target.Context.CurrentLocation.SubLocation.Should().BeNull();
    }

    [Test]
    public async Task GetInTheBoat_BloodyAxe_Punctures()
    {
        // ZIL RBOAT-FUNCTION lists AXE among the sharp items that puncture the boat
        // on boarding (zork1/1actions.zil:2787-2799).
        var target = GetTarget();
        Take<BloodyAxe>();
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;

        var response = await target.GetResponse("get in the boat");

        response.Should().Contain("Oops!");
        response.Should().Contain("hissing");
        boat.IsPunctured.Should().BeTrue();
        boat.IsInflated.Should().BeFalse();
        target.Context.CurrentLocation.SubLocation.Should().BeNull();
    }

    [Test]
    public async Task Deflated_OnTheGround()
    {
        var target = GetTarget();
        Take<Sceptre>();
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = false;

        var response = await target.GetResponse("look");

        response.Should().Contain("There is a folded pile of plastic here which has a small valve attached");
    }

    [Test]
    public async Task Deflated_Examine()
    {
        var target = GetTarget();
        Take<Sceptre>();
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = false;

        var response = await target.GetResponse("examine boat");

        response.Should().Contain("pile of plastic");
        response.Should().NotContain("punctured");
    }

    [Test]
    public async Task Deflated_InInventory()
    {
        var target = GetTarget();
        Take<Sceptre>();
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = false;

        await target.GetResponse("take boat");
        var response = await target.GetResponse("i");

        response.Should().Contain("A pile of plastic");
        response.Should().NotContain("punctured");
    }

    [Test]
    public async Task Punctured_InInventory()
    {
        var target = GetTarget();
        Take<Sceptre>();
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsPunctured = true;

        await target.GetResponse("take boat");
        var response = await target.GetResponse("i");

        response.Should().Contain("A punctured boat");
    }

    [Test]
    public async Task Inflated_InInventory()
    {
        var target = GetTarget();
        Take<AirPump>();
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();

        await target.GetResponse("inflate plastic with pump");
        await target.GetResponse("take boat");
        var response = await target.GetResponse("i");

        response.Should().Contain("A magic boat");
        response.Should().Contain("The magic boat contains");
        response.Should().Contain("tan label");
    }

    [Test]
    public async Task Punctured_Examine()
    {
        var target = GetTarget();
        Take<Sceptre>();
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsPunctured = true;

        var response = await target.GetResponse("examine boat");

        response.Should().Contain("punctured boat");
    }

    [Test]
    public async Task Inflated_Examine()
    {
        var target = GetTarget();
        Take<Sceptre>();
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsPunctured = false;
        boat.IsInflated = true;

        var response = await target.GetResponse("examine boat");

        response.Should().Contain("magic boat");
    }

    [Test]
    public async Task Inflated_OnTheGround()
    {
        var target = GetTarget();
        Take<AirPump>();

        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();

        await target.GetResponse("inflate plastic with pump");
        var response = await target.GetResponse("look");

        response.Should().Contain("There is a magic boat here");
        response.Should().Contain("The magic boat contains");
        response.Should().Contain("tan label");
    }

    [Test]
    public async Task Punctured_OnTheGround()
    {
        var target = GetTarget();
        Take<Sceptre>();
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsPunctured = true;

        var response = await target.GetResponse("look");

        response.Should().Contain("There is a punctured boat here");
    }

    [Test]
    public async Task GetInTheBoat_Punctured()
    {
        var target = GetTarget();

        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsPunctured = true;

        var response = await target.GetResponse("get in the boat");

        response.Should().Contain("theory");
        response.Should().Contain("punctured boat");
        target.Context.CurrentLocation.SubLocation.Should().BeNull();
    }

    [Test]
    public async Task GetInTheBoat_NotInflated()
    {
        var target = GetTarget();

        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = false;

        var response = await target.GetResponse("get in the boat");

        response.Should().Contain("theory");
        target.Context.CurrentLocation.SubLocation.Should().BeNull();
    }

    [Test]
    public async Task GetInTheBoat()
    {
        var target = GetTarget();

        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;

        var response = await target.GetResponse("get in the boat");

        response.Should().Contain("You are now in the magic boat.");
        target.Context.CurrentLocation.SubLocation.Should().NotBeNull();
    }

    [Test]
    public async Task GetOutOfTheBoat_NotInIt()
    {
        var target = GetTarget();

        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;

        var response = await target.GetResponse("get out of the boat");

        response.Should().Contain("You're not in the boat.");
        target.Context.CurrentLocation.SubLocation.Should().BeNull();
    }

    [Test]
    public async Task GetInTheBoat_AlreadyThere()
    {
        var target = GetTarget();

        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;

        await target.GetResponse("get in the boat");
        var response = await target.GetResponse("get in the boat");

        response.Should().Contain("You're already in the boat");
        target.Context.CurrentLocation.SubLocation.Should().NotBeNull();
    }

    [Test]
    public async Task InTheBoat_Look()
    {
        var target = GetTarget();

        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;
        target.Context.CurrentLocation.SubLocation = boat;

        var response = await target.GetResponse("look");

        response.Should().Contain("in the magic boat");
    }

    [Test]
    public async Task GetOutOfTheBoat_OnLand()
    {
        var target = GetTarget();

        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;
        target.Context.CurrentLocation.SubLocation = boat;

        var response = await target.GetResponse("get out of the boat");

        response.Should().Contain("You are on your own feet again");
        target.Context.CurrentLocation.SubLocation.Should().BeNull();
    }

    [Test]
    public async Task NotInTheBoat_Look()
    {
        var target = GetTarget();

        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;
        target.Context.CurrentLocation.SubLocation = null;

        var response = await target.GetResponse("look");

        response.Should().NotContain("in the magic boat");
    }

    [Test]
    public async Task GetOutOfTheBoat_InRiver()
    {
        var target = GetTarget();

        target.Context.CurrentLocation = Repository.GetLocation<FrigidRiverOne>();
        var boat = Repository.GetItem<PileOfPlastic>();
        // Properly place the boat in the location so GetItemInScope can find it
        Repository.GetLocation<FrigidRiverOne>().ItemPlacedHere(boat);
        boat.IsInflated = true;
        target.Context.CurrentLocation.SubLocation = boat;

        var response = await target.GetResponse("get out of the boat");

        response.Should().Contain("You realize that getting out here would be fatal");
        target.Context.CurrentLocation.SubLocation.Should().NotBeNull();
    }

    [Test]
    public async Task InTheBoat_GoSomewhereOnLand()
    {
        var target = GetTarget();

        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;

        await target.GetResponse("get in the boat");
        var response = await target.GetResponse("N");

        response.Should().Contain("You can't go there in a magic boat");
        target.Context.CurrentLocation.SubLocation.Should().NotBeNull();
    }

    [Test]
    public async Task InTheBoat_GoDownRiver()
    {
        var target = GetTarget();

        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;

        await target.GetResponse("get in the boat");
        await target.GetResponse("launch");
        var response = await target.GetResponse("wait");

        response.Should().Contain("The flow of the river carries you downstream");
        response.Should().Contain("in the magic boat");
        response.Should().Contain("The river turns a corner here making it impossible to see the Dam");

        var frigidRiverTwo = Repository.GetLocation<FrigidRiverTwo>();

        target.Context.CurrentLocation.SubLocation.Should().Be(boat);
        target.Context.CurrentLocation.Should().Be(frigidRiverTwo);
        boat.CurrentLocation.Should().Be(frigidRiverTwo);
    }

    [Test]
    public async Task Inflate_InInventory()
    {
        var target = GetTarget();
        Take<AirPump>();
        Take<PileOfPlastic>();
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();

        var response = await target.GetResponse("inflate plastic with pump");
        response.Should().Contain("The boat must be on the ground to be inflated");
    }

    [Test]
    public async Task Inflate_NoPump()
    {
        var target = GetTarget();
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();

        var response = await target.GetResponse("inflate plastic with pump");
        response.Should().Contain("You don't have");
    }

    [Test]
    public async Task Inflate_AlreadyInflated()
    {
        var target = GetTarget();
        Take<AirPump>();
        GetItem<PileOfPlastic>().IsInflated = true;
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();

        var response = await target.GetResponse("inflate plastic with pump");
        response.Should().Contain("Inflating it further would probably burst it");
    }

    [Test]
    public async Task Inflate_Punctured()
    {
        var target = GetTarget();
        Take<AirPump>();
        GetItem<PileOfPlastic>().IsPunctured = true;
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();

        var response = await target.GetResponse("inflate plastic with pump");
        response.Should().Contain("moron");
    }
    
    [Test]
    public async Task Inflate_DontSpecifyPump()
    {
        var target = GetTarget();
        Take<AirPump>();
        GetItem<PileOfPlastic>().IsPunctured = true;
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();

        var response = await target.GetResponse("inflate plastic");
        response.Should().Contain("lung power");
    }
    
    [Test]
    public async Task Inflate_DontSpecifyPump_InInventory()
    {
        var target = GetTarget();
        Take<PileOfPlastic>();
        GetItem<PileOfPlastic>().IsPunctured = true;
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();

        var response = await target.GetResponse("inflate plastic");
        response.Should().Contain("on the ground");
    }

    [Test]
    public async Task Fix()
    {
        var target = GetTarget();
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        GetItem<PileOfPlastic>().IsPunctured = true;
        Take<ViscousMaterial>();

        var response = await target.GetResponse("fix the plastic with the gunk");
        response.Should().Contain("Well done. The boat is repaired");
        GetItem<PileOfPlastic>().IsPunctured.Should().BeFalse();
    }
    
    [Test]
    public async Task Fix_NotPunctured()
    {
        var target = GetTarget();
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        GetItem<PileOfPlastic>().IsPunctured = false;
        Take<ViscousMaterial>();

        var response = await target.GetResponse("fix the plastic with the gunk");
        // Empty because it will go to the LLM
        response!.Trim().Should().BeEmpty();
        GetItem<PileOfPlastic>().IsPunctured.Should().BeFalse();
    }
    
    [Test]
    public async Task Fix_NoGunk()
    {
        var target = GetTarget();
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        GetItem<PileOfPlastic>().IsPunctured = true;

        var response = await target.GetResponse("fix the plastic with the gunk");
        response.Should().Contain("You don't have");
        GetItem<PileOfPlastic>().IsPunctured.Should().BeTrue();
    }

    [Test]
    public async Task EnterTheBoat_ShouldWork_LikeGetIn()
    {
        var target = GetTarget();

        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;

        var response = await target.GetResponse("enter the boat");

        response.Should().Contain("You are now in the magic boat.");
        target.Context.CurrentLocation.SubLocation.Should().NotBeNull();
    }

    [Test]
    public async Task EnterBoat_ShouldWork_LikeGetIn()
    {
        var target = GetTarget();

        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;

        var response = await target.GetResponse("enter boat");

        response.Should().Contain("You are now in the magic boat.");
        target.Context.CurrentLocation.SubLocation.Should().NotBeNull();
    }

    [Test]
    public async Task WhiteCliffsNorth_InInflatedBoat_PathTooNarrow_South()
    {
        var target = GetTarget();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;
        target.Context.CurrentLocation = Repository.GetLocation<WhiteCliffsBeachNorth>();
        target.Context.CurrentLocation.SubLocation = boat;

        var response = await target.GetResponse("south");

        response.Should().Contain("The path is too narrow");
        target.Context.CurrentLocation.Should().BeOfType<WhiteCliffsBeachNorth>();
    }

    [Test]
    public async Task WhiteCliffsNorth_InInflatedBoat_PathTooNarrow_West()
    {
        var target = GetTarget();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;
        target.Context.CurrentLocation = Repository.GetLocation<WhiteCliffsBeachNorth>();
        target.Context.CurrentLocation.SubLocation = boat;

        var response = await target.GetResponse("west");

        response.Should().Contain("The path is too narrow");
        target.Context.CurrentLocation.Should().BeOfType<WhiteCliffsBeachNorth>();
    }

    [Test]
    public async Task WhiteCliffsSouth_InInflatedBoat_PathTooNarrow_North()
    {
        var target = GetTarget();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;
        target.Context.CurrentLocation = Repository.GetLocation<WhiteCliffsBeachSouth>();
        target.Context.CurrentLocation.SubLocation = boat;

        var response = await target.GetResponse("north");

        response.Should().Contain("The path is too narrow");
        target.Context.CurrentLocation.Should().BeOfType<WhiteCliffsBeachSouth>();
    }

    [Test]
    public async Task WhiteCliffsNorth_BoatNotWithPlayer_CanGoSouth()
    {
        var target = GetTarget();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;
        target.Context.CurrentLocation = Repository.GetLocation<WhiteCliffsBeachNorth>();
        target.Context.CurrentLocation.SubLocation = null;

        var response = await target.GetResponse("south");

        response.Should().Contain("White Cliffs Beach");
        target.Context.CurrentLocation.Should().BeOfType<WhiteCliffsBeachSouth>();
    }

    [Test]
    public async Task WhiteCliffsNorth_BoatNotWithPlayer_CanGoWest()
    {
        var target = GetTarget();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;
        target.Context.CurrentLocation = Repository.GetLocation<WhiteCliffsBeachNorth>();
        target.Context.CurrentLocation.SubLocation = null;
        var lamp = Repository.GetItem<Lantern>();
        lamp.IsOn = true;
        target.Context.Take(lamp);

        var response = await target.GetResponse("west");

        response.Should().Contain("Damp Cave");
        target.Context.CurrentLocation.Should().BeOfType<DampCave>();
    }

    [Test]
    public async Task WhiteCliffsSouth_BoatNotWithPlayer_CanGoNorth()
    {
        var target = GetTarget();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;
        target.Context.CurrentLocation = Repository.GetLocation<WhiteCliffsBeachSouth>();
        target.Context.CurrentLocation.SubLocation = null;

        var response = await target.GetResponse("north");

        response.Should().Contain("White Cliffs Beach");
        target.Context.CurrentLocation.Should().BeOfType<WhiteCliffsBeachNorth>();
    }

    [Test]
    public async Task WhiteCliffsNorth_CarryingInflatedBoat_PathTooNarrow()
    {
        var target = GetTarget();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;
        target.Context.CurrentLocation = Repository.GetLocation<WhiteCliffsBeachNorth>();
        target.Context.CurrentLocation.SubLocation = null;
        target.Context.Items.Add(boat);

        var response = await target.GetResponse("south");

        response.Should().Contain("The path is too narrow");
        target.Context.CurrentLocation.Should().BeOfType<WhiteCliffsBeachNorth>();
    }

    private GameEngine<ZorkI, ZorkIContext> ByTheBoat(string aiResponse, bool seated)
    {
        var ai = new Mock<IAIParser>();
        ai.Setup(p => p.AskTheAIParser(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync((string input, string _, string _) => ParsingHelper.GetIntent(input, aiResponse, null));

        var target = GetTarget(new IntentParser(ai.Object, new ZorkOneGlobalCommandFactory()));
        target.Context.CurrentLocation = Repository.GetLocation<DamBase>();
        var boat = Repository.GetItem<PileOfPlastic>();
        boat.IsInflated = true;
        if (seated)
            target.Context.CurrentLocation.SubLocation = boat;
        return target;
    }

    // Getting out with nothing named leaves whatever the player is in: the original finds the vehicle itself for
    // GET OUT, EXIT and STAND (V-DISEMBARK, V-EXIT and V-STAND, zork1/gverbs.zil:418-422, 632-636, 1305-1308).
    // The live parser gives these with no noun, or as a move out, and both went nowhere.
    [TestCase("get out", "<intent>disembark</intent><verb>get out</verb>")]
    [TestCase("disembark", "<intent>disembark</intent><verb>disembark</verb>")]
    [TestCase("stand up", "<intent>disembark</intent><verb>stand</verb>")]
    [TestCase("exit", "<intent>move</intent><verb>exit</verb><direction>out</direction>")]
    [TestCase("leave", "<intent>move</intent><verb>leave</verb><direction>out</direction>")]
    public async Task GettingOut_WithNothingNamed_LeavesTheBoat(string input, string aiResponse)
    {
        var target = ByTheBoat(aiResponse, seated: true);

        var response = await target.GetResponse(input);

        response.Should().Contain("You are on your own feet again.");
        target.Context.CurrentLocation.SubLocation.Should().BeNull();
        target.Context.CurrentLocation.Should().BeOfType<DamBase>();
    }

    // Getting in with nothing named boards the one thing here that can be boarded (the original's syntaxes find
    // it: BOARD OBJECT (FIND VEHBIT), zork1/gsyntax.zil).
    [TestCase("get in", "<intent>board</intent><verb>get in</verb>")]
    [TestCase("hop in", "<intent>board</intent><verb>hop in</verb>")]
    public async Task GettingIn_WithNothingNamed_BoardsTheBoat(string input, string aiResponse)
    {
        var target = ByTheBoat(aiResponse, seated: false);

        var response = await target.GetResponse(input);

        response.Should().Contain("You are now in the magic boat.");
        target.Context.CurrentLocation.SubLocation.Should().Be(Repository.GetItem<PileOfPlastic>());
    }

    // A vehicle in the player's hands cannot be boarded (PRE-BOARD, zork1/gverbs.zil:208-211).
    [Test]
    public async Task BoardingTheBoat_WhileCarryingIt_IsRefused()
    {
        var target = ByTheBoat("<intent>board</intent><verb>get in</verb><noun>boat</noun>", seated: false);
        target.Context.Take(Repository.GetItem<PileOfPlastic>());

        var response = await target.GetResponse("get in the boat");

        response.Should().Contain("must be on the ground to be boarded");
        target.Context.CurrentLocation.SubLocation.Should().BeNull();
    }
}
