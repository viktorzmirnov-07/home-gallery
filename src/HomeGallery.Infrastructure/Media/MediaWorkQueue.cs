namespace HomeGallery.Infrastructure.Media;

// Requests for one cache file share a task. Opening a queued thumbnail promotes it ahead of warming.
internal sealed class MediaWorkQueue(int capacity, int reservedForViewer = 0)
{
    private sealed class Work(Func<Task<string>> generate, int priority, long order)
    {
        public Func<Task<string>> Generate { get; } = generate;
        public int Priority { get; set; } = priority;
        public long Order { get; } = order;
        public bool Running { get; set; }
        public TaskCompletionSource<string> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private readonly object gate = new();
    private readonly Dictionary<string, Work> jobs = new(StringComparer.Ordinal);
    private long sequence;
    private int running;
    private int background;

    public Task<string> RunAsync(string key, int priority, Func<Task<string>> generate, CancellationToken caller)
    {
        caller.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (!jobs.TryGetValue(key, out var job))
            {
                job = new(generate, priority, sequence++);
                jobs.Add(key, job);
            }
            else if (!job.Running)
                job.Priority = Math.Min(priority, job.Priority);

            Dispatch();
            return job.Completion.Task.WaitAsync(caller);
        }
    }

    public Task DrainAsync()
    {
        lock (gate)
            return Task.WhenAll(jobs.Values.Select(job => job.Completion.Task));
    }

    private void Dispatch()
    {
        while (running < capacity)
        {
            var next = jobs.Where(pair => !pair.Value.Running &&
                    (pair.Value.Priority == 0 || background < capacity - reservedForViewer))
                .OrderBy(pair => pair.Value.Priority).ThenBy(pair => pair.Value.Order).FirstOrDefault();
            if (next.Value is null) break;
            next.Value.Running = true;
            running++;
            if (next.Value.Priority > 0) background++;
            _ = Task.Run(() => ProcessAsync(next.Key, next.Value));
        }
    }

    private async Task ProcessAsync(string key, Work job)
    {
        try { job.Completion.TrySetResult(await job.Generate()); }
        catch (OperationCanceledException ex) { job.Completion.TrySetCanceled(ex.CancellationToken); }
        catch (Exception ex)
        {
            job.Completion.TrySetException(ex);
            // A disconnected HTTP request can leave shared work without a waiter.
            _ = job.Completion.Task.Exception;
        }
        finally
        {
            lock (gate)
            {
                jobs.Remove(key);
                running--;
                if (job.Priority > 0) background--;
                Dispatch();
            }
        }
    }
}
