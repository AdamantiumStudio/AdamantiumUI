using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.UI.Core.Dispatcher;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>
/// Work another thread waits on, and work posted between frames, is run while the loop holds between frames, not a frame
/// later; ordinary posted work keeps waiting for the frame.
/// </summary>
[TestFixture]
public class DispatcherLoopTests
{
    private DispatcherLoop _loop;

    [SetUp]
    public void MakeLoop() => _loop = new DispatcherLoop();

    // A timer made on the loop's thread, as the application makes one: it knows its loop by the thread's context.
    private DispatcherTimer TimerOnTheLoop(TimeSpan interval)
    {
        var before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new Adamantium.UI.Core.LoopSynchronizationContext(_loop));
        try
        {
            return new DispatcherTimer { Interval = interval };
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }

    [Test]
    public void AwaitedWork_RunsDuringThePause_OnTheLoopThread()
    {
        var loop = Thread.CurrentThread;
        Thread ranOn = null;
        double ranAt = -1;
        var clock = Stopwatch.StartNew();
        var asker = Task.Run(() =>
        {
            Thread.Sleep(50);
            _loop.PostAwaited(() =>
            {
                ranOn = Thread.CurrentThread;
                ranAt = clock.Elapsed.TotalMilliseconds;
            });
        });

        _loop.Pause(2000, CancellationToken.None);
        asker.Wait();

        Assert.That(ranOn, Is.SameAs(loop));
        Assert.That(ranAt, Is.GreaterThan(0).And.LessThan(1000));
        Assert.That(_loop.HasPostedWork, Is.False);
    }

    [Test]
    public void PostedWork_WaitsForTheFrame()
    {
        var ran = false;
        _loop.Post(() => ran = true);

        _loop.Pause(30, CancellationToken.None);
        Assert.That(ran, Is.False);
        Assert.That(_loop.HasPostedWork, Is.True);

        _loop.Drain();
        Assert.That(ran, Is.True);
    }

    // An idle loop sleeps out its timeout again and again: a sleep must not cancel the one before, which threw on the
    // thread pool every time.
    [Test]
    public void SleepsThatTimeOut_ThrowNothing()
    {
        var thrown = 0;
        EventHandler<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs> count = (_, e) =>
        {
            if (e.Exception is OperationCanceledException) Interlocked.Increment(ref thrown);
        };
        AppDomain.CurrentDomain.FirstChanceException += count;
        try
        {
            _loop.Wait(20, CancellationToken.None);
            _loop.Wait(20, CancellationToken.None);
            _loop.Wait(20, CancellationToken.None);
            Thread.Sleep(100);
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= count;
        }

        Assert.That(thrown, Is.Zero);
    }

    [Test]
    public void APost_WakesASleepKeptFromBefore()
    {
        _loop.Wait(20, CancellationToken.None);
        var clock = Stopwatch.StartNew();
        var poster = Task.Run(() =>
        {
            Thread.Sleep(50);
            _loop.Post(() => { });
        });

        _loop.Wait(5000, CancellationToken.None);
        var woke = clock.ElapsedMilliseconds;
        poster.Wait();
        _loop.Drain();

        Assert.That(woke, Is.LessThan(2000));
    }

    [Test]
    public void ATimer_TicksOnTheLoop_OneTickWaitingAtATime()
    {
        var loop = Thread.CurrentThread;
        Thread tickedOn = null;
        var ticks = 0;
        var timer = TimerOnTheLoop(TimeSpan.FromMilliseconds(200));
        timer.Tick += (_, _) =>
        {
            tickedOn = Thread.CurrentThread;
            ticks++;
        };

        _loop.Claim();
        try
        {
            timer.Start();
            Thread.Sleep(1000);
            Assert.That(tickedOn, Is.Null, "not on the timer's own thread");

            timer.Interval = TimeSpan.FromHours(1);
            _loop.Drain();
            timer.Stop();
        }
        finally
        {
            _loop.Unclaim();
            timer.Dispose();
        }

        Assert.That(tickedOn, Is.SameAs(loop));
        Assert.That(ticks, Is.EqualTo(1), "the ticks of a stalled loop are not run one after another");
    }

    [Test]
    public void ATickWaitingFromBeforeARestart_IsDropped()
    {
        var ticks = 0;
        var timer = TimerOnTheLoop(TimeSpan.FromMilliseconds(5));
        timer.Tick += (_, _) => ticks++;

        _loop.Claim();
        try
        {
            timer.Start();
            SpinWait.SpinUntil(() => _loop.HasPostedWork, 2000);
            timer.Stop();
            timer.Start(TimeSpan.FromSeconds(10));

            _loop.Drain();
            timer.Stop();
        }
        finally
        {
            _loop.Unclaim();
            timer.Dispose();
        }

        Assert.That(ticks, Is.Zero, "a restart waits its own delay");
    }

