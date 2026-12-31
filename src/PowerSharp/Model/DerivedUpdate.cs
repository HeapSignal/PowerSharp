// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// Writes values that follow from the content of a presentation, such as autofit results at save, into the model without making an edit: when the update
/// ends, <see cref="Presentation.Version"/> is what it was, and history has no new step: its steps on both sides of the state take the values with them, so that
/// undo and redo bring back exactly the states that they left. The parts that hold the values count as changed, so that a save
/// writes them.
/// </summary>
/// <remarks>
/// Inside the update every change has a version of its own, so that effective values read in between are those of the changed model. They are dropped at
/// the end together with those of the version before, because that version now stands for the changed model. An open transaction records the changes
/// and takes them back when it is rolled back. Like every mutation the update belongs to one thread.
/// </remarks>
internal sealed class DerivedUpdate : IDisposable
{
    private readonly PresentationVersion _stamp;
    private readonly IChangeJournal? _suspended;
    private readonly AgentInterface.History.PresentationHistory? _history;
    private readonly long _version;
    private bool _isEnded;

    private DerivedUpdate(Presentation presentation, bool isTrial)
    {
        _stamp = presentation.VersionStamp;
        _version = _stamp.Current;
        if (_stamp.Journal is { } journal && AgentInterface.DeckTransaction.GetOpen(presentation) is null)
        {
            if (!isTrial && presentation.History is { } history)
            {
                _history = history;
                history.BeginDerived();
            }
            else
            {
                _suspended = journal;
                _stamp.SetJournal(null);
            }
        }

        _stamp.EnterBatchVersion();
    }

    /// <summary>Begins an update.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="isTrial">Whether the caller takes every change back itself before the update ends, so that history need not know of them.</param>
    /// <exception cref="InvalidOperationException">A change batch is open.</exception>
    public static DerivedUpdate Begin(Presentation presentation, bool isTrial = false)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (presentation.VersionStamp.InBatch)
        {
            throw new InvalidOperationException("Derived values cannot be written while a change batch is open.");
        }

        return new DerivedUpdate(presentation, isTrial);
    }

    /// <summary>Ends the update and sets the version back.</summary>
    public void Dispose()
    {
        if (_isEnded)
        {
            return;
        }

        _isEnded = true;
        EffectiveCache.Forget(_stamp);
        _stamp.RestoreAfterExactRollback(_version);
        _history?.EndDerived();
        if (_suspended is not null)
        {
            _stamp.SetJournal(_suspended);
        }
    }
}
