namespace Video_Compressor_Pro.Services;

// Owned by the UI context. Pause is sampled only at job boundaries.
internal sealed class Batch
{
    private TaskCompletionSource? gate;
    public bool PauseRequested => gate != null;

    public void Toggle()
    {
        if (gate == null) gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        else
        {
            var pending = gate;
            gate = null;
            pending.TrySetResult();
        }
    }

    public async Task<int> RunAsync(int count, Func<int, Task> run, Action<int, Exception?> completed,
        Action paused, CancellationToken token)
    {
        int failed = 0;
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            while (gate is { } pending)
            {
                paused();
                await pending.Task.WaitAsync(token);
            }
            token.ThrowIfCancellationRequested();
            Exception? failure = null;
            try { await run(i); }
            catch (Exception error) when (!token.IsCancellationRequested)
            {
                failure = error;
                failed++;
            }
            completed(i, failure);
        }
        return failed;
    }
}
