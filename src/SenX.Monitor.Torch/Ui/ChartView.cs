#nullable enable
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using SenX.Monitor.Services;

namespace SenX.Monitor.Torch.Ui;

/// <summary>
/// Draws one chart. It takes the same data the browser's charts do, so a chart means the same thing
/// on both: stacked bands, overlay lines, a second scale on the right, broken lines where data is
/// missing, and timelines with a row per name.
///
/// There are two layers. The plot only redraws when the data or size changes, and the cursor and legend
/// sit on their own layer, so moving the mouse doesn't rebuild every line.
/// </summary>
public sealed class ChartView : FrameworkElement
{
    private const double PlotHeight = 220d;
    private const double LeftAxis = 56d;
    private const double TimelineAxis = 130d;
    private const double RightGap = 12d;
    private const double SecondAxis = 44d;
    private const double TopGap = 6d;
    private const double BottomAxis = 22d;
    private const double LegendRow = 17d;
    private const double RowHeight = 20d;
    private const double TimelineExtra = 44d;
    private const double TextSize = 11d;
    private const double SmallestLabelGap = 90d;
    private const double SecondScaleTop = 1.05d;
    private const double DragToZoom = 4d;
    private const int YTicks = 5;

    // One sample has no time span, so it's shown in the middle of a minute, as the page does, rather than on the axis.
    private const double LoneSpan = 60d;

    // How wide a value with nothing either side of it draws, so it reads as a level and not a speck.
    private const double LoneHalfWidth = 8d;

    // The steps a time axis can use, in seconds. The first that leaves room for its labels wins.
    private static readonly double[] s_timeSteps =
    [
        1d, 5d, 10d, 15d, 30d, 60d, 120d, 300d, 600d, 900d, 1800d, 3600d, 7200d, 10800d, 21600d, 43200d, 86400d, 172800d, 604800d,
    ];

    // An axis keeps one number of decimals, as many as its step needs, as on the page. Held, so a redraw makes no format.
    private const int MostAxisDecimals = 9;
    private static readonly string[] s_timeFormats = ["HH:mm:ss", "HH:mm", "MMM d"];
    private static readonly string[] s_decimals = Enumerable.Range(0, MostAxisDecimals + 1).Select(count => "N" + count.ToString(CultureInfo.InvariantCulture)).ToArray();

    private static readonly Typeface s_typeface = new("Segoe UI");
    private static readonly DashStyle s_dashed = Freeze(new DashStyle([6d, 4d], 0d));
    private static readonly Pen s_gridPen = Freeze(new Pen(Look.Line, 1d));

    // A series' three pens, one set per colour and dashing, shared by every chart. The brushes are shared and frozen, so a
    // refresh makes no pens. The most kept is far past the colours a board uses, and a colour past it gets pens made each time.
    private const int MostPensKept = 512;
    private static readonly ConcurrentDictionary<(Color Color, bool Dashed), PenSet> s_pens = new();

    // How many time labels one chart keeps, so a long session of sliding along the axis can't grow it.
    private const int MostTimeLabelsKept = 128;

    private readonly ChartBoard _board;
    private readonly DrawingVisual _plot = new();
    private readonly DrawingVisual _overlay = new();
    private readonly VisualCollection _layers;
    private readonly List<Series> _series = [];
    private readonly List<LegendEntry> _legend = [];

    // Reused by every redraw, so drawing makes as little as it can: the plot's clip and the lone points of a line.
    private readonly RectangleGeometry _clip = new();
    private readonly List<Point> _alone = [];

    // Worked in by Show, so a refresh makes no lists: the lines to show, and the series they make, in drawing order.
    private readonly List<ChartLine> _shown = [];
    private readonly List<Planned> _plan = [];

    // The markers the plot was last drawn with, so a refresh can tell whether they changed.
    private readonly List<ChartMarker> _drawnMarkers = [];

    // Text that was laid out once and is drawn again while its words, colour and scale stay the same. All of it is dropped
    // when the text colour or the screen's scale changes, and the legend's goes with each new series.
    private readonly Dictionary<long, FormattedText> _timeLabels = new();
    private readonly List<FormattedText> _valueLabels = [];
    private readonly List<FormattedText> _scaleLabels = [];
    private readonly List<(string Name, FormattedText Text)> _rowNames = [];

    private ChartData? _chart;
    private double[] _times = [];
    private double _legendHeight;
    private double _legendWidth = -1d;
    private double? _dragStart;
    private double _dragNow;
    private double _from;
    private double _to = 1d;
    private double _yTop = 1d;
    private double _left = LeftAxis;
    private double _plotWidth = 1d;
    private double _plotBottom = PlotHeight - BottomAxis;
    private bool _hasSecondScale;

    // The text colour and the screen's scale, read when the chart redraws and held until the next, because every label reads them.
    private Brush? _textBrush;
    private double _dpi;
    private double _figureWidth = -1d;
    private double _timeLabelOffset = double.NaN;
    private double _valueStep = double.NaN;
    private string? _valueFormat;
    private FormattedText? _cursorLabel;
    private int _cursorLabelIndex = -1;

    // What the cursor layer was last drawn from. The same again means the same picture, so it isn't drawn twice.
    private OverlayKey? _overlayKey;

    // True once the plot is drawn for the data on show, so a refresh with the same data can leave it be.
    private bool _plotDrawn;

