using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.UI.Core.Dispatcher;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A question for the window system's thread - a file dialog's - asked on that thread is answered at once: its
/// task has ended when it returns, so waiting on it there never waits for the thread it holds.</summary>
[TestFixture]
public class WindowSystemAskTests
{
    // A window system whose thread is the one that made it, with its queue kept for the test to run.
    private sealed class QueuedWindowSystem : IWindowSystem
    {
        private readonly Thread thread = Thread.CurrentThread;

        public Queue<Action> Queued { get; } = new();

        public bool CheckAccess() => Thread.CurrentThread == thread;

        public void Invoke(Action action, DispatcherPriority priority = DispatcherPriority.Normal) => Queued.Enqueue(action);

        public Task InvokeAsync(Action action, DispatcherPriority priority = DispatcherPriority.Normal)
        {
            Queued.Enqueue(action);
            return Task.CompletedTask;
        }
    }

    [Test]
    public void AskedOnItsThread_TheAnswerHasEnded_AndNothingIsQueued()
    {
        IWindowSystem windowSystem = new QueuedWindowSystem();

        var answer = windowSystem.AskAsync(() => "/chosen");

        Assert.That(answer.IsCompletedSuccessfully, Is.True, "a wait on it would wait for this very thread");
        Assert.That(answer.Result, Is.EqualTo("/chosen"));
        Assert.That(((QueuedWindowSystem)windowSystem).Queued, Is.Empty);
    }

    [Test]
    public void AskedOnItsThread_WhatTheQuestionThrows_FaultsTheTask()
    {
        IWindowSystem windowSystem = new QueuedWindowSystem();

        var answer = windowSystem.AskAsync<string>(() => throw new InvalidOperationException("no dialog"));

        Assert.That(answer.IsFaulted, Is.True);
        Assert.That(answer.Exception?.InnerException, Is.TypeOf<InvalidOperationException>());
    }

    [Test]
    public void AskedFromAnotherThread_ItIsQueued_AndAnsweredWhenTheQueueRuns()
    {
        var windowSystem = new QueuedWindowSystem();
        Task<string> answer = null;
        var other = new Thread(() => answer = ((IWindowSystem)windowSystem).AskAsync(() => "/chosen"));
        other.Start();
        other.Join();

        Assert.That(answer.IsCompleted, Is.False, "answered on the wrong thread");
        Assert.That(windowSystem.Queued, Has.Count.EqualTo(1));

        windowSystem.Queued.Dequeue()();

        Assert.That(answer.Wait(TimeSpan.FromSeconds(5)), Is.True);
        Assert.That(answer.Result, Is.EqualTo("/chosen"));
    }
}
