// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Runs what the app prepares by itself, such as the music of a script that has just been opened,
// so that it never holds up what the user is doing.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;


// BACKGROUND WORK
// Threads of a low priority, so that the window, the players and whatever the user has asked for
// go first whenever there aren't enough processors for everything. Work that divides itself with
// Parallel stays on them if it is given TaskScheduler.Current, which is the usual threads for
// anything that wasn't started here.
//
public sealed class BackgroundWork: TaskScheduler {
    static readonly BackgroundWork scheduler = new();

    [ThreadStatic] static bool isWorker;

    readonly BlockingCollection<Task> waiting = new();

    // More than this makes a big computer hotter and hardly anything ready sooner.
    const int MostThreads = 8;

    public override int MaximumConcurrencyLevel =>
        Math.Min(Environment.ProcessorCount, MostThreads);


    // CONSTRUCTOR
    // The threads wait until there is something to do, and end with the app.
    //
    BackgroundWork() {
        for(int i = 0; i < MaximumConcurrencyLevel; i++) {
            new Thread(Work) {
                IsBackground = true, Name = "Background work", Priority = ThreadPriority.BelowNormal,
            }.Start();
        }
    }


    // RUN
    // Does what Task.Run does, but on these threads.
    //
    public static Task Run(Action work) {
        return Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.None,
                                     scheduler);
    }

    public static Task Run(Func<Task> work) {
        return Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.None,
                                     scheduler).Unwrap();
    }

    void Work() {
        isWorker = true;
        foreach(Task task in waiting.GetConsumingEnumerable()) TryExecuteTask(task);
    }

    protected override void QueueTask(Task task) => waiting.Add(task);

    // Work that waits for its own parts has to do those that nobody has started, or all the threads
    // could end up waiting. No other thread may, as it can have a higher priority.
    protected override bool TryExecuteTaskInline(Task task, bool wasQueued) {
        return isWorker && TryExecuteTask(task);
    }

    protected override IEnumerable<Task> GetScheduledTasks() => waiting.ToArray();
}