    public ChartView(ChartBoard board)
    {
        _board = board;
        _layers = new VisualCollection(this) { _plot, _overlay };
        ClipToBounds = true;
        Focusable = false;
    }

    /// <summary>How many times the cursor layer, the plot and a series were really made. For tests.</summary>
    internal int OverlayDraws { get; private set; }

    internal int PlotDraws { get; private set; }

    internal int SeriesMade { get; private set; }

    private bool IsTimeline => _chart?.Rows != null;

    private double BodyHeight => IsTimeline ? TimelineExtra + (_chart!.Rows!.Count * RowHeight) : PlotHeight;

    protected override int VisualChildrenCount => _layers.Count;

    protected override Visual GetVisualChild(int index) => _layers[index];

    private static T Freeze<T>(T item) where T : Freezable
    {
        item.Freeze();
        return item;
    }

    /// <summary>Takes new data, and says whether there's anything in it to draw.</summary>
    public bool Show(ChartData chart)
    {
        PlanSeries(chart);

        // The same lines under the same names and colours keep their series, so a refresh only swaps the numbers in them. The
        // same numbers as well, with the same markers, leave the picture as it is.
        bool reuse = CanReuse(chart);
        bool unchanged = reuse && _plotDrawn && SameData(chart);
        bool sameSize = reuse && (_times.Length > 0) == (chart.Times.Length > 0);

        _chart = chart;
        _times = chart.Times;
        _left = chart.Rows != null ? TimelineAxis : LeftAxis;

        if (reuse)
        {
            Restack(chart, recount: !unchanged);
        }
        else
        {
            BuildSeries();
            _legendWidth = -1d;
        }

        _hasSecondScale = _series.Exists(series => series.Line.SecondScale);
        bool anything = _series.Count > 0 && _times.Length > 0;

        if (unchanged)
            return anything;

        _cursorLabel = null;

        if (!sameSize)
            InvalidateMeasure();

        Redraw();
        return anything;
    }

    /// <summary>Lets go of what it held, so a chart with no data costs nothing.</summary>
    public void Clear()
    {
        _chart = null;
        _times = [];
        _series.Clear();
        _legend.Clear();
        _hasSecondScale = false;
        _legendWidth = -1d;
        _cursorLabel = null;
        InvalidateMeasure();
        Redraw();
    }

