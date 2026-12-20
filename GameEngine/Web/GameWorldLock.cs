namespace GameEngine.Web;

/// <summary>
///     Lets one game request at a time use the game world in this process.
///     <para>
///     <b>Why.</b> The game world is <see cref="Repository" />, and <see cref="Repository" /> is static:
///     every item and location lives in two process-wide dictionaries. Every request builds its own
///     engine, and that engine resets those dictionaries as it is constructed, swaps them for the
///     session's saved world in <c>RestoreGame</c>, reads and writes them throughout the turn - across
///     awaits on the AI parser and the narrator - and snapshots them in <c>SaveGame</c>. Two requests
///     in flight at once therefore share one world. Four Zork sessions started together crashed while
///     building it ("An item with the same key has already been added"), and one session's turn could
///     be saved, or reported, with another session's world in it: Planetfall's and Stationfall's clock
///     lives on the chronometer in the Repository, so a player was shown another player's time.
///     </para>
///     <para>
///     AWS Lambda never sees this, because it gives an instance one request at a time. A Kestrel host
///     (the self-hosted docker-compose backends, or <c>dotnet run</c> of any Lambda project, in either
///     storage mode) serves requests concurrently. Holding this lock for the whole of every game request
///     gives every host the concurrency model the engine was written for. Under Lambda it is never
///     contended, so it is free there, which is why the backends take it unconditionally rather than
///     only when <see cref="SelfHostedMode" /> is on.
///     </para>
///     <para>
///     <b>The whole request</b>, not just the action body: the engine is a constructor argument of every
///     game controller, and constructing it is the first thing that writes to the Repository. Each
///     backend's Startup takes the lock in middleware between routing and the endpoint, for controller
///     endpoints only, so it covers controller activation, the action and response serialization, and
///     the "/" health check never queues behind a slow turn.
///     </para>
///     <para>
///     <b>Not for work that never touches the world.</b> Narration (seconds on the voice provider, asked
///     for after every response) and listing or deleting saved games live on controllers marked
///     <see cref="DoesNotUseTheGameWorldAttribute" />, which take no engine and skip the lock, so they never
///     hold up a turn.
///     </para>
///     <para>
///     <b>Static on purpose.</b> Its scope has to be the scope of what it protects, and the Repository
///     belongs to the process, not to a host or a DI container: two hosts in one process (as in the
///     tests) share one world, so they must share one lock.
///     </para>
///     <para>
///     <b>The cost</b> is that turns from different players queue: a slow model call in one player's turn
///     delays the next player's. Making the Repository per-engine would remove that, at the price of
///     threading an instance through every item, location and processor of every game.
///     </para>
/// </summary>
public static class GameWorldLock
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private static readonly object WaitingLock = new();
    private static readonly List<(int Count, TaskCompletionSource Reached)> WaitingWatchers = [];
    private static int _waiting;

    /// <summary>
    ///     How many callers are queued for the lock right now: found it taken and are waiting their turn.
    ///     A caller that finds it free takes it at once and is never counted. For tests and diagnostics.
    /// </summary>
    internal static int Waiting
    {
        get
        {
            lock (WaitingLock)
            {
                return _waiting;
            }
        }
    }

    /// <summary>Whether a request is using the world right now. For tests and diagnostics.</summary>
    internal static bool IsHeld => Gate.CurrentCount == 0;

    /// <summary>
    ///     Completes once at least <paramref name="count" /> callers are queued (at once, if they already
    ///     are), so a test can wait for a request to reach the lock without polling a clock.
    /// </summary>
    internal static Task WhenWaiting(int count)
    {
        lock (WaitingLock)
        {
            if (_waiting >= count)
                return Task.CompletedTask;

            var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            WaitingWatchers.Add((count, reached));
            return reached.Task;
        }
    }

    private static void ChangeWaiting(int by)
    {
        lock (WaitingLock)
        {
            _waiting += by;
            WaitingWatchers.RemoveAll(watcher =>
            {
                if (_waiting < watcher.Count)
                    return false;

                watcher.Reached.TrySetResult();
                return true;
            });
        }
    }

    /// <summary>
    ///     Runs <paramref name="work" /> once no other game request is using the world, and keeps every
    ///     other one out until it has finished.
    /// </summary>
    /// <param name="work">Everything the request does with the engine, from building it onwards.</param>
    /// <param name="cancellationToken">
    ///     Stops waiting, typically because the client went away while queued. Never cancels
    ///     <paramref name="work" /> once it has the lock.
    /// </param>
    public static async Task RunExclusiveAsync(Func<Task> work, CancellationToken cancellationToken = default)
    {
        // Free: take it now, without counting as queued. Throws, like WaitAsync, if the caller has already
        // gone away.
        if (!Gate.Wait(0, cancellationToken))
        {
            ChangeWaiting(+1);
            try
            {
                await Gate.WaitAsync(cancellationToken);
            }
            finally
            {
                ChangeWaiting(-1);
            }
        }

        try
        {
            await work();
        }
        finally
        {
            Gate.Release();
        }
    }
}
