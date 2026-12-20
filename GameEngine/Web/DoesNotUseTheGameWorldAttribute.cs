namespace GameEngine.Web;

/// <summary>
///     Marks a game backend controller whose requests skip <see cref="GameWorldLock" />, because nothing it
///     does touches the game world: narrating a response, listing or deleting saved games.
///     <para>
///     <b>Why it matters.</b> The lock makes every game request in the process wait its turn, so anything
///     slow done under it delays every player. Narration waits seconds on the voice provider, and the web
///     client asks for it right after every response, so under the lock each narration held up the
///     player's next turn and everyone else's.
///     </para>
///     <para>
///     <b>The rule.</b> A controller marked with this must not take an <c>IGameEngine</c>, in its
///     constructor or in any action. Building an engine writes the world (its constructor resets the
///     Repository), and MVC builds a controller's dependencies before the action runs, so one engine
///     parameter would put an unlocked write into every request the controller serves. That is why this
///     goes on a controller and not on an action: an action of a controller that takes an engine already
///     built one by the time it runs. <c>GameWorldLockTests</c> checks the rule for every backend.
///     </para>
///     <para>
///     Anything not marked is locked. Forgetting this attribute costs speed; adding it wrongly costs
///     another player's game, so add it only to a controller that has no reason ever to need the world.
///     </para>
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class DoesNotUseTheGameWorldAttribute : Attribute
{
}
