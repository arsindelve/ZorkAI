using FluentAssertions;
using Model.AIGeneration.Requests;
using NUnit.Framework;

namespace UnitTests.Models;

[TestFixture]
public class RequestTests
{
    [Test]
    public void AskedForCurrentTimeRequest_DefaultConstructor_SetsUserMessageCorrectly()
    {
        // Act
        var request = new AskedForCurrentTimeRequest();
        
        // Assert
        request.UserMessage.Should().Contain("The player asked what time it is");
        request.UserMessage.Should().Contain("that has no meaning in this game");
        request.UserMessage.Should().Contain("succinct but sarcastic response");
    }
    
    [Test]
    public void AskedForCurrentTimeRequest_DefaultConstructor_MessageShouldNotBeEmpty()
    {
        // Act
        var request = new AskedForCurrentTimeRequest();
        
        // Assert
        request.UserMessage.Should().NotBeNullOrEmpty();
    }
    
    [Test]
    public void CannotGoThatWayRequest_Constructor_SetsUserMessageCorrectly()
    {
        // Arrange
        string location = "Forest";
        string direction = "north";
        
        // Act
        var request = new CannotGoThatWayRequest(location, direction);
        
        // Assert
        request.UserMessage.Should().Contain($"The player is in this location: \"{location}\"");
        request.UserMessage.Should().Contain($"They tried to go {direction}");
        request.UserMessage.Should().Contain("Respond with a very short, sarcastic and simple message");
        request.UserMessage.Should().Contain("cannot go that way");
    }
    
    [Test]
    public void CannotGoThatWayRequest_Constructor_WithDifferentParameters_SetsUserMessageCorrectly()
    {
        // Arrange
        string location = "Castle";
        string direction = "east";
        
        // Act
        var request = new CannotGoThatWayRequest(location, direction);
        
        // Assert
        request.UserMessage.Should().Contain($"The player is in this location: \"{location}\"");
        request.UserMessage.Should().Contain($"They tried to go {direction}");
        request.UserMessage.Should().Contain("not possible from this location");
        request.UserMessage.Should().Contain("Do not be creative about why or what is preventing them");
        request.UserMessage.Should().Contain("do not alter the state of the game or provide additional information");
    }
    
    [Test]
    public void CannotGoThatWayRequest_Constructor_LocationWithSpecialCharacters_SetsUserMessageCorrectly()
    {
        // Arrange
        string location = "Wizard's Tower - 3rd Floor";
        string direction = "up";
        
        // Act
        var request = new CannotGoThatWayRequest(location, direction);
        
        // Assert
        request.UserMessage.Should().Contain($"The player is in this location: \"{location}\"");
        request.UserMessage.Should().Contain($"They tried to go {direction}");
        request.UserMessage.Should().NotBeNullOrEmpty();
    }
    
    [Test]
    public void AfterRestoreGameRequest_Constructor_SetsUserMessageCorrectly()
    {
        // Arrange
        string game = "Zork";
        
        // Act
        var request = new AfterRestoreGameRequest(game);
        
        // Assert
        request.UserMessage.Should().Contain($"The adventurer has restored their game from a previous saved game and is now in this location: \"{game}.\"");
        request.UserMessage.Should().Contain("Tell them in a funny sentence or two that their game restored successfully");
        request.UserMessage.Should().Contain("wish them better luck this time");
    }
    
    [Test]
    public void AfterRestoreGameRequest_Constructor_WithDifferentGame_SetsUserMessageCorrectly()
    {
        // Arrange
        string game = "Planetfall";
        
        // Act
        var request = new AfterRestoreGameRequest(game);
        
        // Assert
        request.UserMessage.Should().Contain($"The adventurer has restored their game from a previous saved game and is now in this location: \"{game}.\"");
        request.UserMessage.Should().NotBeNullOrEmpty();
    }
    
    [Test]
    public void AfterRestoreGameRequest_Constructor_WithGameNameWithSpecialCharacters_SetsUserMessageCorrectly()
    {
        // Arrange
        string game = "The Hitchhiker's Guide to the Galaxy";
        
        // Act
        var request = new AfterRestoreGameRequest(game);
        
        // Assert
        request.UserMessage.Should().Contain($"The adventurer has restored their game from a previous saved game and is now in this location: \"{game}.\"");
        request.UserMessage.Should().Contain("Tell them in a funny sentence or two");
        request.UserMessage.Should().NotBeNullOrEmpty();
    }
    
