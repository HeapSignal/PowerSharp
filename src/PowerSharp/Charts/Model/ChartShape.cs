// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Charts;

/// <summary>A graphic frame that holds a chart (spec 16 section 3.3, FR-CHM-001).</summary>
/// <remarks>The chart part of a file is read when <see cref="Chart"/> is first asked for, which can be done on several threads. That is no change of the presentation.</remarks>
public sealed class ChartShape : GraphicShape, IPreviewImageOwner
{
    private readonly Lock _gate = new();
    private readonly ChartKind _kind;
    private Func<ChartShape, Chart>? _read;
    private Chart? _chart;
    private PictureFill? _preview;
    private bool _isFallbackRedacted;
    private bool _isRebuilt;

    /// <summary>Initializes a frame whose chart is read later.</summary>
    /// <param name="graphicDataUri">The <c>a:graphicData@uri</c>.</param>
    /// <param name="kind">The kind of the chart.</param>
    /// <param name="read">Gives the detached chart. It can run once for each clone of the frame.</param>
    internal ChartShape(string graphicDataUri, ChartKind kind, Func<ChartShape, Chart> read)
        : base(graphicDataUri)
    {
        _kind = kind;
        _read = read;
    }

    /// <summary>Initializes a frame with a chart.</summary>
    /// <param name="graphicDataUri">The <c>a:graphicData@uri</c>.</param>
    /// <param name="chart">The detached chart.</param>
    internal ChartShape(string graphicDataUri, Chart chart)
        : base(graphicDataUri)
    {
        _kind = chart.Kind;
        _chart = Adopt(chart);
    }

    /// <summary>Gets <see cref="ShapeKind.Chart"/>.</summary>
    public override ShapeKind Kind => ShapeKind.Chart;

    /// <summary>Gets the kind of the chart without reading its part.</summary>
    public ChartKind ChartKind => ChartIfRead?.Kind ?? _kind;

    /// <summary>Gets the chart, which the frame owns for its whole life.</summary>
    public Chart Chart
    {
        get
        {
            if (Volatile.Read(ref _chart) is { } chart)
            {
                return chart;
            }

            lock (_gate)
            {
                if (_chart is null)
                {
                    Volatile.Write(ref _chart, Adopt(_read!(this)));
                    _read = null;
                }

                return _chart;
            }
        }
    }

    /// <summary>Gets the chart when it was read, without reading it.</summary>
    internal Chart? ChartIfRead => Volatile.Read(ref _chart);

    /// <summary>Gets or sets the ODF document that the chart was read from, or <see langword="null"/>. It says what the model has no place for, and counts while nobody has changed the chart.</summary>
    internal OleEmbeddedData? OdfDocument { get; set; }

    /// <summary>Gets or sets the picture that the file has for programs that cannot draw the chart. A changed chart has none.</summary>
    PictureFill? IPreviewImageOwner.PreviewImage
    {
        get => ChartIfRead?.IsChanged == true ? null : _preview;
        set => ModelProperty.Set(this, ref _preview, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the picture of the <c>mc:Fallback</c> branch that the frame was read with shows text that a redaction masked (FR-ENH-084). Nothing writes or shows that picture any more.
    /// </summary>
    internal bool IsFallbackRedacted
    {
        get => _isFallbackRedacted;
        set => ModelProperty.Set(this, ref _isFallbackRedacted, value);
    }

    /// <summary>Gets a value indicating whether the chart became one of another kind or layout (FR-CHM-233), so that the frame does not go on with the part and the <c>mc:AlternateContent</c> block that it was read with.</summary>
    internal bool IsRebuilt => _isRebuilt;

    private protected override string? ContentUri => _isRebuilt ? ChartFactory.GetGraphicDataUri(ChartKind) : null;

    /// <summary>Lets the frame get a new part with the next save.</summary>
    internal void SetRebuilt()
    {
        AlternateContent = null;
        _ = ModelProperty.Set(this, ref _isRebuilt, true);
    }

    /// <summary>Copies the frame with its chart. A chart that was not read yet is read by each copy on its own.</summary>
    /// <param name="cloner">What the copy of the chart translates, or <see langword="null"/> for a copy in the same presentation.</param>
    /// <param name="onTextCloned">Gets each text of the chart with its copy.</param>
    /// <returns>The detached copy.</returns>
    internal ChartShape CopyFrame(ChartCloner? cloner, Action<TextBody, TextBody> onTextCloned)
    {
        if (cloner is null)
        {
            lock (_gate)
            {
                if (_chart is null)
                {
                    return new ChartShape(GraphicDataUri, ChartKind, _read!);
                }
            }
        }

        var copy = new ChartShape(GraphicDataUri, (cloner ?? new ChartCloner(onTextCloned: onTextCloned)).Clone(Chart)) { _isFallbackRedacted = _isFallbackRedacted, _isRebuilt = _isRebuilt };
        if (cloner is null && OdfDocument is not null && !Chart.IsChanged)
        {
            // Within the presentation the document and the picture are the same files.
            copy.OdfDocument = OdfDocument;
            copy._preview = _preview;
            copy.Chart.MarkLoaded();
        }

        return copy;
    }
}
