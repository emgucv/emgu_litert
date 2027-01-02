// Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
using System;
using System.Threading;
using System.Threading.Tasks;
using Emgu.LiteRT.LM.Agents.Events;

namespace Emgu.LiteRT.LM.Agents.Audio;

/// <summary>
/// Orders the audio of visual alerts and of spoken chat replies. No MAUI dependency: the host supplies speech playback,
/// including its UI-thread dispatch. Visual groups reserve audio first; chime and one speech action can then run concurrently.
/// </summary>
public sealed class AlertAudioCoordinator : IVisualActionGroupCoordinator
{
    private readonly Func<string, CancellationToken, Task> _speak;
    private readonly Func<VisualEvent, bool> _requiresAudio;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _groups = new(1, 1);
    private TaskCompletionSource<bool> _changed = Signal();
    private Task _reply;
    private CancellationTokenSource _replyStop, _pendingStop;
    private bool _reserved;

    /// <summary>A coordinator that speaks through the host.</summary>
    /// <param name="speak">Speaks a text; the host's playback</param>
    /// <param name="requiresAudio">Whether an event's action group needs the audio reserved; null means every one does</param>
    public AlertAudioCoordinator(Func<string, CancellationToken, Task> speak, Func<VisualEvent, bool> requiresAudio = null)
    { _speak = speak; _requiresAudio = requiresAudio; }
    private static TaskCompletionSource<bool> Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private void Pulse()
    {
        var previous = _changed; _changed = Signal(); previous.TrySetResult(true);
    }
    /// <summary>Speaks a chat reply once no alert holds the audio; a newer pending reply replaces this one, and an alert stops it.</summary>
    /// <param name="text">The reply's text</param>
    /// <param name="token">Cancels the wait and the speech</param>
    /// <returns>A task that completes when the reply has been spoken, or was replaced by a newer one or stopped by an alert.</returns>
    public async Task SpeakReplyAsync(string text, CancellationToken token)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        TaskCompletionSource<bool> completed = null;
        lock (_gate)
        {
            _pendingStop?.Cancel(); // Keep only the newest pending reply.
            _pendingStop = stop;
        }
        try
        {
            while (true)
            {
                Task wait;
                lock (_gate)
                {
                    stop.Token.ThrowIfCancellationRequested();
                    if (!_reserved && _reply == null)
                    {
                        completed = Signal(); _reply = completed.Task; _replyStop = stop; _pendingStop = null;
                        break;
                    }
                    wait = _changed.Task;
                }
                await WaitAsync(wait, stop.Token).ConfigureAwait(false);
            }
            stop.Token.ThrowIfCancellationRequested();
            await _speak(text, stop.Token).ConfigureAwait(false);
            stop.Token.ThrowIfCancellationRequested();
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_pendingStop, stop)) _pendingStop = null;
                if (ReferenceEquals(_replyStop, stop)) { _replyStop = null; _reply = null; }
                Pulse();
            }
            completed?.TrySetResult(true); // Complete only after native speech has unwound.
        }
    }
    // Task.WaitAsync(CancellationToken) is .NET 6+; the netstandard2.0 build waits for the task or the token instead.
    private static Task WaitAsync(Task task, CancellationToken token)
    {
#if NET6_0_OR_GREATER
        return task.WaitAsync(token);
#else
        return WaitOrCancelAsync(task, token);
#endif
    }

#if !NET6_0_OR_GREATER
    private static async Task WaitOrCancelAsync(Task task, CancellationToken token)
    {
        if (task.IsCompleted || !token.CanBeCanceled) { await task.ConfigureAwait(false); return; }
        var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using (token.Register(() => cancelled.TrySetCanceled(token)))
            await (await Task.WhenAny(task, cancelled.Task).ConfigureAwait(false)).ConfigureAwait(false);
    }
#endif

    /// <summary>Reserves the audio for an action group, stopping a reply being spoken; dispose the result to release it.</summary>
    /// <param name="occurrence">The event the group acts on</param>
    /// <param name="token">Cancels the wait</param>
    /// <returns>The reservation, to dispose when the group is done; one that holds nothing when the event's actions need no audio.</returns>
    public async Task<IDisposable> EnterAsync(VisualEvent occurrence, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_requiresAudio?.Invoke(occurrence) == false) return NoReservation.Instance;
        await _groups.WaitAsync(token).ConfigureAwait(false);
        try
        {
            Task reply;
            lock (_gate)
            {
                _reserved = true; reply = _reply; _replyStop?.Cancel();
            }
            if (reply != null) await WaitAsync(reply, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return new Reservation(this);
        }
        catch { Release(); throw; }
    }
    /// <summary>Speaks an alert's text; only while the action group holds the reservation.</summary>
    /// <param name="text">The alert's text</param>
    /// <param name="token">Cancels the speech</param>
    /// <returns>A task that completes when the alert has been spoken.</returns>
    public async Task SpeakAlertAsync(string text, CancellationToken token)
    {
        lock (_gate)
            if (!_reserved) throw new InvalidOperationException("Alert speech needs an active action-group reservation.");
        token.ThrowIfCancellationRequested();
        await _speak(text, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
    }
    private void Release()
    {
        lock (_gate) { _reserved = false; Pulse(); }
        _groups.Release();
    }
    private sealed class NoReservation : IDisposable
    {
        internal static readonly NoReservation Instance = new();
        public void Dispose() { }
    }
    private sealed class Reservation(AlertAudioCoordinator owner) : IDisposable
    {
        private AlertAudioCoordinator _owner = owner;
        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.Release();
    }
}
