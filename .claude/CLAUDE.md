# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

# ZorkAI - Text Adventure Game Engine with AI Integration

## Project Overview
This is a sophisticated C# .NET 10.0 recreation of classic Infocom-style text adventure games (like Zork) with modern AI integration. The engine can run multiple games including Zork I and Planetfall.

## Original Infocom Source (ZIL) — Reference Only

The original Infocom source for the games this engine recreates, written in ZIL, is cloned locally
at the repo root as a reference checkout. Both are **gitignored** and are **not** part of this
project:

- **`zork1/`** — `historicalsource/zork1` (the Zork I source).
- **`planetfall-source/`** — `historicalsource/planetfall` (the Planetfall source). Named
  `planetfall-source` rather than `planetfall` to avoid a case-insensitive clash with the C#
  `Planetfall/` project directory on macOS.

**Permitted use — verification:** Read the ZIL to establish the *intended* original behavior so you
can confirm a suspected bug or detect where a C# port has **unintentionally diverged** from the
original game. The ZIL is ground truth for facts like object synonyms/adjectives (`SYNONYM`,
`ADJECTIVE`), treasure scoring (`VALUE`/`TVALUE`), flags, sizes, room exits, and what an action
routine is supposed to do. Quote a specific `file:line` from `zork1/` or `planetfall-source/` as
evidence in commits/PRs when a fix restores original behavior (see PRs for issues #23 and #190).

**Forbidden use — copying/reproducing:** Never copy, paste, transliterate, or mechanically port ZIL
code, routines, structures, or large/verbatim text passages into this codebase. Do not "reproduce"
the original implementation. Use it strictly to *understand and confirm* correct behavior, then write
original C# that fits this engine's existing patterns. When in doubt, treat the ZIL as read-only
documentation of intended behavior, not as source to be transcribed.

## No Bandaids, Hacks or Bespoke Rules (Unbreakable)

**Never fix something with a bandaid, a hack, or a rule made for one case. Fix the underlying cause. No exceptions.**

- No branch keyed to one phrasing, one room, one object or one bug: no scenario-specific `if`/`else`, no special
  noun or verb added to make one test pass, no override of a model's answer for one input.
- The fix goes in the shared code where the cause lives, and must hold for every case of that kind.
- If the only fix you can find is a special case, do not make it. Leave the case failing, say so, and report what
  the underlying cause would take. One obscure edge case that fails is better than a hundred scenario-specific paths.
- This applies to tests as well: never weaken, skip or special-case a test to get it green.

## Bug Fixes Require TDD (Mandatory)

**Every bug fix MUST follow test-driven development. No exceptions.** A "fix" without a test that
fails before it and passes after it is not done.

The required order is:

1. **Reproduce first.** Understand the bug and identify the exact wrong behavior, the correct
   behavior, and a concrete reproducing input. For behavioral questions about Zork I, confirm the
   intended behavior against the original ZIL (see "Original Infocom Source (ZIL)" above).
2. **Write a failing test (red).** Add a deterministic test next to related tests, matching the
   surrounding file's style and framework. Run *just that test* and confirm it fails **for the right
   reason** — read the assertion diff, not merely a non-zero exit. A test that errors on setup has
   not proven the bug.
3. **Make the minimal fix (green).** Change only what is needed to correct the behavior, preserving
   everything that already worked. Add a brief comment explaining the trap so it is not reintroduced.
4. **Verify, no regressions.** Re-run the new test (green), then run every suite that exercises the
   changed code (run each project separately — `dotnet test A B` errors with MSB1008).

Rules:
- The proving test must run in the component's **normal** test command — never `[Explicit]`,
  integration-only, or cloud/credential-gated.
- Tests must be **deterministic**: no real randomness, clock, network, filesystem, AWS, or AI. Use
  real `Repository` objects with `Repository.Reset()` and mock `IRandomChooser` (see "Randomness
  Pattern"); stub the equivalent seams in the web clients.
- Put the test in the most appropriate **existing** test class rather than creating a new one when a
  natural home exists.
- This applies to *all* bug fixes anywhere in the repo — C# engine/games, the React/TypeScript web
  clients, and the Lambda APIs — not just the game engine.

## Essential Development Commands

### Building and Testing
- **Build entire solution**: `dotnet build`
- **Run all tests**: `dotnet test`
- **Run tests for specific project**: `dotnet test UnitTests` or `dotnet test ZorkOne.Tests`
- **Run specific test class**: `dotnet test --filter "TestClass=ContextTests"`
- **Run specific test**: `dotnet test --filter "BlatherTests.ThePlayer_TriesToBlather_BlatherIsAlive"`
- **Check .NET version**: `dotnet --version` (requires .NET 10.0+)

### Test Projects Structure
- **UnitTests**: Core engine tests (667+ comprehensive tests)
  - IntentEngine/: Decision engine tests (GiveSomethingToSomeone, Move, etc.)
  - AWS/: DynamoDb and CloudWatch logic tests
  - Engine/: Core game engine tests
  - GlobalCommands/, SingleNounProcessors/, MultiNounProcessors/: Command processor tests
- **ZorkOne.Tests**: Game-specific tests for Zork I
- **Planetfall.Tests**: Game-specific tests for Planetfall
- **EscapeRoom.Tests**: Game-specific tests for Escape Room
- **IntegrationTests**: Cross-service integration tests (marked [Explicit], require AWS credentials). One exception:
  `IntegrationTests/Pronouns/` holds the pronoun corpus (issue #612, see its README); its integrity tests need
  nothing and run in CI, and its Jev run (`--filter "TestCategory=PronounCorpus"`) is [Explicit].
  `LiveWalkthroughTests` (`--filter "TestCategory=LiveWalkthrough"`, about 2 minutes a game) wins Zork I and Planetfall
  with live parsing, replaying the unit tests' `WalkthroughTestOne` scripts, each twice: once as played, and once with
  Jev silent on take and drop so that every one goes through the GPT list parser. Run it after changing the parser, its model
  or its prompt; nothing in it is a stand-in (the narrator, Secrets Manager, the conversation
  Lambda and Floyd are the deployed ones), so it needs `TYPESAFE_API_KEY`, `OPEN_AI_KEY` and credentials for the Delve AWS account.

  `IntegrationTests/Outcomes/` (`--filter "TestCategory=LiveOutcomes"`, about 30 minutes, 1,200 cases) plays single
  commands through the live parser and asserts what happened in the world, not what was said: every door and vehicle
  on both maps (generated from the maps; the oracle is the same world walked by `MoveEngine`), getting in and out of
  the boat, bunk and webbing, two-object commands, replies to "which one?", and things that are not commands ("no",
  "up to you"). Three of the five run twice, the second time with Jev silent. It needs only `OPEN_AI_KEY` and
  `TYPESAFE_API_KEY`. When a case finds a parser shape the engine mishandles, pin the shape in a mocked unit test
  (`Planetfall.Tests/LiveParserShapeTests.cs`) and fix the cause.

The Lambda APIs have **no test projects of their own** — the controllers, entry points and Startup
wiring for both are tested from `UnitTests/Lambda/` and `UnitTests/PlanetfallLambda/`. (The old
`Lambda/test/Lambda.Tests` and `Planetfall-Lambda/test/Planetfall-Lambda.Tests` were deleted: they
were never in `Zork.sln`, so CI never ran them, and they had rotted — their `ValuesControllerTests`
targeted a controller that no longer exists. Do not recreate them; add Lambda tests to `UnitTests`.)

## Key Architecture Components

### Core Game Engine (`GameEngine/`)
- **Context.cs**: Game state management - inventory, scoring, moves, light sources, actors
- **IntentParser.cs**: Parses user input into game intents (move, interact, system commands)
- **Repository.cs**: Singleton pattern for all game items/locations - lazy-loaded, prevents duplicates
- **GameEngine.cs**: Main game loop orchestration
- **ConversationHandler.cs**: Detects and processes conversations between player and NPCs (ICanBeTalkedTo entities)
- **SentenceSplitter.cs**: Enables multi-sentence commands (e.g., "take lamp. go north. look")

### Intent Processing (`GameEngine/IntentEngine/`)
- **SimpleInteractionEngine.cs**: Handles item interactions (take, use, examine)
- **MoveEngine.cs**: Movement between locations with weight limits and generation
- **GiveSomethingToSomeoneDecisionEngine.cs**: Complex multi-object interactions

### AI Integration (`Model/AIParsing/`, `Model/AIGeneration/`, `ChatLambda/`)
- **OpenAI integration** for parsing complex natural language commands
- **AWS Bedrock support** for text generation
- **ChatLambda**: Conversation parsing service that determines if player input is conversational vs command-based
- **Smart fallbacks** - tries simple parsing first, then AI if needed
- **Generated narrative responses** for failed actions
- **IParseConversation**: Interface for detecting and rewriting conversational input for NPC interactions

### Jev decision model (`ZorkAI.Jev/`)
- **What it is**: TypeSafe AI's Jev answers typed questions (yes/no `noul`, one-of `choice`, `score`) with a
  probability and writes no text. Use it for decisions, never for prose; it is far cheaper and faster than a chat model.
- **One client**: every feature goes through the shared `IJevClient` (registered by `ServicesHelper.ConfigureJev`,
  called from `ConfigureCommonServices`). Build questions with `JevQuestion.Noul/Choice/Score`; never hand-roll HTTP.
- **Key**: `TYPESAFE_API_KEY` env var first, then (cloud only) the `TypeSafeApiKey` Secrets Manager secret in the
  Delve account. No key, an HTTP error or a bad answer returns `null`, so every caller needs a non-Jev fallback.
  Failures log `AI_FAILURE`, so the AI-failure alarm in each deployed stack's `serverless.template` (Zork,
  Planetfall, Stationfall) covers Jev too; a new stack needs that alarm copied in.
- **Model**: pinned in `JevClient.DefaultModel`; move it deliberately after rerunning the `[Explicit]` Jev integration tests.
- **Pronouns**: `GameEngine/Pronouns/ScopedPronounResolver` resolves pronouns before the parser (issue #612): rules,
  then two parallel Jev questions (is it a game thing? which object?), plus a yes/no per object for plural words.
  It pins its own model (`jev-1.16.0`), not `JevClient.DefaultModel`. When it can't answer, the engine falls back
  to the GPT `PronounResolver` and `ItProcessor`. `IntegrationTests/Pronouns/` is its regression corpus (2,295
  cases, real and synthetic): rerun it before changing the resolver or its model. Any other pronoun resolver
  should be run against it through `IPronounCorpusResolver`.
- **Take/drop**: `GameEngine/Item/ItemProcessor/TakeDropSelector` picks what a take/drop command means with one
  yes/no per object the player could mean, one per thing they named that isn't here, one for "exactly one object?"
  (so the game can ask which), and one for "something the game has never heard of?" (so the narrator can answer for
  the spaceship in "the bottle and the spaceship"), pinned to `jev-1.16.0`. Pronouns reach it as the objects the pronoun resolver
  chose (`IntentBase.Pronouns`), never as nouns. When Jev picks wrong, give it the missing fact; don't override its
  answer. No answer falls back to the GPT `OpenAITakeAndDropListParser` (`TakeDropListFallback`), which is shown the
  same objects, one to a line, never the room's prose, and answers with their names. Its answer becomes the same
  `TakeDropChoice` and is acted on by the same code: a name from the list is that object, and any other name is the
  player's word for something missing unless every word of it is an object's own (`NounMatch.IsInItsOwnWords`). A lone name that is a
  noun of several of them ("lantern", holding two) asks which one.
  It is also asked whether the player wants exactly one object (`TakeDropNames.OneObject`, the JSON's `"one"`), as Jev
  is: "take the knife" answered with the nasty knife and the rusty one asks which, and "take the knives" takes both.
  Rerun `IntegrationTests/TakeDropSelectorTests` (both models on the same game state) and `TakeDropPlayThroughTests`
  (the whole engine, live command parser included) before changing either or its model.
- **Verbs are not names**: the pronoun resolver drops objects the pronoun's own clause names ("put the coin in it" is
  not the coin), but not for the clause's verbs: "light it" must still offer the lantern, which answers to "light".
- **Not a command**: the GPT parser answers `<intent>none</intent>` for a bare reply to the game ("no", "yes", "ok"),
  which becomes a `NullIntent` and goes to the narrator with the game's last words. Without that rule "no" was read as
  a move north in some rooms (`OpenAIParserTests.Should_NotReadAReplyAsACommand`, live).
- **Several things shown**: after "open sack" shows a lunch and a clove of garlic, Jev is told that "it" is the sack
  unless the command only fits what was shown (`PronounQuery.ShownInside`): "take it" is the sack, "eat it" still
  leans to the lunch. One thing shown is left alone: "open mailbox", "take it" is the leaflet. The corpus cannot see
  this (its cases carry no containment); `play-other-verbs-022/023` do.
- **"them"**: not understood, on purpose: the game answers "You'll have to specify what you mean by "them"." So
  are "these" and "those", when Jev says they stand for things. The sessions that use them wait, skipped, in the unit tests and in `IntegrationTests/Pronouns`.
- **Replies to "which one do you mean?"**: `GameEngine/IntentEngine/WhichOneReply` asks which one the reply names and
  whether it is really a new command ("examine the brass lantern" must not drop it). With no answer,
  `DisambiguationProcessor` matches words, and a reply with a different verb is a new command, as in the original.

### Game Content
- **ZorkOne/**: Complete Zork I implementation with all locations/items
- **Planetfall/**: Space-themed adventure game
- **Extensible** - new games inherit from base engine

## Solution Structure
The solution is organized into logical groups:
- **Games folder**: ZorkOne/, Planetfall/, ZorkTwo/ - each game with its own implementation, tests, web client, and Lambda
- **AWS folder**: Cloud services (DynamoDb/, SecretsManager/, CloudWatch/, Bedrock/)
- **Core libraries**: GameEngine/, Model/, OpenAI/, Utilities/, ChatLambda/
- **Lambda APIs**: Individual Lambda functions for each game deployment
  - `Lambda/` - Zork One Lambda API
  - `Planetfall-Lambda/` - Planetfall Lambda API
- **Web clients**: React/TypeScript SPAs for browser gameplay
  - `zorkweb.client/` - Zork One web interface
  - `planetfallweb.client/` - Planetfall web interface

## Technical Highlights

### Smart Repository Pattern
- All items/locations are singletons managed by Repository
- **Lazy loading** - items instantiated only when needed
- **No duplicates** - ensures game state consistency
- **Cross-location items** (like windows) maintain state

### AI-Enhanced Parsing
- **Hierarchical parsing**: System commands → Global commands → AI parsing
- **Context-aware**: AI gets location description for better understanding
- **Fallback strategy**: Simple regex first, then expensive AI calls
- **Logging integration** with CloudWatch for monitoring

### Light Source System
- **Complex visibility logic** - inventory, room, containers
- **Multiple light types** - constant, toggleable, containers
- **Critical for gameplay** - affects what actions are possible

### Movement System
- **Weight restrictions** per location (tight squeezes)
- **Dynamic generation** - 20% chance of AI-generated "can't go" messages
- **Custom failure messages** for specific blocked paths

### Conversation System
- **ICanBeTalkedTo interface** - NPCs and items can engage in AI-powered conversations
- **ConversationHandler** - Detects conversational input and routes to appropriate character
- **Multi-character support** - Automatically finds the target character based on noun matching
- **Context-aware responses** - Characters like Floyd use AI to respond naturally while maintaining personality
- **Dual-mode parsing** - ChatLambda determines if input is conversational or command-based
- **Floyd reaction faithful-divergence pattern**: `RespondToMultiNounInteraction(MultiNounIntent, IContext)`
  has **no `IGenerationClient`**, so a Floyd reaction triggered there can't call the LLM directly. The
  established pattern is to **queue it via `Floyd.CommentOnAction`**, which Floyd's `Act()` renders that
  turn with an object-aware prompt (a deliberate divergence from the original's single canned line, to keep
  Floyd's idle voice AI-generated). When a canned constant would place Floyd in the wrong context, author a
  context-specific constant (e.g. `ComputerBrokenFromPrintout` alongside `ComputerBroken` in
  `FloydConstants`) rather than reusing the original — reusing it would itself be a divergence.

### Multi-Sentence Command Support
- **Period-separated commands** - Players can chain actions: "take lamp. turn it on. go north"
- **Sequential processing** - Each sentence processed in order with state maintained between them
- **Smart interruption** - Stops processing if a command requires user input (save, disambiguation)
- **Individual responses** - Each command gets its own response, combined with double newlines

## Game Flow
1. **User input** → IntentParser → Intent object
2. **Intent routing** to appropriate engine (Move, Interaction, etc.)
3. **State changes** through Repository and Context
4. **Response generation** - static or AI-generated text
5. **Turn processing** - actors act, state updates

## Testing Strategy Learned
- **Focus on core functionality** over edge cases
- **Use real game objects** instead of complex mocks
- **Repository integration tests** work better than isolated unit tests
- **Avoid brittle random generation mocking**

## Key Patterns
- **Command Pattern**: Intents represent user actions
- **Strategy Pattern**: Different engines handle different intent types
- **Singleton Repository**: Central game state management
- **Factory Pattern**: Item and location creation
- **Template Method**: Base classes for items/locations with game-specific overrides

## Engine Port Anti-Patterns (recurring port divergences — probe for these)

Recurring ways the C# port unintentionally diverges from the original ZIL. Each is provable against the
original source (read-only — never copy/port ZIL; see the ZIL reference section). Watch for them when
adding/reviewing room and item handlers:

1. **Examine catch-all.** A room/item `RespondToSimpleInteraction` that ends in an *unconditional*
   `return new PositiveInteractionResult("<scenery>")` makes `examine <anything>` (an unrelated inventory
   item, an NPC) yield the room's scenery text. Highest-yield probe: in any room with an override, examine
   an unrelated held item or NPC — wrong output means an unconditional final return.
2. **Matching on command text instead of object state.** A multi-noun handler that fires on
   verb+noun+indirect+preposition without checking the object's *state* will re-run its success/failure
   branch when the object is absent or the action is already done (e.g. "lost the ladder forever" narrated
   with no ladder in scope, or re-placing a ladder duplicating it). Gate on state, not phrasing.
3. **One-shot flag coordination.** A daemon/per-turn path and an explicit-action path must share the
   *same* one-shot flag (e.g. `FloydHasExpressedConcern`), or they double-fire.
4. **Shared-instance scope corruption.** One object seeded into two locations gets its `CurrentLocation`
   overwritten by the later `Init()`, so scope checks reject it in the first room (see the Repository
   "shared-instance pitfall"). A force verb (`push`/`kick`/`shake`) on such an object hits
   `GetGeneratedNoMatchingVerbResponse`, which re-resolves via `Repository.GetItemInScope`; on a
   scope-rejected noun it short-circuits to `string.Empty` (a blank line) instead of the narrator. Fix:
   unhandled force verbs should fall through to the narrator in shared routing, not per-object.

   That narrator fallback only stops the blank line — the object is still out of scope, so
   `enter <door>`, `take`, and every other verb routed through `Repository.GetItemInScope` still find
   nothing, and a room that never seeded the object at all can resolve it from nowhere. The real fix is
   to **split identity and share state**: give each room its own object whose `CurrentLocation` is
   honest, and have it read/write the one flag the shared object used to hold. The elevator shafts are
   the worked example (issue #532, `Planetfall/Item/Kalamontee/Admin/ElevatorLandingDoor.cs`): three
   rooms, three door objects, one `IsOpen`. Doing this also retires the "answer for the door by hand"
   workaround such rooms accumulate, because each object's raw state is now its own room's truth.
   The dormitory bunks are the second (`DormBunk`, one per dorm, all getting the player into the one `Bed`).

**God-mode setup trap (white-box):** `god mode take <item>` / `go <place>`
(`GameEngine/StaticCommand/Implementation/GodModeProcessor.cs`) route through `Repository.LoadAllLocations`
/`LoadAllItems`, which **deliberately rebuild the Repository without `Init()`** (per issue #241). A side
effect is that Planetfall **Floyd resets to deactivated** and containers empty. After a god-mode grab,
re-check state and re-`activate floyd` before testing show/give/conversation behavior.

## Performance Considerations
- **AI calls are expensive** - cache when possible, use sparingly
- **Repository lazy loading** prevents memory bloat
- **Static analysis** preferred over AI for simple commands

## Games Implemented
- **Zork I**: Classic underground adventure, treasure hunting
- **Planetfall**: Space station survival/exploration
- **Extensible framework** for new games

This is a production-quality game engine that successfully combines classic text adventure mechanics with modern AI capabilities for enhanced natural language understanding and dynamic content generation.

## Recent Testing & Development Notes

### Comprehensive Test Coverage Achieved (667+ tests, 100% passing)
- **Context.cs**: 26 tests covering inventory, scoring, item searching, game state
- **IntentParser.cs**: 22 tests covering command parsing, AI integration, logging
- **SimpleInteractionEngine.cs**: 10 tests covering item interactions with real Repository
- **MoveEngine.cs**: Core movement logic, weight validation, failure scenarios
- **GiveSomethingToSomeoneDecisionEngine.cs**: 18 tests covering verb matching, noun ordering, item validation, NPC interactions
- **DynamoDb repositories**: 6 logic tests + 10 [Explicit] integration tests for AWS persistence
- **CloudWatch logging**: 13 tests covering serialization, correlation IDs, interface contracts

### Key Testing Insights
- **Real object integration** works better than complex mocking for this architecture
- **Repository pattern** makes testing more realistic - use actual game items in tests
- **Focus on core business logic** rather than edge cases with complex dependencies
- **AI integration testing** requires environment setup but validates critical paths

### Code Quality Observations
- **Excellent separation of concerns** - each engine handles specific intent types
- **Thoughtful error handling** - graceful degradation when AI services unavailable
- **Performance-conscious design** - AI calls only when simpler parsing fails
- **Extensible architecture** - new games can reuse entire engine infrastructure

### Design Philosophy
This project exemplifies **thoughtful AI integration** - using AI to enhance rather than replace carefully designed game mechanics. The hierarchical parsing approach (simple → complex → AI) shows understanding of both performance and user experience considerations.

The codebase demonstrates production-level C# development with proper dependency injection, logging, monitoring, and testing practices while maintaining the essential character of classic text adventures.

## AWS Lambda Integration & Deployment

### AWS Account & Credentials (IMPORTANT)
All ZorkAI AWS infrastructure lives in a **dedicated AWS account (`576431164672`, "Delve")** in region `us-east-1`. This includes:
- `ZorkStack-AspNetCoreFunction-*` (Zork One Lambda)
- `PlanetfallStack-AspNetCoreFunction-*` (Planetfall Lambda)
- `Floyd-LangGraphFunction-...-MySimpleLambda-*` (the Floyd/companion LangGraph lambda invoked by `ChatLambda/`)
- `ZorkReleaseNotes`

**The machine's default `~/.aws` credentials point at a DIFFERENT account and do not contain these resources.** The Lambda invocation code (`ChatLambda/ChatWithCompanion.cs`, `ChatLambda/ParseConversation.cs`) calls Floyd by its bare function name, which resolves to whatever account the active credentials belong to. Running under the wrong (default) account therefore fails with:
`Function not found: arn:aws:lambda:us-east-1:<wrong-account>:function:Floyd-...`
This is an account/credentials problem, **not** a wrong function name — the hardcoded Floyd function name is correct.

Note: the **deployed** lambdas run *inside* the Delve account, so production is unaffected — the bare function name resolves to the correct (in-account) Floyd. The mismatch only bites when running locally (e.g. the `[Explicit]` integration tests in `IntegrationTests/ChatWithFloydTests.cs`), where the SDK falls back to the machine's default credential chain.

A named `delve` AWS profile is configured in `~/.aws/credentials` / `~/.aws/config` (alongside, and without disturbing, `[default]`). Nothing in the repository selects it: run the AWS-touching tests with `AWS_PROFILE=delve` set (in Rider, in the run configuration's environment), or with `AWS_ACCESS_KEY_ID`, `AWS_SECRET_ACCESS_KEY` and `AWS_REGION=us-east-1` for the Delve account. (This section used to describe an `IntegrationTests/AwsProfileSetup.cs` that set the profile for the whole assembly; no such file has ever been in the repository.) Verify the account with `aws sts get-caller-identity --profile delve` (expect `576431164672`).

### Lambda Project Structure (`Lambda/src/Lambda/`)
- **ZorkOneController.cs**: RESTful API endpoints for game interaction
  - `POST /` - Main game interaction endpoint
  - `GET /` - Session restoration and game history
  - `POST /restoreGame` - Load saved games
  - `POST /saveGame` - Persist game state
  - `GET /saveGame` - List all saved games
- **LambdaEntryPoint.cs**: AWS Lambda function entry point extending `APIGatewayProxyFunction`
- **Startup.cs**: ASP.NET Core configuration for Lambda deployment

### Web API Design Patterns
- **Base64 encoding** for game state serialization/deserialization
- **Session management** with DynamoDB integration for state persistence
- **Error handling** with meaningful HTTP status codes and messages
- **AI integration** for enhanced narrative responses during save/restore operations

### Lambda Testing Strategy (26 comprehensive tests)
- **Controller testing** with full dependency injection mocking
- **Request/Response model validation** ensuring correct parameter ordering
- **Session repository integration** testing state persistence workflows
- **AWS service mocking** for offline development and testing
- **Parameter validation** - critical for API contract correctness

### Key Lambda Implementation Insights
- **Constructor parameter ordering** is critical for record types - easy source of bugs
- **Mock setup completeness** - all repository methods must be properly configured
- **State management complexity** - games maintain rich state requiring careful serialization
- **AI integration consistency** - same generation patterns used in console and web versions

### API Architecture Benefits
- **Stateless design** - each request contains full context needed
- **Scalable deployment** - Lambda auto-scaling handles traffic spikes
- **Cost-effective** - pay-per-request model ideal for text adventures
- **Multi-channel support** - same engine serves console, web, and API consumers

### Production Deployment Considerations
- **Session state size** - Base64 encoding adds ~33% overhead to serialized game state
- **AI service timeouts** - generation requests need proper timeout handling
- **DynamoDB performance** - session retrieval patterns optimized for single-table design
- **Error resilience** - graceful degradation when AI services unavailable

This Lambda integration demonstrates how the core game engine's excellent architecture enables seamless deployment across multiple platforms while maintaining consistent gameplay experience and leveraging cloud services for scalability and persistence.

## Development Best Practices for This Codebase

### Testing Philosophy
- **Use real Repository objects** in tests rather than mocking - the Repository pattern works better with integration-style testing
- **Load items into Repository first**: Call `Repository.GetItem<ItemType>()` before testing to ensure items are available for lookups
- **Test core business logic** rather than focusing on edge cases with complex dependencies
- **AI integration tests** require environment setup but validate critical user experience paths
- **All tests must be deterministic** - never allow randomness in unit tests
- **Always mock IRandomChooser** - see Randomness Pattern section below
- **Nested TestFixtures** - organize tests by method/scenario for better readability and maintainability

### Working with the Repository Pattern
- Items and locations are singletons - calling `Repository.GetItem<Lamp>()` always returns the same instance
- **Lazy loading**: Items are only created when first requested, improving memory efficiency
- **State consistency**: Since items are singletons, state changes persist across the entire game session
- Use `Repository.GetItem<T>()` and `Repository.GetLocation<T>()` to access game objects
- **Critical**: Always call `Repository.Reset()` in test `[SetUp]` to ensure clean state between tests
- **Item lookups**: `Repository.GetItem(string noun)` searches all loaded items by their `NounsForMatching` property
- **An item's `Name` says which item it is** (`GameEngine/Item/OwnName`): the first noun, unless another kind of item
  in the game answers to it too; then the first noun of its own that still says what it is ("old battery", "id card",
  "brass lantern"). Lists ("old battery: Dropped"), the inventory, Jev's object descriptions, and the last thing taken
  or dropped (`LastNoun`) all use it. Where a noun has to pick out one item, use `OwnName.NounFor(item)`, not
  `NounsForMatching.First()`, which two items can share.
- **Shared-instance pitfall — re-seeding overwrites `CurrentLocation`**: a single item instance placed
  into two locations has its `CurrentLocation` overwritten by whichever location's `Init()` runs **last**
  (e.g. `BulkheadDoor` lives in both `DeckNine` and `EscapePod`; the pod loads after Deck Nine, so the
  door's `CurrentLocation` becomes the pod). Scope checks (`Repository.GetItemInScope`) then reject the
  object in the *earlier* room. Watch `Init()` order when wiring a shared door/object across rooms; if a
  force verb on such an object yields a blank line, this scope rejection is the usual cause.
- **One world per process — web hosts serialize game requests**: `Repository` is static, so every engine in
  a process shares one world. AWS Lambda sends an instance one request at a time; a Kestrel host (the
  docker-compose backends, `dotnet run`) does not, so every backend Startup takes
  `GameEngine/Web/GameWorldLock` around each controller request (middleware between `UseRouting` and
  `UseEndpoints`), from building the engine to writing the response. Work that never touches the world
  (narration, listing/deleting saved games) lives on separate controllers marked `[DoesNotUseTheGameWorld]`,
  which skip the lock and must never take an `IGameEngine` (`GameWorldLockTests` checks), so a slow voice
  call cannot hold up a turn. A new game backend must do the same,
  and anything else that builds an engine or touches the Repository in a host (e.g.
  `GameEngineInitializer`) must run inside `GameWorldLock.RunExclusiveAsync`. Without it, concurrent
  sessions crash building the world ("An item with the same key has already been added") or save and
  report each other's world. Proof: `UnitTests/SelfHosted/ConcurrentGameRequestsTests`.

### Words the games treat as one (`Model/Vocabulary.cs`)
- Every verb and preposition match (`SimpleIntent.MatchVerb`, `MultiNounIntent.MatchVerb`/`MatchPreposition`/`Match`)
  goes through `Vocabulary`: a handler names one word of a group ("tie", "in") and answers to all of it ("fasten",
  "into"). The groups restate the originals' `SYNONYM` declarations. To teach the game a synonym, add it to its
  group; never to a handler. A handler that switches on the verb reads it with `Vocabulary.VerbAsRead`. Never compare
  `action.Verb` or `action.Preposition` to a string directly.
- **Going somewhere, whatever the parser called it**: `GameEngine/IntentEngine/WayThrough` reads an act ("climb
  through the window", "use the door") as going to the one exit it names, after the room and the objects have had
  their say. `SubLocations` answers what the player is sitting in and what here can be boarded, for commands that
  name nothing ("get out", "hop in"). Do not add phrase lists to rooms for these.

### Randomness Pattern (IRandomChooser)
- **Never use `Random` directly** in game code - always use `IRandomChooser` interface
- **Interface location**: `Model/Interface/IRandomChooser.cs`
- **Production implementation**: `GameEngine/RandomChooser.cs`
- **Available methods**:
  - `Choose<T>(List<T> items)` - select random item from list
  - `RollDice(int sides)` - returns 1 to sides (inclusive)
  - `RollDiceSuccess(int sides)` - returns true if roll equals 1
- **Adding randomness to a class**:
  ```csharp
  [UsedImplicitly] [JsonIgnore]
  public IRandomChooser Chooser { get; set; } = new RandomChooser();
  ```
- **Mocking in tests** (required for all tests with randomness):
  ```csharp
  var mockChooser = new Mock<IRandomChooser>();
  mockChooser.Setup(r => r.RollDice(100)).Returns(1); // Force specific outcome
  mockChooser.Setup(r => r.Choose(It.IsAny<List<string>>())).Returns("specific item");
  GetItem<MyItem>().Chooser = mockChooser.Object;
  ```
- **Examples**: See `Laser.cs`, `Floyd.cs`, `SleepEngine.cs` for usage patterns
- **Known violations to fix when touched**: a few classes still `new Random()` directly instead of the
  injected `Chooser` — `Planetfall/Location/Feinstein/BlatherLocation.cs` (`RandomBlatherBlock()`),
  `ZorkOne/Location/ForestLocation/ForestPath.cs`, `ZorkOne/Location/UpATree.cs`. These make their
  randomness untestable; refactor to `Chooser` (and mock it) when modifying them.
  (`Planetfall/Item/Feinstein/Ambassador.cs` was converted in PR #384.)

### AI Integration Guidelines  
- **Hierarchical parsing**: Try simple pattern matching first, then fall back to expensive AI calls
- **Context matters**: AI parsers receive location descriptions to better understand commands
- **Performance**: Cache AI responses when possible, avoid unnecessary API calls
- **Graceful degradation**: System should work even when AI services are unavailable

### Testing AWS Components (DynamoDb, CloudWatch)
- **Production architecture**: DynamoDbRepositoryBase and CloudWatchLogger create AWS clients directly (not injected)
- **Testing approach**: Test pure logic (GUID generation, data formatting, serialization) without AWS calls
- **Integration tests**: Mark tests requiring AWS credentials with `[Explicit("Requires AWS credentials - Integration test")]`
- **Interface testing**: Production code uses interfaces (ICloudWatchLogger, ISavedGameRepository), test via interface contracts
- **Logic tests**: Focus on testable aspects - date/time conversion, tuple parsing, JSON serialization, string formatting
- Full integration tests exist in IntegrationTests/ project but are marked [Explicit] to prevent CI/CD failures

### Common API Gotchas
- **HasItem<T>()**: Generic method, not `HasItem(IItem item)` - use `troll.HasItem<BloodyAxe>()`
- **Context.Take(IItem)**: Returns void, not bool - don't try to verify return value
- **Context.RemoveItem()**: May be called instead of Take() in some interactions
- **MultiNounIntent.Preposition**: Required property - must be set in initializers
- **ICanContainItems**: Context implements this for RemoveItem() behavior - mock with `mockContext.As<ICanContainItems>()`

### Adding New Tests
1. Follow nested TestFixture pattern for organization (see GiveSomethingToSomeoneDecisionEngineTests.cs)
2. Use FluentAssertions for readable assertions (`.Should().Be()`, `.Should().Contain()`)
3. Name tests with Should_ExpectedBehavior_When_Condition format
4. Always include SetUp/TearDown with Repository.Reset()
5. Test happy path first, then edge cases, then error scenarios

---

## How-To Guides: Practical Development

### Adding a New Item

Items are the building blocks of the game world. Follow these steps to add a new item:

**1. Create the Item Class**

```csharp
// Location: ZorkOne/Item/MagicRing.cs (or appropriate game folder)
using GameEngine.Item;
using Model.Interface;
using Model.Item;

namespace ZorkOne.Item;

public class MagicRing : ItemBase, ICanBeTakenAndDropped, ICanBeExamined, ICanBeTurnedOn
{
    // Required: Define how players refer to this item
    public override string[] NounsForMatching => ["ring", "magic ring", "gold ring", "jewelry"];

    // Required: Size affects weight restrictions (1-10 typical range)
    public override int Size => 1;

    // ICanBeTakenAndDropped: Description when on ground
    string ICanBeTakenAndDropped.OnTheGroundDescription(ILocation currentLocation)
    {
        return "A gold ring with mystical engravings lies here. ";
    }

    // ICanBeExamined: Description when examined
    string ICanBeExamined.ExaminationDescription =>
        "The ring glows faintly with an inner light. Ancient runes are carved along its band. ";

    // ICanBeTurnedOn: What happens when activated
    public bool IsOn { get; set; }

    public string OnBeingTurnedOn(IContext context)
    {
        IsOn = true;
        return "The ring begins to glow brightly! ";
    }

    public string OnBeingTurnedOff(IContext context)
    {
        IsOn = false;
        return "The ring's glow fades. ";
    }
}
```

**2. Common Item Interfaces**

Choose interfaces based on item behavior:

- **ICanBeTakenAndDropped** - Portable items (most items)
  - Required: `OnTheGroundDescription(ILocation)` - description when on floor

- **ICanBeExamined** - Items that can be examined
  - Required: `ExaminationDescription` - detailed description

- **ICanBeOpened** - Containers, doors
  - Required: `IsOpen`, `OnBeingOpened(IContext)`

- **ICanBeTurnedOn/Off** - Toggleable items (lamps, machines)
  - Required: `IsOn`, `OnBeingTurnedOn(IContext)`, `OnBeingTurnedOff(IContext)`

- **ILightSource** - Provides illumination in dark areas
  - Required: `IsOn`, `IsLit`, `LightSourceDescription`

- **ICanBeEaten** - Consumable food items
  - Required: `OnEating(IContext)` - returns message, removes item from game

- **ICanBeRead** - Readable items (books, notes)
  - Required: `ReadDescription` - text content

**3. Place Item in Starting Location**

```csharp
// In your game's initialization (e.g., ZorkOne/ZorkI.cs or location class)
var treasureRoom = Repository.GetLocation<TreasureRoom>();
var ring = Repository.GetItem<MagicRing>();
treasureRoom.ItemPlacedHere(ring);
```

**4. Add Custom Behavior (Optional)**

For complex interactions, create an item processor:

```csharp
// GameEngine/Item/ItemProcessor/WearRingProcessor.cs
public class WearRingProcessor : IInteractionProcessor
{
    public Task<InteractionResult?> Process(SimpleIntent action, IContext context,
        IGenerationClient client)
    {
        if (!action.MatchVerb(["wear", "put on"]))
            return Task.FromResult<InteractionResult?>(null);

        var ring = Repository.GetItem<MagicRing>();
        if (!context.Items.Contains(ring))
            return Task.FromResult<InteractionResult?>(
                new PositiveInteractionResult("You don't have the ring! "));

        // Custom wearing logic
        return Task.FromResult<InteractionResult?>(
            new PositiveInteractionResult("You slip the ring onto your finger. It fits perfectly! "));
    }
}
```

**5. Examples to Study**

- **Simple portable**: `ZorkOne/Item/Lunch.cs` - basic item with eating
- **Container**: `ZorkOne/Item/TrophyCase.cs` - holds other items
- **Light source**: `ZorkOne/Item/Lamp.cs` - provides light, can be turned on/off
- **Complex NPC**: `ZorkOne/Item/Troll.cs` - combat, item acceptance, turn-based behavior

---

### Adding a New Command/Verb

Commands allow players to interact with the game world. Here's how to add new verbs:

**1. Add Verb to Verb Collections**

```csharp
// Model/Verbs.cs
public static class Verbs
{
    // Add new verb array or extend existing one
    public static readonly string[] WearVerbs = ["wear", "put on", "don"];
    public static readonly string[] RemoveVerbs = ["remove", "take off", "doff"];

    // Or extend existing array
    public static readonly string[] UseVerbs =
        ["use", "apply", "activate", "press", "push", "wield"]; // added "wield"
}
```

**2. Create a Command Processor**

For **global commands** (work anywhere):

```csharp
// GameEngine/StaticCommand/Implementation/InventoryProcessor.cs
public class InventoryProcessor : IStaticCommandProcessor
{
    public Task<string?> Process(string? input, IContext context, IGenerationClient client)
    {
        // Match command variations
        if (input is null || !input.Trim().Equals("inventory", StringComparison.OrdinalIgnoreCase)
            && !input.Trim().Equals("i", StringComparison.OrdinalIgnoreCase))
            return Task.FromResult<string?>(null);

        // Implement logic
        if (!context.Items.Any())
            return Task.FromResult<string?>("You are empty-handed. ");

        var itemList = string.Join(", ", context.Items.Select(i => i.NounsForMatching[0]));
        return Task.FromResult<string?>($"You are carrying: {itemList}. ");
    }
}
```

For **item-specific commands**:

```csharp
// GameEngine/Item/ItemProcessor/ClimbProcessor.cs
public class ClimbProcessor : IInteractionProcessor
{
    public Task<InteractionResult?> Process(SimpleIntent action, IContext context,
        IGenerationClient client)
    {
        if (!action.MatchVerb(["climb", "scale", "ascend"]))
            return Task.FromResult<InteractionResult?>(null);

        // Check if item can be climbed
        var item = Repository.GetItem(action.Noun);
        if (item is not IClimbable climbable)
            return Task.FromResult<InteractionResult?>(
                new PositiveInteractionResult("You can't climb that! "));

        return Task.FromResult<InteractionResult?>(climbable.OnBeingClimbed(context));
    }
}
```

**3. Register the Processor**

Add to appropriate engine in `GameEngine/GameEngine.cs` initialization:

```csharp
// For global commands
_staticCommands.Add(new InventoryProcessor());

// For item interactions
_itemProcessorFactory.RegisterProcessor(new ClimbProcessor());
```

**4. Test the Command**

```csharp
[Test]
public async Task Should_ShowInventory_When_CommandIsI()
{
    Repository.Reset();
    var context = new Context();
    var sword = Repository.GetItem<Sword>();
    context.Items.Add(sword);

    var processor = new InventoryProcessor();
    var result = await processor.Process("i", context, null);

    result.Should().Contain("sword");
}
```

**Examples to Study:**
- **Simple command**: `GameEngine/StaticCommand/Implementation/ScoreProcessor.cs`
- **Complex command**: `GameEngine/StaticCommand/Implementation/GodModeProcessor.cs`
- **Item processor**: `GameEngine/Item/ItemProcessor/TakeProcessor.cs`

---

### Adding a New NPC (Non-Player Character)

NPCs add life to the game world. They can move, fight, hold conversations, and respond to player actions.

**1. Create the NPC Class**

```csharp
// ZorkOne/Item/Wizard.cs
using GameEngine.IntentEngine;
using GameEngine.Item;
using Model.AIGeneration;
using Model.Intent;
using Model.Interface;

namespace ZorkOne.Item;

public class Wizard : ContainerBase,
    ICanBeExamined,
    ITurnBasedActor,
    ICanBeGivenThings,
    ICanBeAttacked,
    ICanHaveConversation
{
    // Identity
    public override string[] NounsForMatching => ["wizard", "mage", "old man"];

    // State tracking
    public bool IsHostile { get; set; }
    public int HitPoints { get; set; } = 10;
    public bool HasSpokenToPlayer { get; set; }

    // Decision engine for accepting items
    private readonly GiveSomethingToSomeoneDecisionEngine<Wizard> _giveEngine = new();

    // Description
    string ICanBeExamined.ExaminationDescription =>
        IsHostile
            ? "An angry wizard glares at you with glowing eyes! "
            : "A kindly old wizard smiles at you. ";

    // Turn-based behavior (called each game turn)
    public Task<string> Act(IContext context, IGenerationClient client)
    {
        if (HitPoints <= 0)
            return Task.FromResult(string.Empty);

        // NPC logic here
        if (IsHostile && context.CurrentLocation == CurrentLocation)
        {
            return Task.FromResult("The wizard waves his wand menacingly! ");
        }

        return Task.FromResult(string.Empty);
    }

    // Item acceptance
    InteractionResult ICanBeGivenThings.OfferThisThing(IItem item, IContext context)
    {
        // Accept spell books, reject everything else
        if (item is SpellBook)
        {
            context.RemoveItem(item);
            ItemPlacedHere(item);
            IsHostile = false;
            return new PositiveInteractionResult(
                "The wizard accepts the book gratefully. \"Thank you, traveler!\" ");
        }

        IsHostile = true;
        return new PositiveInteractionResult(
            "The wizard rejects your offering and becomes angry! ");
    }

    // Combat
    public InteractionResult OnBeingAttacked(IItem weapon, IContext context)
    {
        HitPoints -= 2;

        if (HitPoints <= 0)
        {
            CurrentLocation?.RemoveItem(this);
            return new PositiveInteractionResult(
                "The wizard collapses in defeat and vanishes in a puff of smoke! ");
        }

        IsHostile = true;
        return new PositiveInteractionResult(
            "You strike the wizard! He retaliates with a spell! ");
    }

    // Multi-noun interaction handling
    public override async Task<InteractionResult> RespondToMultiNounInteraction(
        MultiNounIntent action, IContext context, IGenerationClient client)
    {
        // Handle "give X to wizard"
        var giveResult = _giveEngine.AreWeGivingSomethingToSomeone(action, this, context);
        if (giveResult is not null)
            return giveResult;

        return await base.RespondToMultiNounInteraction(action, context, client);
    }
}
```

**2. NPC Behavior Patterns**

- **Stationary NPC**: Just implement interfaces, don't move
- **Wandering NPC**: Override `Act()` to change `CurrentLocation` randomly
- **Following NPC**: Track player location in `Act()`, see `Floyd.cs:56-85`
- **Aggressive NPC**: Attack player in `Act()` when in same room, see `Troll.cs:43-67`

**3. Dialogue System (Optional)**

```csharp
// Implement ICanHaveConversation
public string? ParseConversation(string conversation, IContext context,
    IGenerationClient generationClient)
{
    // Simple keyword matching
    if (conversation.Contains("spell", StringComparison.OrdinalIgnoreCase))
        return "I know many spells. Which would you like to learn? ";

    if (conversation.Contains("help", StringComparison.OrdinalIgnoreCase))
        return "I can teach you magic, but you must prove yourself worthy. ";

    // Use AI for open-ended conversation
    return generationClient.GenerateCompanionSpeech(
        companionName: "Wizard",
        companionDescription: "A wise old wizard",
        playerStatement: conversation,
        context: context
    );
}
```

**4. Place NPC in World**

```csharp
var towerTop = Repository.GetLocation<TowerTop>();
var wizard = Repository.GetItem<Wizard>();
towerTop.ItemPlacedHere(wizard);

// Add to actor list for turn processing
context.Actors.Add(wizard);
```

**Examples to Study:**
- **Simple NPC**: `ZorkOne/Item/Cyclops.cs` - stationary, accepts food
- **Combat NPC**: `ZorkOne/Item/Troll.cs` - guards passage, can be defeated
- **Companion NPC**: `Planetfall/Item/Kalamontee/Mech/FloydPart/Floyd.cs` - follows player, has dialogue, complex behavior

---

### Adding a New Location

Locations are the rooms and areas players explore.

**1. Create the Location Class**

```csharp
// ZorkOne/Location/MysticGrove.cs
using GameEngine.Location;
using Model.Interface;
using Model.Movement;

namespace ZorkOne.Location;

public class MysticGrove : LocationBase
{
    // Required: Location name (shown to player)
    public override string Name => "Mystic Grove";

    // Required: Description (shown on entry and with "look")
    public override string Description =>
        "You are in a clearing surrounded by ancient trees. " +
        "Mystical energy fills the air. The trees seem to whisper secrets. ";

    // Optional: Map grouping for multi-area games
    public override string GetMapName() => "Forest";

    // Optional: Custom behaviors
    public override bool IsLit => true; // Always lit (has ambient light)

    // Define exits (return null for blocked directions)
    protected override ILocation? GetNorth() => Repository.GetLocation<DarkForest>();
    protected override ILocation? GetSouth() => Repository.GetLocation<ForestPath>();
    protected override ILocation? GetEast() => null; // Dense trees
    protected override ILocation? GetWest() => null; // Dense trees

    // Optional: Entry restrictions
    public override string? BeforeEnterLocation(IContext context, ILocation previousLocation)
    {
        // Check for required item
        var talisman = Repository.GetItem<MagicTalisman>();
        if (!context.Items.Contains(talisman))
            return "A magical barrier prevents your entry! ";

        return null; // null = allow entry
    }

    // Optional: Custom movement messages
    public override string? GetCantGoThatWayMessage(Direction direction, IContext context,
        IGenerationClient? generationClient)
    {
        if (direction is Direction.E or Direction.W)
            return "The ancient trees block your path with their gnarled branches. ";

        return base.GetCantGoThatWayMessage(direction, context, generationClient);
    }
}
```

**2. Special Location Features**

**Dark Location** (requires light source):
```csharp
public override bool IsLit => false; // Player needs lamp/torch

public override string DarknessDescription =>
    "It is pitch black. You are likely to be eaten by a grue. ";
```

**Weighted Location** (size restrictions):
```csharp
public override int WeightLimit => 5; // Only small items fit

public override string GetCantCarryThatMuchMessage(IItem item)
{
    return $"The {item.NounsForMatching[0]} won't fit through the narrow passage! ";
}
```

**SubLocation** (on/in things):
```csharp
// For "get in boat" scenarios
public class InsideBoat : LocationBase, ISubLocation
{
    public ILocation ParentLocation => Repository.GetLocation<LakeShore>();

    public override string Name => "Inside Boat";
    public override string Description => "You are sitting in a small boat. ";
}
```

**3. Connect to Existing Locations**

Update adjacent locations to point back:

```csharp
// In ForestPath.cs
protected override ILocation? GetNorth() => Repository.GetLocation<MysticGrove>();
```

**4. Initialize with Items**

```csharp
// In game initialization
var grove = Repository.GetLocation<MysticGrove>();
var staff = Repository.GetItem<MagicStaff>();
var potion = Repository.GetItem<HealingPotion>();

grove.ItemPlacedHere(staff);
grove.ItemPlacedHere(potion);
```

**Examples to Study:**
- **Simple room**: `ZorkOne/Location/WestOfHouse.cs` - basic location with exits
- **Complex room**: `ZorkOne/Location/TrollRoom.cs` - NPC guarding, conditional exits
- **Dark room**: `ZorkOne/Location/MineEntrance.cs` - requires light source
- **Puzzle room**: `ZorkOne/Location/RoundRoom.cs` - special mechanics

---

### Adding Custom Item Interactions

For specialized item behaviors, create interaction processors:

**1. Create Processor Class**

```csharp
// GameEngine/Item/ItemProcessor/PolishProcessor.cs
public class PolishProcessor : IInteractionProcessor
{
    public Task<InteractionResult?> Process(SimpleIntent action, IContext context,
        IGenerationClient client)
    {
        // Only handle "polish" verb
        if (!action.MatchVerb(["polish", "shine", "clean", "rub"]))
            return Task.FromResult<InteractionResult?>(null);

        var item = Repository.GetItem(action.Noun);

        // Only specific items can be polished
        if (item is MagicRing ring)
        {
            if (!context.Items.Contains(ring))
                return Task.FromResult<InteractionResult?>(
                    new PositiveInteractionResult("You don't have the ring! "));

            return Task.FromResult<InteractionResult?>(
                new PositiveInteractionResult(
                    "You polish the ring. It glows more brightly than before! "));
        }

        // Default response for non-polishable items
        return Task.FromResult<InteractionResult?>(
            new PositiveInteractionResult("That doesn't need polishing. "));
    }
}
```

**2. Register Processor**

```csharp
// In ItemProcessorFactory or engine initialization
_processors.Add(new PolishProcessor());
```

**Examples to Study:**
- **Simple processor**: `GameEngine/Item/ItemProcessor/SmellInteractionProcessor.cs`
- **Complex processor**: `GameEngine/Item/ItemProcessor/ClothingOnAndOffProcessor.cs`
- **Multi-item processor**: `GameEngine/IntentEngine/GiveSomethingToSomeoneDecisionEngine.cs`

---

### Quick Reference: Common Tasks

| Task | File Location | Key Method/Property |
|------|---------------|---------------------|
| Add item noun | Item class | `NounsForMatching` override |
| Make item portable | Item class | Implement `ICanBeTakenAndDropped` |
| Add item description | Item class | Implement `ICanBeExamined` |
| Make item light source | Item class | Implement `ILightSource` |
| Add NPC behavior | NPC class | Implement `ITurnBasedActor.Act()` |
| Add dialogue | NPC class | Implement `ICanHaveConversation` |
| Create location | Location class | Inherit `LocationBase`, override exits |
| Block direction | Location class | Return `null` from `GetNorth()` etc |
| Require light | Location class | `IsLit => false` |
| Add verb synonym | `Model/Verbs.cs` | Add to appropriate array |
| Create command | `StaticCommand/Implementation/` | Implement `IStaticCommandProcessor` |
| Custom interaction | `Item/ItemProcessor/` | Implement `IInteractionProcessor` |

---

### Adding New Games
1. Create game-specific folder under solution (following ZorkOne/Planetfall pattern)
2. Implement game-specific items/locations inheriting from base classes
3. Create corresponding test project
4. Add Lambda deployment if needed
5. Web client can reuse core engine through API calls