    [Test]
    public void WorkBetweenFrames_RunsDuringThePause_AskingForNoFrame()
    {
        var loop = Thread.CurrentThread;
        Thread ranOn = null;
        double ranAt = -1;
        var frames = _loop.FrameRequests;
        var clock = Stopwatch.StartNew();
        var poster = Task.Run(() =>
        {
            Thread.Sleep(50);
            _loop.PostBetweenFrames(() =>
            {
                ranOn = Thread.CurrentThread;
                ranAt = clock.Elapsed.TotalMilliseconds;
            });
        });

        _loop.Pause(2000, CancellationToken.None);
        poster.Wait();

        Assert.Multiple(() =>
        {
            Assert.That(ranOn, Is.SameAs(loop));
            Assert.That(ranAt, Is.GreaterThan(0).And.LessThan(1000));
            Assert.That(_loop.HasPostedWork, Is.False);
            Assert.That(_loop.FrameRequests, Is.EqualTo(frames));
        });
    }

    [Test]
    public void WorkBetweenFrames_RunsInAnIdleLoopsSleep_WhichGoesOn()
    {
        var loop = Thread.CurrentThread;
        Thread ranOn = null;
        double ranAt = -1;
        var frames = _loop.FrameRequests;
        _loop.Wait(20, CancellationToken.None);
        var clock = Stopwatch.StartNew();
        var poster = Task.Run(() =>
        {
            Thread.Sleep(50);
            _loop.PostBetweenFrames(() =>
            {
                ranOn = Thread.CurrentThread;
                ranAt = clock.Elapsed.TotalMilliseconds;
            });
        });

        _loop.Wait(400, CancellationToken.None);
        var slept = clock.ElapsedMilliseconds;
        poster.Wait();

        Assert.Multiple(() =>
        {
            Assert.That(ranOn, Is.SameAs(loop));
            Assert.That(ranAt, Is.GreaterThan(0).And.LessThan(250));
            Assert.That(slept, Is.GreaterThanOrEqualTo(350), "no pass of the loop is run for it");
            Assert.That(_loop.HasPostedWork, Is.False);
            Assert.That(_loop.FrameRequests, Is.EqualTo(frames));
        });
    }

    // Chromium asking for its next turn while the frame drains it: the turn waits for the pause or the sleep, not longer.
    [Test]
    public void WorkPostedAgainWhileDrained_RunsInTheSleepAfter()
    {
        var runs = 0;
        double ranAgainAt = -1;
        var clock = new Stopwatch();
        void Turn()
        {
            if (++runs < 2)
            {
                _loop.PostBetweenFrames(Turn);
            }
            else
            {
                ranAgainAt = clock.Elapsed.TotalMilliseconds;
            }
        }

        _loop.PostBetweenFrames(Turn);
        _loop.Drain();
        Assert.That(runs, Is.EqualTo(1), "what the work posts again is left for the pause");

        clock.Start();
        _loop.Wait(300, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(runs, Is.EqualTo(2));
            Assert.That(ranAgainAt, Is.GreaterThanOrEqualTo(0).And.LessThan(100));
        });
    }

    // A frame asked for by posted work while the frame drains it leaves no wake marked as pending with nothing behind it:
    // the next one from another thread is heard at once, not at the sleep's end.
    [Test]
    public void AFrameAskedForWhileDrained_LeavesTheNextWakeHeard()
    {
        _loop.Post(_loop.Request);
        _loop.Drain();

        double ranAt = -1;
        var clock = Stopwatch.StartNew();
        var poster = Task.Run(() =>
        {
            Thread.Sleep(50);
            _loop.PostBetweenFrames(() => ranAt = clock.Elapsed.TotalMilliseconds);
            Thread.Sleep(50);
            _loop.Request();
        });

        _loop.Wait(5000, CancellationToken.None);
        var woke = clock.ElapsedMilliseconds;
        poster.Wait();
        _loop.Drain();

        Assert.Multiple(() =>
        {
            Assert.That(ranAt, Is.GreaterThan(0).And.LessThan(250));
            Assert.That(woke, Is.LessThan(1000));
        });
    }

    [Test]
    public void WorkThatKeepsPostingMore_DoesNotHoldThePausePastItsEnd()
    {
        var keepGoing = true;
        void Turn()
        {
            Thread.Sleep(1);
            if (keepGoing) _loop.PostBetweenFrames(Turn);
        }

        _loop.PostBetweenFrames(Turn);
        var clock = Stopwatch.StartNew();
        // Paused aside, so a pause that never ends fails the test rather than holding it.
        var pause = Task.Run(() => _loop.Pause(50, CancellationToken.None));
        var ended = pause.Wait(5000);
        var paused = clock.ElapsedMilliseconds;
        keepGoing = false;
        pause.Wait();
        _loop.Drain();
        _loop.Drain();

        Assert.Multiple(() =>
        {
            Assert.That(ended, Is.True);
            Assert.That(paused, Is.LessThan(500));
        });
    }

    // What posted work makes another loop ask for runs in the same frame, after it, as before.
    [Test]
    public void WorkBetweenFramesPostedByPostedWork_RunsInTheSameDrainAfterIt()
    {
        var order = "";
        _loop.Post(() =>
        {
            order += "posted ";
            _loop.PostBetweenFrames(() => order += "between");
        });

        _loop.Drain();

        Assert.That(order, Is.EqualTo("posted between"));
    }

    [Test]
    public void AwaitedWork_LeftForTheFrame_IsRunByIt()
    {
        var ran = false;
        _loop.PostAwaited(() => ran = true);

        _loop.Drain();

        Assert.That(ran, Is.True);
        Assert.That(_loop.HasPostedWork, Is.False);
    }
}