    // Works out which lines show and the series they make: bands first, in the chart's order, then the rest.
    private void PlanSeries(ChartData chart)
    {
        _shown.Clear();
        _plan.Clear();
        IReadOnlyList<ChartLine> lines = chart.Lines;

        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Overlay || AnyAtLeast(lines[i].Values, chart.MinimumToShow))
                _shown.Add(lines[i]);
        }

        // Bands come first, so overlays draw over them.
        foreach (ChartLine line in _shown)
        {
            if (IsBand(chart, line))
                _plan.Add(new Planned(line, Band: true));
        }

        foreach (ChartLine line in _shown)
        {
            if (!IsBand(chart, line))
                _plan.Add(new Planned(line, Band: false));
        }
    }

    private static bool AnyAtLeast(double?[] values, double minimum)
    {
        foreach (double? value in values)
        {
            if ((value ?? 0d) >= minimum)
                return true;
        }

        return false;
    }

    private int BandCount()
    {
        int bands = 0;

        while (bands < _plan.Count && _plan[bands].Band)
            bands++;

        return bands;
    }

    private bool CanReuse(ChartData chart)
    {
        if (_chart is not { } before || _series.Count == 0 || _series.Count != _plan.Count || !SameShape(before, chart))
            return false;

        for (int i = 0; i < _series.Count; i++)
        {
            if (!SameSeries(_series[i], _plan[i]))
                return false;
        }

        return true;
    }

    // What decides the size of the chart and how its numbers read.
    private static bool SameShape(ChartData before, ChartData chart) =>
        string.Equals(before.Id, chart.Id, StringComparison.Ordinal)
        && string.Equals(before.Unit, chart.Unit, StringComparison.Ordinal)
        && before.Whole == chart.Whole
        && before.Stacked == chart.Stacked
        && before.TopFirst == chart.TopFirst
        && before.Rows?.Count == chart.Rows?.Count;

    private static bool SameSeries(Series series, Planned planned)
    {
        ChartLine before = series.Line;
        ChartLine line = planned.Line;

        return series.Band == planned.Band
            && string.Equals(before.Name, line.Name, StringComparison.Ordinal)
            && string.Equals(before.Color, line.Color, StringComparison.Ordinal)
            && before.Dashed == line.Dashed
            && before.SecondScale == line.SecondScale
            && string.Equals(before.Unit, line.Unit, StringComparison.Ordinal);
    }

    // Whether everything the plot is drawn from is what it was drawn from last. An array that is the very one held before
    // might have been changed in place, so it counts as new.
    private bool SameData(ChartData chart)
    {
        if (!SameNumbers(_times, chart.Times) || !Same(_chart!.Maximum, chart.Maximum) || !SameRows(_chart.Rows, chart.Rows))
            return false;

        for (int i = 0; i < _series.Count; i++)
        {
            if (!SameValues(_series[i].Line.Values, _plan[i].Line.Values))
                return false;
        }

        IReadOnlyList<ChartMarker> markers = _board.Markers;

        if (markers.Count != _drawnMarkers.Count)
            return false;

        for (int i = 0; i < markers.Count; i++)
        {
            if (!markers[i].Equals(_drawnMarkers[i]))
                return false;
        }

        return true;
    }

    private static bool SameRows(List<string>? before, List<string>? rows)
    {
        if (before == null || rows == null)
            return before == rows;

        if (before.Count != rows.Count)
            return false;

        for (int i = 0; i < rows.Count; i++)
        {
            if (!string.Equals(before[i], rows[i], StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    private static bool SameNumbers(double[] before, double[] times)
    {
        if (ReferenceEquals(before, times) || before.Length != times.Length)
            return false;

        for (int i = 0; i < times.Length; i++)
        {
            if (!Same(before[i], times[i]))
                return false;
        }

        return true;
    }

    private static bool SameValues(double?[] before, double?[] values)
    {
        if (ReferenceEquals(before, values) || before.Length != values.Length)
            return false;

        for (int i = 0; i < values.Length; i++)
        {
            if (!Same(before[i], values[i]))
                return false;
        }

        return true;
    }

    // New series for lines that weren't there before. Bands stack from the bottom up, which for a chart whose first band goes
    // at the top starts from the last, and they're kept in the chart's order so the legend reads down the stack.
    private void BuildSeries()
    {
        _series.Clear();
        int bands = BandCount();
        var stacked = new Series[bands];
        double?[]? below = null;

        for (int step = 0; step < bands; step++)
        {
            int index = _chart!.TopFirst ? bands - 1 - step : step;
            ChartLine line = _plan[index].Line;
            double?[] total = Total(line.Values, below, null);
            stacked[index] = MakeSeries(line, band: true, total, below);
            below = total;
        }

        _series.AddRange(stacked);

        for (int i = bands; i < _plan.Count; i++)
            _series.Add(MakeSeries(_plan[i].Line, band: false, Finite(_plan[i].Line.Values), null));
    }

    private Series MakeSeries(ChartLine line, bool band, double?[] top, double?[]? below)
    {
        SeriesMade++;
        Brush brush = ChartPaints.Of(line.Color);
        return new Series(line, brush, PensFor(brush, line.Dashed), band, top, below);
    }

    // The same series with new numbers. A band's running total is worked out in the buffer it already has.
    private void Restack(ChartData chart, bool recount)
    {
        int bands = BandCount();
        double?[]? below = null;

        for (int step = 0; step < bands; step++)
        {
            int index = chart.TopFirst ? bands - 1 - step : step;
            Series series = _series[index];
            ChartLine line = _plan[index].Line;
            double?[] total = recount ? Total(line.Values, below, series.Top) : series.Top;
            series.Update(line, total, below);
            below = total;
        }

        for (int i = bands; i < _series.Count; i++)
            _series[i].Update(_plan[i].Line, Finite(_plan[i].Line.Values), null);
    }

    private static PenSet PensFor(Brush brush, bool dashed)
    {
        if (brush is not SolidColorBrush { IsFrozen: true, Opacity: 1d } solid)
            return new PenSet(brush, dashed);

        (Color, bool) key = (solid.Color, dashed);

        if (s_pens.TryGetValue(key, out PenSet? kept))
            return kept;

        var made = new PenSet(brush, dashed);

        if (s_pens.Count < MostPensKept)
            s_pens.TryAdd(key, made);

        return made;
    }

    private static bool IsBand(ChartData chart, ChartLine line) => chart.Stacked && !line.Overlay;

    // A coordinate that isn't a number can stop WPF's render thread, which takes the whole process with
    // it. A gap is also the honest way to show one.
    private static double?[] Finite(double?[] values)
    {
        int bad = -1;

        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] is { } number && !IsFinite(number))
            {
                bad = i;
                break;
            }
        }

        if (bad < 0)
            return values;

        var copy = new double?[values.Length];

        for (int i = 0; i < values.Length; i++)
            copy[i] = values[i] is { } number && !IsFinite(number) ? null : values[i];

        return copy;
    }

    private static bool IsFinite(double number) => !double.IsNaN(number) && !double.IsInfinity(number);

    // Bands sit on top of each other, so each is the running total of those before it. A spare array of the right length is
    // filled in place of making one.
    private static double?[] Total(double?[] values, double?[]? below, double?[]? spare)
    {
        double?[] total = spare != null && spare.Length == values.Length ? spare : new double?[values.Length];

        for (int i = 0; i < values.Length; i++)
            total[i] = values[i] is { } value && IsFinite(value) ? value + (below?[i] ?? 0d) : null;

        return total;
    }

    /// <summary>Redraws everything, after new data or a zoom.</summary>
    public void Redraw()
    {
        RefreshTextState();
        _overlayKey = null;
        DrawPlot();
        DrawOverlay();
    }

    /// <summary>Redraws only the cursor and legend, after the mouse moved on any chart on the board.</summary>
    public void RedrawCursor() => DrawOverlay();

    protected override Size MeasureOverride(Size availableSize)
    {
        // Nothing to draw takes no room, and the box says why.
        if (_chart == null || _series.Count == 0 || _times.Length == 0)
            return new Size(0d, 0d);

        double width = double.IsInfinity(availableSize.Width) ? 400d : availableSize.Width;
        LayOutLegend(width);
        return new Size(width, BodyHeight + _legendHeight);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        Redraw();
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        // Text is drawn by hand, so a theme change has to reach it from here.
        if (e.Property == TextElement.ForegroundProperty)
            Redraw();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Redraw();
    }

    private Brush TextBrush => _textBrush ??= (Brush)GetValue(TextElement.ForegroundProperty);

    private double Dpi
    {
        get
        {
            if (_dpi <= 0d)
                _dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            return _dpi;
        }
    }

    // Whether two numbers are the same number, bit for bit, which is what a change check wants: a NaN is the same as a NaN,
    // and no tolerance is wanted when asking whether anything moved.
    private static bool Same(double a, double b) => BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);

    private static bool Same(double? a, double? b) => a.HasValue == b.HasValue && (!a.HasValue || Same(a.Value, b!.Value));

    // Reads the text colour and scale afresh. When either differs from what the held text was made with, all of it goes.
    private void RefreshTextState()
    {
        var brush = (Brush)GetValue(TextElement.ForegroundProperty);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        if (ReferenceEquals(brush, _textBrush) && Math.Abs(dpi - _dpi) < 1e-9d)
            return;

        _textBrush = brush;
        _dpi = dpi;
        _cursorLabel = null;
        _timeLabels.Clear();
        _valueLabels.Clear();
        _scaleLabels.Clear();
        _rowNames.Clear();
        _figureWidth = -1d;

        foreach (LegendEntry entry in _legend)
            entry.Forget();

        // The slots were measured at the old scale, so the legend is laid out again.
        _legendWidth = -1d;
    }

    private FormattedText Text(string text, Brush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, s_typeface, TextSize, brush, Dpi);

    private double X(double time) => _left + ((time - _from) / (_to - _from) * _plotWidth);

    private double Y(double value, double top) => _plotBottom - (value / top * (_plotBottom - TopGap));

    // Held in fields, because every point on every line reads these.
    private void WorkOutSize()
    {
        _plotWidth = Math.Max(1d, ActualWidth - _left - (_hasSecondScale ? SecondAxis : RightGap));
        _plotBottom = BodyHeight - BottomAxis;
    }

    private void WorkOutRange()
    {
        if (_times.Length == 0)
            return;

        (_from, _to) = _board.Zoom ?? (_times[0], _times[_times.Length - 1]);

        if (_to <= _from)
        {
            double middle = _from;
            _from = middle - (LoneSpan / 2d);
            _to = middle + (LoneSpan / 2d);
        }

        if (_chart!.Maximum is { } maximum)
        {
            _yTop = maximum;
            return;
        }

        double highest = 0d;

        foreach (Series series in _series)
        {
            if (series.Line.SecondScale)
                continue;

            for (int i = 0; i < series.Top.Length && i < _times.Length; i++)
            {
                if (_times[i] >= _from && _times[i] <= _to && series.Top[i] is { } value && value > highest)
                    highest = value;
            }
        }

        _yTop = highest > 0d ? highest * 1.1d : 1d;
    }

    private void DrawPlot()
    {
        using DrawingContext context = _plot.RenderOpen();
        _plotDrawn = false;

        if (_chart == null || _times.Length == 0 || _series.Count == 0 || ActualWidth < 1d)
            return;

        PlotDraws++;
        WorkOutSize();
        WorkOutRange();

        // Mouse events only land on what's drawn, and the gaps between lines have to take them too.
        context.DrawRectangle(Brushes.Transparent, null, new Rect(0d, 0d, ActualWidth, BodyHeight));

        DrawTimeAxis(context);

        _clip.Rect = new Rect(_left, 0d, _plotWidth, _plotBottom);
        context.PushClip(_clip);

        if (IsTimeline)
        {
            DrawTimeline(context);
        }
        else
        {
            foreach (Series series in _series)
            {
                if (series.Band)
                    DrawBand(context, series);
            }

            foreach (Series series in _series)
                DrawLine(context, series);
        }

        DrawMarkers(context);
        context.Pop();

        if (IsTimeline)
            DrawRowNames(context);
        else
            DrawValueAxes(context);

        _drawnMarkers.Clear();

        for (int i = 0; i < _board.Markers.Count; i++)
            _drawnMarkers.Add(_board.Markers[i]);

        _plotDrawn = true;
    }

    private void DrawTimeAxis(DrawingContext context)
    {
        double span = _to - _from;
        double step = s_timeSteps[s_timeSteps.Length - 1];

        foreach (double candidate in s_timeSteps)
        {
            if (span / candidate * SmallestLabelGap <= _plotWidth)
            {
                step = candidate;
                break;
            }
        }

        // Ticks land on round local times, so a label reads 14:30 and not 14:27.
        double offset = TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow).TotalSeconds;
        int kind = TimeKind(step);

        // A tick keeps its label as the axis slides along, so a refresh only makes the ones that come into view.
        if (!Same(offset, _timeLabelOffset))
        {
            _timeLabels.Clear();
            _timeLabelOffset = offset;
        }

        context.PushOpacity(Look.SecondaryOpacity);

        for (double tick = (Math.Ceiling((_from + offset) / step) * step) - offset; tick <= _to; tick += step)
        {
            double x = X(tick);
            context.DrawLine(s_gridPen, new Point(x, TopGap), new Point(x, _plotBottom));

            FormattedText label = TimeLabel((long)(tick * 1000d), kind);
            context.DrawText(label, new Point(x - (label.Width / 2d), _plotBottom + 4d));
        }

        context.Pop();
    }

    private FormattedText TimeLabel(long milliseconds, int kind)
    {
        long key = (milliseconds * s_timeFormats.Length) + kind;

        if (_timeLabels.TryGetValue(key, out FormattedText? label))
            return label;

        if (_timeLabels.Count >= MostTimeLabelsKept)
            _timeLabels.Clear();

        label = Text(DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).ToLocalTime().ToString(s_timeFormats[kind], CultureInfo.InvariantCulture), TextBrush);
        _timeLabels[key] = label;
        return label;
    }

    private static int TimeKind(double step)
    {
        if (step < 60d)
            return 0;

        return step < 86400d ? 1 : 2;
    }

    private void DrawValueAxes(DrawingContext context)
    {
        (double step, string format) = ValueTicks();

        // The same step and decimals give the same words at each tick, so they're kept while the scale holds.
        if (!Same(step, _valueStep) || !string.Equals(format, _valueFormat, StringComparison.Ordinal))
        {
            _valueLabels.Clear();
            _valueStep = step;
            _valueFormat = format;
        }

        context.PushOpacity(Look.SecondaryOpacity);
        int at = 0;

        for (double tick = 0d; tick <= _yTop * 1.0001d; tick += step)
        {
            double y = Y(tick, _yTop);
            context.DrawLine(s_gridPen, new Point(_left, y), new Point(_left + _plotWidth, y));

            if (at == _valueLabels.Count)
                _valueLabels.Add(Text(tick.ToString(format, CultureInfo.InvariantCulture), TextBrush));

            FormattedText label = _valueLabels[at++];
            context.DrawText(label, new Point(_left - label.Width - 6d, y - (label.Height / 2d)));
        }

        if (_hasSecondScale)
        {
            at = 0;

            for (double tick = 0d; tick <= 1.0001d; tick += 0.2d)
            {
                if (at == _scaleLabels.Count)
                    _scaleLabels.Add(Text(Look.Num(tick, "0.0"), TextBrush));

                FormattedText label = _scaleLabels[at++];
                context.DrawText(label, new Point(_left + _plotWidth + 6d, Y(tick, SecondScaleTop) - (label.Height / 2d)));
            }
        }

        context.Pop();
    }

    // A count steps by whole numbers, so no tick reads 2.5 players.
    private (double Step, string Format) ValueTicks()
    {
        double step = NiceStep(_yTop, YTicks, _chart!.Whole);
        return (step, s_decimals[StepDecimals(step)]);
    }

    /// <summary>What the left axis reads, bottom up, as last drawn. For tests.</summary>
    internal List<string> AxisLabels()
    {
        var labels = new List<string>();

        if (_chart == null || _series.Count == 0 || IsTimeline)
            return labels;

        (double step, string format) = ValueTicks();

        for (double tick = 0d; tick <= _yTop * 1.0001d; tick += step)
            labels.Add(tick.ToString(format, CultureInfo.InvariantCulture));

        return labels;
    }

    /// <summary>How many seconds a drawn chart of one sample spreads it over, or null for any other. For tests.</summary>
    internal double? Lone => _chart != null && _series.Count > 0 && ActualWidth >= 1d && _times.Length == 1 && _board.Zoom == null ? _to - _from : null;

    /// <summary>Each line's legend text with its latest value, and its colour. For tests.</summary>
    internal List<(string Text, Color Color)> Legend() =>
        _series.ConvertAll(series => (LegendText(series, Latest(series.Line.Values)), (series.Brush as SolidColorBrush)?.Color ?? Colors.Transparent));

    internal static double NiceStep(double span, int ticks, bool whole = false)
    {
        double rough = span / ticks;

        if (!(rough > 0d) || double.IsInfinity(rough))
            return 1d;

        double power = Math.Pow(10d, Math.Floor(Math.Log10(rough)));
        double unit = rough / power;
        double step = NiceUnit(unit, whole) * power;
        return whole ? Math.Max(1d, Math.Round(step, MidpointRounding.ToEven)) : step;
    }

    private static double NiceUnit(double unit, bool whole)
    {
        if (unit <= 1d)
            return 1d;

        if (unit <= 2d)
            return 2d;

        if (unit <= 2.5d && !whole)
            return 2.5d;

        return unit <= 5d ? 5d : 10d;
    }

    // As many decimals as the step needs to read exactly, judged by the step's own size, as the page does.
    internal static int StepDecimals(double step)
    {
        if (!(step > 0d) || double.IsInfinity(step))
            return 0;

        int decimals = 0;

        while (decimals < MostAxisDecimals)
        {
            double scaled = step * Math.Pow(10d, decimals);

            if (Math.Abs(scaled - Math.Round(scaled, MidpointRounding.ToEven)) <= 1e-6d * scaled)
                break;

            decimals++;
        }

        return decimals;
    }

    // A band fills between its running total and the one below it, and a gap in the data leaves a gap.
    private void DrawBand(DrawingContext context, Series series)
    {
        StreamGeometry geometry = series.Fill;

        using (StreamGeometryContext path = geometry.Open())
        {
            int index = 0;

            while (NextRun(series.Top, ref index, out int first, out int last))
            {
                // One value between gaps has no width of its own, so it gets a short bar, or it would never show.
                if (first == last)
                {
                    double x = X(_times[first]);
                    double top = Y(series.Top[first]!.Value, _yTop);
                    double bottom = Y(series.Below?[first] ?? 0d, _yTop);
                    path.BeginFigure(new Point(x - LoneHalfWidth, top), isFilled: true, isClosed: true);
                    path.LineTo(new Point(x + LoneHalfWidth, top), isStroked: false, isSmoothJoin: false);
                    path.LineTo(new Point(x + LoneHalfWidth, bottom), isStroked: false, isSmoothJoin: false);
                    path.LineTo(new Point(x - LoneHalfWidth, bottom), isStroked: false, isSmoothJoin: false);
                    continue;
                }

                path.BeginFigure(new Point(X(_times[first]), Y(series.Top[first]!.Value, _yTop)), isFilled: true, isClosed: true);

                for (int i = first + 1; i <= last; i++)
                    path.LineTo(new Point(X(_times[i]), Y(series.Top[i]!.Value, _yTop)), isStroked: false, isSmoothJoin: false);

                for (int i = last; i >= first; i--)
                    path.LineTo(new Point(X(_times[i]), Y(series.Below?[i] ?? 0d, _yTop)), isStroked: false, isSmoothJoin: false);
            }
        }

        context.PushOpacity(0.85d);
        context.DrawGeometry(series.Brush, null, geometry);
        context.Pop();
    }

    private void DrawLine(DrawingContext context, Series series)
    {
        double top = series.Line.SecondScale ? SecondScaleTop : _yTop;
        StreamGeometry geometry = series.Stroke;
        List<Point> alone = _alone;
        alone.Clear();

        using (StreamGeometryContext path = geometry.Open())
        {
            int index = 0;

            while (NextRun(series.Top, ref index, out int first, out int last))
            {
                var start = new Point(X(_times[first]), Y(series.Top[first]!.Value, top));

                // One value between gaps has no line to be on, so it gets a dot on a short level, or it would never show.
                if (first == last)
                {
                    alone.Add(start);
                    path.BeginFigure(new Point(start.X - LoneHalfWidth, start.Y), isFilled: false, isClosed: false);
                    path.LineTo(new Point(start.X + LoneHalfWidth, start.Y), isStroked: true, isSmoothJoin: false);
                    continue;
                }

                path.BeginFigure(start, isFilled: false, isClosed: false);

                for (int i = first + 1; i <= last; i++)
                    path.LineTo(new Point(X(_times[i]), Y(series.Top[i]!.Value, top)), isStroked: true, isSmoothJoin: false);
            }
        }

        context.DrawGeometry(null, series.Band ? series.ThinPen : series.Pen, geometry);

        foreach (Point point in alone)
            context.DrawEllipse(series.Brush, null, point, 3d, 3d);

        alone.Clear();
    }

    // Finds the next stretch with no gap, inside what's on show.
    private bool NextRun(double?[] values, ref int index, out int first, out int last)
    {
        int count = Math.Min(values.Length, _times.Length);

        while (index < count && !values[index].HasValue)
            index++;

        first = index;

        while (index < count && values[index].HasValue)
            index++;

        last = index - 1;
        return first < count;
    }

    // One row per name, drawn wherever that row has a value. The first name is the most online, so it goes on top.
    private void DrawTimeline(DrawingContext context)
    {
        for (int row = 0; row < _series.Count; row++)
        {
            Series series = _series[row];
            double y = TopGap + ((row + 0.5d) * RowHeight);
            int index = 0;

            while (NextRun(series.Top, ref index, out int first, out int last))
            {
                if (first == last)
                    context.DrawEllipse(series.Brush, null, new Point(X(_times[first]), y), 4.5d, 4.5d);
                else
                    context.DrawLine(series.RowPen, new Point(X(_times[first]), y), new Point(X(_times[last]), y));
            }
        }
    }

    private void DrawRowNames(DrawingContext context)
    {
        context.PushOpacity(Look.SecondaryOpacity);

        for (int row = 0; row < _chart!.Rows!.Count; row++)
        {
            FormattedText name = RowName(row, _chart.Rows[row]);
            context.DrawText(name, new Point(0d, TopGap + ((row + 0.5d) * RowHeight) - (name.Height / 2d)));
        }

        context.Pop();
    }

    // A row's name is laid out again only when the name is not the one held for that row.
    private FormattedText RowName(int row, string text)
    {
        if (row < _rowNames.Count && string.Equals(_rowNames[row].Name, text, StringComparison.Ordinal))
            return _rowNames[row].Text;

        FormattedText name = Text(text, TextBrush);
        name.MaxTextWidth = TimelineAxis - 8d;
        name.MaxLineCount = 1;
        name.Trimming = TextTrimming.CharacterEllipsis;

        if (row < _rowNames.Count)
            _rowNames[row] = (text, name);
        else
            _rowNames.Add((text, name));

        return name;
    }

    // Dashed lines for saves, restarts and plugin or mod changes, the same on every chart on the board.
    private void DrawMarkers(DrawingContext context)
    {
        IReadOnlyList<ChartMarker> markers = _board.Markers;

        for (int i = 0; i < markers.Count; i++)
        {
            ChartMarker marker = markers[i];

            if (marker.Time < _from || marker.Time > _to)
                continue;

            double x = X(marker.Time);
            context.DrawLine(ChartPaints.MarkerPen(marker.Color), new Point(x, TopGap), new Point(x, _plotBottom));
        }
    }

    // A timeline names its rows on the axis, so only charts have a legend.
    private void LayOutLegend(double width)
    {
        if (Math.Abs(width - _legendWidth) < 1d)
            return;

        _legendWidth = width;
        _overlayKey = null;
        _legendHeight = 0d;

        if (IsTimeline || _series.Count == 0)
        {
            _legend.Clear();
            return;
        }

        // The entries, and what they hold, stay for as long as the series do. Only where they sit changes with the width.
        if (!LegendMatchesSeries())
        {
            _legend.Clear();

            foreach (Series series in _series)
                AddLegendEntry(series);
        }

        // Room for a figure, so a row doesn't jump around as values change.
        if (_figureWidth < 0d)
            _figureWidth = Text("0,000.00 ms/f", Brushes.Black).WidthIncludingTrailingWhitespace;

        double x = 0d;
        double y = 0d;

        foreach (LegendEntry entry in _legend)
        {
            if (double.IsNaN(entry.NameWidth))
                entry.NameWidth = Text(LegendName(entry.Series) + ":", Brushes.Black).WidthIncludingTrailingWhitespace;

            double slot = 14d + entry.NameWidth + 4d + _figureWidth;

            if (x > 0d && x + slot > width)
            {
                x = 0d;
                y += LegendRow;
            }

            entry.X = x;
            entry.Y = y;
            x += slot;
        }

        _legendHeight = y + LegendRow + 4d;
    }

    private bool LegendMatchesSeries()
    {
        if (_legend.Count != _series.Count)
            return false;

        for (int i = 0; i < _series.Count; i++)
        {
            if (!ReferenceEquals(_legend[i].Series, _series[i]))
                return false;
        }

        return true;
    }

    private void DrawOverlay()
    {
        if (_chart == null || _times.Length == 0 || _series.Count == 0 || ActualWidth < 1d)
        {
            // Nothing to draw leaves the layer empty, and it only needs emptying once.
            if (_overlayKey != Nothing)
            {
                // Opening and closing the layer is what empties it.
                using (_overlay.RenderOpen())
                    _overlayKey = Nothing;
            }

            return;
        }

        WorkOutSize();
        LayOutLegend(ActualWidth);

        int? cursor = _board.Cursor is { } time && time >= _from && time <= _to ? NearestIndex(time) : null;
        var key = new OverlayKey(cursor ?? -1, _dragStart ?? double.NaN, _dragNow, _plotWidth, _plotBottom);

        // The same sample, drag and size is the same picture, so moving the mouse inside one sample draws nothing.
        if (_overlayKey == key)
            return;

        _overlayKey = key;
        OverlayDraws++;

        using DrawingContext context = _overlay.RenderOpen();

        if (cursor is { } index && !IsTimeline)
            DrawCursor(context, index);

        if (_dragStart is { } start)
        {
            double left = Math.Min(start, _dragNow);
            context.DrawRectangle(Look.Surface, null, new Rect(left, TopGap, Math.Abs(_dragNow - start), _plotBottom - TopGap));
        }

        DrawLegend(context, cursor);
    }

    private void DrawCursor(DrawingContext context, int index)
    {
        double x = X(_times[index]);
        context.DrawLine(s_gridPen, new Point(x, TopGap), new Point(x, _plotBottom));

        foreach (Series series in _series)
        {
            if (index < series.Top.Length && series.Top[index] is { } value)
                context.DrawEllipse(series.Brush, null, new Point(x, Y(value, series.Line.SecondScale ? SecondScaleTop : _yTop)), 3d, 3d);
        }

        if (_cursorLabel == null || _cursorLabelIndex != index)
        {
            string when = DateTimeOffset.FromUnixTimeMilliseconds((long)(_times[index] * 1000d)).ToLocalTime().ToString("MMM d HH:mm:ss", CultureInfo.InvariantCulture);
            _cursorLabel = Text(when, TextBrush);
            _cursorLabelIndex = index;
        }

        FormattedText label = _cursorLabel;
        context.DrawRectangle(Look.Surface, null, new Rect(_left + 4d, TopGap, label.Width + 8d, label.Height + 2d));
        context.DrawText(label, new Point(_left + 8d, TopGap + 1d));
    }

    // Each line's text is held while its value is the same, which it is for a flat line, and for every redraw at one sample.
    private void DrawLegend(DrawingContext context, int? cursor)
    {
        double top = BodyHeight + 2d;

        foreach (LegendEntry entry in _legend)
        {
            Series series = entry.Series;
            context.DrawRectangle(series.Brush, null, new Rect(entry.X, top + entry.Y + 3d, 10d, 10d));

            // A band holds a running total, so this reads the line's own value.
            double? value = cursor is { } index ? At(series.Line.Values, index) : Latest(series.Line.Values);

            if (entry.Text == null || !Same(entry.ValueFor, value))
            {
                entry.Text = Text(LegendText(series, value), TextBrush);
                entry.ValueFor = value;
            }

            context.DrawText(entry.Text, new Point(entry.X + 14d, top + entry.Y));
        }
    }

    // A name is typed by a player and has no length of its own, and this is laid out and drawn on every render.
    private const int LongestLegendName = 128;

    // The name as drawn, so the slot for it is measured on the same text.
    private static string LegendName(Series series) =>
        series.Line.Name.Length > LongestLegendName ? series.Line.Name.Substring(0, LongestLegendName) + "..." : series.Line.Name;

    private string LegendText(Series series, double? value)
    {
        return LegendName(series) + ": " + Number(value, series.Line.Unit ?? _chart!.Unit, _chart!.Whole && !series.Line.SecondScale);
    }

    private static double? At(double?[] values, int index) => index < values.Length ? values[index] : null;

    private static double? Latest(double?[] values)
    {
        for (int i = values.Length - 1; i >= 0; i--)
        {
            if (values[i].HasValue)
                return values[i];
        }

        return null;
    }

    // Same as the page: a dot for decimals and a comma for thousands whatever Windows' language, none for a count, and
    // fewer decimals as a number grows.
    internal static string Number(double? value, string unit, bool whole = false)
    {
        if (value is not { } number)
            return "-";

        return number.ToString(Decimals(Math.Abs(number), whole), CultureInfo.InvariantCulture) + unit;
    }

    private static string Decimals(double size, bool whole)
    {
        if (whole || size >= 100d)
            return "N0";

        return size >= 10d ? "N1" : "N2";
    }

    private int NearestIndex(double time)
    {
        int found = Array.BinarySearch(_times, time);

        if (found >= 0)
            return found;

        int after = ~found;

        if (after == 0)
            return 0;

        if (after >= _times.Length)
            return _times.Length - 1;

        return time - _times[after - 1] < _times[after] - time ? after - 1 : after;
    }

    private double TimeAt(double x) => _from + ((x - _left) / _plotWidth * (_to - _from));

    private bool InsidePlot(Point point) => point.X >= _left && point.X <= _left + _plotWidth && point.Y <= _plotBottom;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_times.Length == 0)
            return;

        PointerMoved(e.GetPosition(this));
    }

    /// <summary>The mouse moved to a place on this chart.</summary>
    internal void PointerMoved(Point point)
    {
        bool dragging = _dragStart != null;

        if (dragging)
            _dragNow = Math.Max(_left, Math.Min(_left + _plotWidth, point.X));

        // Moving the cursor draws every chart's overlay, this one's too, with the drag as it now is. What's left to draw
        // here is only a drag that moved with the cursor staying where it was.
        _board.MoveCursor(InsidePlot(point) ? TimeAt(point.X) : null);

        if (dragging)
            DrawOverlay();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _board.MoveCursor(null);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);

        if (_times.Length == 0)
            return;

        // A double click goes back to the whole range, and live updates follow the latest data again.
        if (e.ClickCount == 2)
        {
            _board.ZoomOut();
            return;
        }

        if (BeginDrag(e.GetPosition(this)))
            CaptureMouse();
    }

    /// <summary>Starts a drag across the plot, if the mouse went down on it.</summary>
    internal bool BeginDrag(Point point)
    {
        if (!InsidePlot(point))
            return false;

        _dragStart = point.X;
        _dragNow = point.X;
        return true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);

        if (_dragStart is not { } start)
            return;

        _dragStart = null;
        ReleaseMouseCapture();

        if (Math.Abs(_dragNow - start) >= DragToZoom)
            _board.ZoomTo(TimeAt(Math.Min(start, _dragNow)), TimeAt(Math.Max(start, _dragNow)));
        else
            DrawOverlay();
    }

    private readonly record struct Planned(ChartLine Line, bool Band);

    // Everything the cursor layer is drawn from that can change without the plot being drawn again.
    [StructLayout(LayoutKind.Auto)]
    private readonly record struct OverlayKey(int Cursor, double DragStart, double DragNow, double PlotWidth, double PlotBottom);

    private static readonly OverlayKey Nothing = new(-2, double.NaN, 0d, 0d, 0d);

    // One legend line: where it sits, and the text held for it.
    // Made here and not where the legend is laid out, which runs on every redraw: this runs only when the series change.
    private void AddLegendEntry(Series series) => _legend.Add(new LegendEntry(series));

    private sealed class LegendEntry(Series series)
    {
        public Series Series { get; } = series;

        public double X { get; set; }

        public double Y { get; set; }

        public double NameWidth { get; set; } = double.NaN;

        public FormattedText? Text { get; set; }

        public double? ValueFor { get; set; }

        public void Forget()
        {
            NameWidth = double.NaN;
            Text = null;
            ValueFor = null;
        }
    }

    // A colour's pens: for a line, for the edge of a band, and for a row of a timeline.
    private sealed class PenSet
    {
        public PenSet(Brush brush, bool dashed)
        {
            Line = new Pen(brush, 1.5d) { LineJoin = PenLineJoin.Round };

            if (dashed)
                Line.DashStyle = s_dashed;

            Line.Freeze();

            Thin = new Pen(brush, 1d);
            Thin.Freeze();

            Row = new Pen(brush, 10d);
            Row.Freeze();
        }

        public Pen Line { get; }

        public Pen Thin { get; }

        public Pen Row { get; }
    }

    private sealed class Series
    {
        public Series(ChartLine line, Brush brush, PenSet pens, bool band, double?[] top, double?[]? below)
        {
            Line = line;
            Brush = brush;
            Band = band;
            Top = top;
            Below = below;
            Pen = pens.Line;
            ThinPen = pens.Thin;
            RowPen = pens.Row;
        }

        public ChartLine Line { get; private set; }

        public Brush Brush { get; }

        public bool Band { get; }

        /// <summary>What's drawn: the running total for a band, the value otherwise.</summary>
        public double?[] Top { get; private set; }

        public double?[]? Below { get; private set; }

        public Pen Pen { get; }

        public Pen ThinPen { get; }

        public Pen RowPen { get; }

        // The band's and the line's shapes, refilled on every redraw. Not frozen, because each redraw opens them again.
        public StreamGeometry Fill { get; } = new();

        public StreamGeometry Stroke { get; } = new();

        /// <summary>The same line and colour with new numbers.</summary>
        public void Update(ChartLine line, double?[] top, double?[]? below)
        {
            Line = line;
            Top = top;
            Below = below;
        }
    }
}
