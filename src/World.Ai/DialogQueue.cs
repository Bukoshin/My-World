using System.Collections.Concurrent;
using System.Diagnostics;
using World.Core.Dialog;

namespace World.Ai;

public sealed record DialogOptions
{
    /// <summary>Model requests running at the same time. llama-server on one GPU serves them one after another anyway.</summary>
    public int MaxConcurrent { get; init; } = 2;
    /// <summary>Waiting plus running requests. More are refused at once and answered from the template.</summary>
    public int Capacity { get; init; } = 8;
    /// <summary>Spoken text has to start within this time after the request leaves the queue.</summary>
    public TimeSpan FirstSayDeadline { get; init; } = TimeSpan.FromSeconds(1.5);
    /// <summary>Whole answer, from leaving the queue to the last token. Only a validated, complete answer is shown.</summary>
    public TimeSpan TotalDeadline { get; init; } = TimeSpan.FromSeconds(4);
    /// <summary>Longest wait in the queue; after that the template answers instead.</summary>
    public TimeSpan QueueDeadline { get; init; } = TimeSpan.FromSeconds(2);
}

/// <summary>Result of one queued dialog: a validated model answer, or null and the reason for the fallback.</summary>
public sealed record DialogOutcome(long Ticket, DialogResponse? Response, DialogSource Source, string? Problem, double ModelMs);

/// <summary>
/// Bounded asynchronous dialog queue (integration contract I09). The server tick submits and
/// drains without ever waiting: requests run on the thread pool, results land in a concurrent
/// queue that the tick empties. A full queue refuses at once, so load stays bounded whatever
/// the model does.
/// </summary>
public sealed class DialogQueue : IDisposable
{
    private readonly LlmClient _llm;
    private readonly DialogOptions _o;
    private readonly SemaphoreSlim _running;
    private readonly ConcurrentQueue<DialogOutcome> _done = new();
    private readonly CancellationTokenSource _stop = new();
    private int _inFlight;

    public DialogQueue(LlmClient llm, DialogOptions? options = null)
    {
        _llm = llm;
        _o = options ?? new DialogOptions();
        _running = new SemaphoreSlim(_o.MaxConcurrent);
    }

    public int InFlight => Volatile.Read(ref _inFlight);

    /// <summary>False if the queue is full: the caller answers from the template right away.</summary>
    public bool TrySubmit(long ticket, DialogRequest request)
    {
        if (Interlocked.Increment(ref _inFlight) > _o.Capacity)
        {
            Interlocked.Decrement(ref _inFlight);
            return false;
        }
        _ = Task.Run(async () =>
        {
            DialogOutcome outcome;
            try { outcome = await RunAsync(ticket, request); }
            catch (Exception e) { outcome = new DialogOutcome(ticket, null, DialogSource.Unavailable, e.GetType().Name, 0); } // never lose a ticket
            _done.Enqueue(outcome);
            Interlocked.Decrement(ref _inFlight);
        });
        return true;
    }

    public bool TryTake(out DialogOutcome outcome) => _done.TryDequeue(out outcome!);

    private async Task<DialogOutcome> RunAsync(long ticket, DialogRequest request)
    {
        if (!await _running.WaitAsync(_o.QueueDeadline, _stop.Token))
            return new DialogOutcome(ticket, null, DialogSource.Busy, "queue wait", 0);
        var clock = Stopwatch.StartNew();
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            cts.CancelAfter(_o.FirstSayDeadline);
            // Once the spoken text has started, only the total deadline applies.
            var result = await _llm.CompleteAsync(request, cts.Token, () => cts.CancelAfter(Max(_o.TotalDeadline - clock.Elapsed, TimeSpan.Zero)));
            var ms = clock.Elapsed.TotalMilliseconds;
            var parsed = DialogSchema.Validate(result.Text, request.Facts, out var error);
            if (parsed == null) return new DialogOutcome(ticket, null, DialogSource.Invalid, error, ms);
            if (!FactCheck.IsGrounded(parsed, request, out var problem)) return new DialogOutcome(ticket, null, DialogSource.Ungrounded, problem, ms);
            return new DialogOutcome(ticket, parsed, DialogSource.Llm, null, ms);
        }
        catch (OperationCanceledException)
        {
            return new DialogOutcome(ticket, null, DialogSource.Timeout, null, clock.Elapsed.TotalMilliseconds);
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            return new DialogOutcome(ticket, null, DialogSource.Unavailable, e.Message, clock.Elapsed.TotalMilliseconds);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or FormatException)
        {
            return new DialogOutcome(ticket, null, DialogSource.Invalid, "malformed stream", clock.Elapsed.TotalMilliseconds);
        }
        finally
        {
            _running.Release();
        }
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    public void Dispose()
    {
        _stop.Cancel(); // running requests end as Timeout; nobody drains them any more
    }
}