    [Test]
    public void CannotExitSubLocationRequest_Constructor_SetsUserMessageCorrectly()
    {
        // Arrange
        string location = "Forest";
        string subLocationName = "tree house";
        
        // Act
        var request = new CannotExitSubLocationRequest(location, subLocationName);
        
        // Assert
        request.UserMessage.Should().Contain($"The player is in this location: \"{location}\"");
        request.UserMessage.Should().Contain($"They tried to leave some kind of sub-location called {subLocationName}");
        request.UserMessage.Should().Contain("Respond with a very short, sarcastic and simple message");
        request.UserMessage.Should().Contain("cannot do this");
        request.UserMessage.Should().Contain("Do not be creative about why");
    }
    
    [Test]
    public void CannotExitSubLocationRequest_Constructor_WithDifferentParameters_SetsUserMessageCorrectly()
    {
        // Arrange
        string location = "Castle";
        string subLocationName = "throne";
        
        // Act
        var request = new CannotExitSubLocationRequest(location, subLocationName);
        
        // Assert
        request.UserMessage.Should().Contain($"The player is in this location: \"{location}\"");
        request.UserMessage.Should().Contain($"They tried to leave some kind of sub-location called {subLocationName}");
        request.UserMessage.Should().Contain("do not alter the state of the game or provide additional information");
    }
    
    [Test]
    public void CannotExitSubLocationRequest_Constructor_WithSpecialCharacters_SetsUserMessageCorrectly()
    {
        // Arrange
        string location = "Wizard's Tower - 3rd Floor";
        string subLocationName = "magical portal";
        
        // Act
        var request = new CannotExitSubLocationRequest(location, subLocationName);
        
        // Assert
        request.UserMessage.Should().Contain($"The player is in this location: \"{location}\"");
        request.UserMessage.Should().Contain($"They tried to leave some kind of sub-location called {subLocationName}");
        request.UserMessage.Should().NotBeNullOrEmpty();
    }
    
    [Test]
    public void CannotEnterSubLocationRequest_Constructor_SetsUserMessageCorrectly()
    {
        // Arrange
        string location = "Forest";
        string subLocationName = "cave";
        
        // Act
        var request = new CannotEnterSubLocationRequest(location, subLocationName);
        
        // Assert
        request.UserMessage.Should().Contain($"The player is in this location: \"{location}\"");
        request.UserMessage.Should().Contain($"They tried to enter some kind of sub-location called {subLocationName}");
        request.UserMessage.Should().Contain("that is not available from this location");
        request.UserMessage.Should().Contain("Respond with a very short, sarcastic and simple message");
        request.UserMessage.Should().Contain("cannot do this");
    }
    
    [Test]
    public void CannotEnterSubLocationRequest_Constructor_WithDifferentParameters_SetsUserMessageCorrectly()
    {
        // Arrange
        string location = "Castle";
        string subLocationName = "secret passage";
        
        // Act
        var request = new CannotEnterSubLocationRequest(location, subLocationName);
        
        // Assert
        request.UserMessage.Should().Contain($"The player is in this location: \"{location}\"");
        request.UserMessage.Should().Contain($"They tried to enter some kind of sub-location called {subLocationName}");
        request.UserMessage.Should().Contain("Do not be creative about why");
        request.UserMessage.Should().Contain("do not alter the state of the game or provide additional information");
    }
    
    [Test]
    public void CannotEnterSubLocationRequest_Constructor_WithSpecialCharacters_SetsUserMessageCorrectly()
    {
        // Arrange
        string location = "Wizard's Tower - 3rd Floor";
        string subLocationName = "dragon's lair";
        
        // Act
        var request = new CannotEnterSubLocationRequest(location, subLocationName);
        
        // Assert
        request.UserMessage.Should().Contain($"The player is in this location: \"{location}\"");
        request.UserMessage.Should().Contain($"They tried to enter some kind of sub-location called {subLocationName}");
        request.UserMessage.Should().NotBeNullOrEmpty();
    }
    
    [Test]
    public void DropSomethingTheyDoNotHave_Constructor_SetsUserMessageCorrectly()
    {
        // Arrange
        string input = "drop sword";
        
        // Act
        var request = new DropSomethingTheyDoNotHave(input);
        
        // Assert
        request.UserMessage.Should().Contain($"The player said '{input}'");
        request.UserMessage.Should().Contain("but the thing or things they asked to drop is/are not in their inventory");
        request.UserMessage.Should().Contain("Provide the narrator's very succinct but sarcastic response");
    }
    
    [Test]
    public void DropSomethingTheyDoNotHave_Constructor_WithDifferentInput_SetsUserMessageCorrectly()
    {
        // Arrange
        string input = "drop magic wand";
        
        // Act
        var request = new DropSomethingTheyDoNotHave(input);
        
        // Assert
        request.UserMessage.Should().Contain($"The player said '{input}'");
        request.UserMessage.Should().Contain("not in their inventory");
        request.UserMessage.Should().NotBeNullOrEmpty();
    }
    
