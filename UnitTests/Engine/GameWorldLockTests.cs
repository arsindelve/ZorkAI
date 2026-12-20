using System.Reflection;
using GameEngine.Web;
using Microsoft.AspNetCore.Mvc;
using Model.Interface;

namespace UnitTests.Engine;

/// <summary>
///     The process-wide lock that keeps concurrent game requests out of the shared, static game world
///     (<see cref="GameEngine.Repository" />). The end-to-end proof that the backends take it is
///     <c>SelfHosted/ConcurrentGameRequestsTests</c>; these pin down the lock itself, in particular that a
///     request that throws, or a client that leaves while queued, can never wedge every later request.
///     <para>
///     The lock is static, so every test lets go of everything it took, even when an assertion fails.
///     </para>
/// </summary>
[TestFixture]
public class GameWorldLockTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private static readonly Assembly[] Backends =
    [
        typeof(global::Lambda.Startup).Assembly,
        typeof(global::Planetfall_Lambda.Startup).Assembly,
        typeof(global::Stationfall_Lambda.Startup).Assembly,
        typeof(global::EscapeRoom_Lambda.Startup).Assembly
    ];

    /// <summary>
    ///     A controller marked <see cref="DoesNotUseTheGameWorldAttribute" /> skips the lock, so it must never
    ///     build an engine: building one resets the shared world, and MVC builds a controller's dependencies
    ///     before any action runs. One engine parameter would let every request it serves write the world
    ///     while another player's turn is using it.
    /// </summary>
    [Test]
    public void Should_NeverLetAControllerThatSkipsTheLockTakeAnEngine()
    {
        var skipping = Backends
            .SelectMany(backend => backend.GetTypes())
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type)
                           && type.GetCustomAttribute<DoesNotUseTheGameWorldAttribute>() is not null)
            .ToList();

        skipping.Should().NotBeEmpty("narration and the saved-game list skip the lock in every backend");

        foreach (var controller in skipping)
        {
            var parameters = controller.GetConstructors()
                .SelectMany(constructor => constructor.GetParameters())
                .Concat(controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .SelectMany(action => action.GetParameters()));

            parameters.Should().NotContain(parameter => typeof(IGameEngine).IsAssignableFrom(parameter.ParameterType),
                $"{controller.Name} skips the game-world lock, so it must not build an engine");
        }
    }

    [Test]
    public async Task Should_KeepASecondRequestOut_Until_TheFirstHasFinished()
    {
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstRequest = GameWorldLock.RunExclusiveAsync(() => first.Task);
        var secondStarted = false;
        try
        {
            var secondRequest = GameWorldLock.RunExclusiveAsync(() =>
            {
                secondStarted = true;
                return Task.CompletedTask;
            });
            await WaitUntil(() => GameWorldLock.Waiting == 1);

            secondStarted.Should().BeFalse();

            first.SetResult();
            await secondRequest.WaitAsync(Patience);
            secondStarted.Should().BeTrue();
        }
        finally
        {
            first.TrySetResult();
            await firstRequest;
        }
    }

    [Test]
    public async Task Should_LetTheNextRequestIn_When_TheOneHoldingItThrows()
    {
        var failing = () => GameWorldLock.RunExclusiveAsync(() => throw new InvalidOperationException("boom"));
        await failing.Should().ThrowAsync<InvalidOperationException>();

        var ran = false;
        await GameWorldLock.RunExclusiveAsync(() =>
        {
            ran = true;
            return Task.CompletedTask;
        }).WaitAsync(Patience);

        ran.Should().BeTrue("a request that crashed must not keep every later one out");
    }

    [Test]
    public async Task Should_StopWaiting_When_Cancelled_AndNotHoldOnToTheLock()
    {
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstRequest = GameWorldLock.RunExclusiveAsync(() => first.Task);
        try
        {
            using var clientLeft = new CancellationTokenSource();
            var abandonedRan = false;
            var abandoned = GameWorldLock.RunExclusiveAsync(() =>
            {
                abandonedRan = true;
                return Task.CompletedTask;
            }, clientLeft.Token);
            await WaitUntil(() => GameWorldLock.Waiting == 1);

            await clientLeft.CancelAsync();

            var waiting = () => abandoned;
            await waiting.Should().ThrowAsync<OperationCanceledException>();
            abandonedRan.Should().BeFalse();
            GameWorldLock.Waiting.Should().Be(0);

            first.SetResult();
            await firstRequest.WaitAsync(Patience);

            var ran = false;
            await GameWorldLock.RunExclusiveAsync(() =>
            {
                ran = true;
                return Task.CompletedTask;
            }).WaitAsync(Patience);
            ran.Should().BeTrue();
        }
        finally
        {
            first.TrySetResult();
            await firstRequest;
        }
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Patience;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                Assert.Fail("Timed out waiting for the condition.");
            await Task.Delay(5);
        }
    }
}
