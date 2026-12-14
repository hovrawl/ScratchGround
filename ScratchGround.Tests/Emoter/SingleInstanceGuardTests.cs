using ScratchGround.Emoter.Windows;

namespace ScratchGround.Tests.Emoter;

public sealed class SingleInstanceGuardTests
{
    [Fact]
    public void TryAcquire_SecondInstanceReturnsNullAndSignalsPrimary()
    {
        string id = Guid.NewGuid().ToString("N");
        string mutexName = $@"Local\ScratchGround.Emoter.Tests.Mutex.{id}";
        string eventName = $@"Local\ScratchGround.Emoter.Tests.Event.{id}";

        using SingleInstanceGuard? primary = SingleInstanceGuard.TryAcquire(mutexName, eventName);
        Assert.NotNull(primary);

        using AutoResetEvent summoned = new(initialState: false);
        primary.StartListening(() => summoned.Set());

        SingleInstanceGuard? second = SingleInstanceGuard.TryAcquire(mutexName, eventName);
        Assert.Null(second);
        Assert.True(summoned.WaitOne(TimeSpan.FromSeconds(5)));

        SingleInstanceGuard? third = SingleInstanceGuard.TryAcquire(mutexName, eventName);
        Assert.Null(third);
        Assert.True(summoned.WaitOne(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void TryAcquire_SucceedsAgainAfterPrimaryDisposes()
    {
        string id = Guid.NewGuid().ToString("N");
        string mutexName = $@"Local\ScratchGround.Emoter.Tests.Mutex.{id}";
        string eventName = $@"Local\ScratchGround.Emoter.Tests.Event.{id}";

        using (SingleInstanceGuard? first = SingleInstanceGuard.TryAcquire(mutexName, eventName))
        {
            Assert.NotNull(first);
            Assert.Null(SingleInstanceGuard.TryAcquire(mutexName, eventName));
        }

        using SingleInstanceGuard? replacement = SingleInstanceGuard.TryAcquire(mutexName, eventName);
        Assert.NotNull(replacement);
    }
}