    [Test]
    public void DropSomethingTheyDoNotHave_Constructor_WithSpecialCharacters_SetsUserMessageCorrectly()
    {
        // Arrange
        string input = "drop king's crown";

        // Act
        var request = new DropSomethingTheyDoNotHave(input);

        // Assert
        request.UserMessage.Should().Contain($"The player said '{input}'");
        request.UserMessage.Should().Contain("sarcastic response");
        request.UserMessage.Should().NotBeNullOrEmpty();
    }

    // The narrator was observed inventing concrete objects that do not exist in the room
    // (e.g. deflecting "examine the wizard" by claiming "it's just a paint-splattered broom"
    // in a room that contains no broom). These "negative" deflection prompts must explicitly
    // forbid the model from introducing objects/characters not already present, and must not
    // run at the high creative temperature used for normal narration.

    [Test]
    public void NounNotPresentOperationRequest_ForbidsInventingObjects_AndIsLowTemperature()
    {
        // Arrange / Act
        var request = new NounNotPresentOperationRequest(
            "Studio. A zork owner's manual is here.", "wizard");

        // Assert
        request.UserMessage.Should().Contain("there is no \"wizard\" here");
        request.UserMessage.Should().Contain("Do not invent");
        request.UserMessage.Should().Contain("not already explicitly present");
        request.Temperature.Should().BeLessThan(0.8f);
    }

    [Test]
    public void VerbHasNoEffectOperationRequest_ForbidsInventingObjects_AndIsLowTemperature()
    {
        // Arrange / Act
        var request = new VerbHasNoEffectOperationRequest(
            "Studio. A zork owner's manual is here.", "manual", "rub");

        // Assert
        request.UserMessage.Should().Contain("Do not invent");
        request.UserMessage.Should().Contain("not already explicitly present");
        request.Temperature.Should().BeLessThan(0.8f);
    }

    [Test]
    public void CommandHasNoEffectOperationRequest_ForbidsInventingObjects_AndIsLowTemperature()
    {
        // Arrange / Act
        var request = new CommandHasNoEffectOperationRequest(
            "Studio. A zork owner's manual is here.", "examine the wizard");

        // Assert
        request.UserMessage.Should().Contain("Do not invent");
        request.UserMessage.Should().Contain("not already explicitly present");
        // The benign/atmospheric branch ("describe it creatively") must not contradict the guard:
        // creativity is for tone only, never for introducing concrete objects.
        request.UserMessage.Should().Contain("tone and flavor only");
        request.Temperature.Should().BeLessThan(0.8f);
    }

    // Issue #609. In the Brig, "read the graffiti" ends "It's not a very good limerick, is it?" and the
    // player answers "no", which parses to nothing and lands here. The prompt used to open with "if the
    // player references any object of any kind not described in their location, say no such object can
    // be found here", treat every input as an action, and never mention the recent turns. So the narrator
    // narrated "no" as a word hanging in the air, and denied a number the game had printed two turns
    // earlier ("no such number can be found here"). The reply-or-recall rule has to come first, and the
    // "no such object" rule has to be about physical things only.

    private const string Brig = "Brig. You are in the brig of the starship Feinstein. Graffiti covers the walls.";
    private const string Limerick = "It's not a very good limerick, is it?";

    [Test]
    public void CommandHasNoEffectOperationRequest_Should_PutTheReplyAndRecallRuleFirst_When_Built()
    {
        var request = new CommandHasNoEffectOperationRequest(Brig, "no", Limerick);

        var message = request.UserMessage!;
        var noSuchObject = message.IndexOf("no such object can be found here", StringComparison.Ordinal);
        noSuchObject.Should().BePositive("the guard against invented objects stays");
        message.IndexOf("answers a question", StringComparison.Ordinal).Should()
            .BeInRange(0, noSuchObject - 1, "an answer to the game's own question must be recognized before the input is treated as an action");
        message.IndexOf("recent turns", StringComparison.Ordinal).Should()
            .BeInRange(0, noSuchObject - 1, "a question about the recent turns must be recognized before the 'no such object' rule");
    }

    [Test]
    public void CommandHasNoEffectOperationRequest_Should_LimitTheNoSuchObjectRuleToPhysicalObjects_When_Built()
    {
        var request = new CommandHasNoEffectOperationRequest(Brig, "what number did the chronometer show?", Limerick);

        // A number, a tune or an earlier remark is not "described in their location" either, which is
        // why the old blanket wording denied them.
        request.UserMessage.Should().NotContain("references any object of any kind");
        request.UserMessage.Should().Contain("physical object");
    }

