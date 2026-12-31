// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Shapes;

namespace PowerSharp;

// Content that is read at the first access (spec 21 FR-PPTX-035, T21.21.02). Every getter and setter of the content of a page calls Demand first; that is all the model knows about it.
public abstract partial class SlideBase
{
    private DeferredContent? _deferred;

    /// <summary>Gets a value indicating whether the content of the page was not read yet.</summary>
    internal bool IsDeferred => Volatile.Read(ref _deferred) is not null;

    /// <summary>Reads the content when it was not read yet and the document has some of the kind.</summary>
    /// <param name="kind">What is asked for.</param>
    private protected void Demand(DeferredContentKind kind = DeferredContentKind.Slide)
    {
        if (Volatile.Read(ref _deferred) is { } deferred && deferred.Has(kind))
        {
            deferred.Load();
        }
    }

    /// <summary>Makes the page wait for its content.</summary>
    /// <param name="content">What reads the content.</param>
    private protected void SetDeferred(DeferredContent content)
    {
        ReplacePreserved(new PreservedContent(this, content));
        Volatile.Write(ref _deferred, content);
    }

    /// <summary>Tells the page that its content is there. What the reading thread wrote before is visible to every thread that sees the page without deferred content.</summary>
    internal void CompleteDeferred()
    {
        PreservedOrNull?.CompleteDeferred();
        Volatile.Write(ref _deferred, null);
    }

    /// <summary>Takes away what an unfinished read left, so that the page is as empty as a new one.</summary>
    private protected void ClearPageContent()
    {
        _controls = null;
        _shapes.Detach();
        _shapes = Adopt(new ShapeTree());
        _name = null;
        _creationId = null;
        _customData = null;
        _background = null;
        ReplacePreserved(null);
    }
}