    [Test]
    public void CommandHasNoEffectOperationRequest_Should_PointRecallAtThePlayersOwnWords_When_AskedWhatThePlayerDid()
    {
        // Live run, five-turn history: "hum Marmalade Sunrise", the game replied "You hum a few off-key
        // bars...", and "what did I hum earlier?" came back as "a few off-key bars" in 2 of 3 runs - the
        // game's description of the act, not the tune the player named.
        var request = new CommandHasNoEffectOperationRequest(Brig, "what did I hum earlier?", Limerick);

        request.UserMessage.Should().Contain("the player's own words");
    }

    [Test]
    public void CommandHasNoEffectOperationRequest_Should_IncludeTheGamesLastReply_When_ThereIsOne()
    {
        var request = new CommandHasNoEffectOperationRequest(Brig, "no", Limerick);

        request.UserMessage.Should().Contain($"The game's last reply, just before this input, was: \"{Limerick}\"");
    }

    [Test]
    public void CommandHasNoEffectOperationRequest_Should_NotMentionALastReply_When_ThereIsNone()
    {
        var request = new CommandHasNoEffectOperationRequest(Brig, "sing a sea shanty");

        request.UserMessage.Should().NotContain("The game's last reply");
    }

    [Test]
    public void VerbHasNoEffectOperationRequest_Should_GiveThePlayersWordsAndTheLastReply_When_TheyAreKnown()
    {
        // "no, it's terrible" was parsed into a verb on the graffiti, and the narrator - told only that
        // the player wrote "<verb> the graffiti" - had the player decide not to bother mouthing graffiti.
        var request = new VerbHasNoEffectOperationRequest(Brig, "graffiti", "say", "no, it's terrible", Limerick);

        var message = request.UserMessage!;
        message.Should().Contain("They wrote \"no, it's terrible\"");
        message.Should().Contain($"The game's last reply, just before this input, was: \"{Limerick}\"");
        message.IndexOf("answers a question", StringComparison.Ordinal).Should()
            .BeInRange(0, message.IndexOf("silly or pointless", StringComparison.Ordinal) - 1,
                "an answer to the game's question must be recognized before the action is waved off");
    }

    [Test]
    public void VerbHasNoEffectOperationRequest_Should_KeepItsOldWording_When_NeitherIsKnown()
    {
        var request = new VerbHasNoEffectOperationRequest("Studio. A zork owner's manual is here.", "manual", "rub");

        request.UserMessage.Should().Contain("They wrote \"rub the manual\"");
        request.UserMessage.Should().NotContain("The game's last reply");
    }

    [Test]
    public void NoInventionGuard_Should_LetTheNarratorRepeatTheRecentTurns_ButNotPutThemHere()
    {
        // The guard ends every deflection prompt. "Do not ... add new information" read as forbidding the
        // narrator from repeating a number or a line the game had just printed.
        var request = new NounNotPresentOperationRequest(Brig, "chronometer");

        request.UserMessage.Should().Contain("is not new information");
        request.UserMessage.Should().Contain("never makes something from an earlier turn present here now");
    }

    [Test]
    public void MultipleCommandsRequest_AsksToSeparateWithPeriods_AndIsLowTemperature()
    {
        // #256: when the player runs several commands together on one line, the narrator should
        // tell them — in character — to separate commands with periods, at the low deflection
        // temperature (this is a "stay in room state" deflection, not creative narration).
        var request = new MultipleCommandsRequest(
            "Deck Nine. An emergency bulkhead is here.", "look examine bulkhead open bulkhead");

        request.UserMessage.Should().Contain("look examine bulkhead open bulkhead");
        request.UserMessage.Should().Contain("periods");
        request.UserMessage.Should().Contain("one thing at a time");
        request.UserMessage.Should().Contain("Do not invent");
        request.Temperature.Should().BeLessThan(0.8f);
    }

    [Test]
    public void CannotGoThatWayRequest_UsesLowDeflectionTemperature()
    {
        // This is the same category of "stay in room state" deflection as the no-effect prompts,
        // so it should not run at the embellishment-prone 0.8 default either.
        var request = new CannotGoThatWayRequest("Forest", "north");

        request.Temperature.Should().BeLessThan(0.8f);
    }

    // The engine safety net (issue #271) turns any unhandled turn-processing crash into an
    // in-character "oops" narration via this request. It must read as a deflection (low temperature,
    // anti-hallucination guard) and must never tell the player a technical error occurred.
    [Test]
    public void EngineErrorRequest_HasNonEmptyMessage_AndUsesDeflectionTemperature()
    {
        // Act
        var request = new EngineErrorRequest();

        // Assert
        request.UserMessage.Should().NotBeNullOrEmpty();
        request.UserMessage.Should().Contain("could not be completed");
        request.UserMessage.Should().Contain("Do not mention errors");
        request.UserMessage.Should().Contain("not already explicitly present");
        request.Temperature.Should().BeLessThan(0.8f);
    }
}
