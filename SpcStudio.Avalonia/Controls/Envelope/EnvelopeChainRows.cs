using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SpcStudio.Audio;
using SpcStudio.Model;
using SpcStudio.Theme;

namespace SpcStudio.Controls;

// The envelope's rows - the note panel's or the instrument panel's: the graph over the whole of them, and under it one row's controls alone, or a
// folding banner per row, the tail row's last, holding them with its Length, or the word for a tail row, at the banner's left and its bin beside its chevron, one open at a time.
public sealed class EnvelopeChainRows : SpanRows<EnvelopeRow, IEnvelopeHost>
{
    private const int NoDrawnRowIndex = -1;
    private const string TailLabel = "Tail";

    private readonly List<EnvelopeEditor> _editors = [];
    private readonly List<PanelSection> _rowSections = [];
    private readonly List<Control> _bannerControls = [];
    private bool _areEnvelopeHandlersHung;
    private object? _shownOwner;
    private int? _openRowIndex;

    // The button that adds the tail row.
    public required AddRowButton AddTailButton { get; init; }

    public required AdsrGraph Graph { get; init; }

    // The small graph on the section's banner, which draws the rows as the graph does.
    public required EnvelopeMiniGraph MiniGraph { get; init; }

    // What the rows stand for - the selected notes, or the instrument - so every row folds when it changes.
    public required Func<object?> Owner { get; init; }

    // What the graph turns a row's ticks into seconds through.
    public required Func<RowGraphTiming> GraphTiming { get; init; }

    // Whether the key-on row is shown but cannot be changed, its controls and its graph handles locked and its bin gone; never where it is not given.
    public Func<bool>? IsKeyOnRowLocked { get; init; }

    // The one field a row has, its Length.
    protected override IReadOnlyList<string> FieldLabels
    {
        get
        {
            return [FieldRows.LengthLabel];
        }
    }

    // The rows over an Envelope section - its body's graph, list and buttons, and a small graph put on its banner - and what they edit.
    public static EnvelopeChainRows Over(EnvelopeRowsView view, PanelSection section, Func<RowSubjects<IEnvelopeHost>> subjects, Func<object?> owner,
        Func<RowGraphTiming> graphTiming, InertClaim? inertClaim = null, Func<bool>? isKeyOnRowLocked = null)
    {
        var miniGraph = new EnvelopeMiniGraph();
        section.BannerMiddleContent = miniGraph;
        return new EnvelopeChainRows
        {
            SectionParts = new ListSectionParts(section, view.RowList, view.RowAddButton),
            SectionTooltips = new RowSectionTooltips(Tooltips.AddEnvelopeRow, Tooltips.ClearEnvelopeChanges),
            AddTailButton = view.TailAddButton,
            Graph = view.RowsGraph,
            MiniGraph = miniGraph,
            Subjects = subjects,
            Owner = owner,
            GraphTiming = graphTiming,
            InertClaim = inertClaim,
            IsKeyOnRowLocked = isKeyOnRowLocked,
        };
    }

    // One subject's rows as spans, its tail row last.
    protected override ImmutableArray<RowSpan<EnvelopeRow>> ChainOf(IEnvelopeHost subject)
    {
        return WithTailSpan(base.ChainOf(subject), TailSpanFor(subject.TailRow));
    }

    // Writes spans onto one subject as rows and a tail row, answering whether it wrote them.
    protected override bool WriteChain(IEnvelopeHost subject, ImmutableArray<RowSpan<EnvelopeRow>> chain)
    {
        if (!base.WriteChain(subject, chain))
        {
            return false;
        }

        subject.WriteTailRow(TailSpanOf(chain)?.Row.State);
        return true;
    }

    // One subject's spans with a tail row behind them holding the last one's envelope, or null where there is one already or no row in front of it.
    private ImmutableArray<RowSpan<EnvelopeRow>>? WithTailRowAdded(IEnvelopeHost subject)
    {
        var chain = ChainOf(subject);
        return chain.IsEmpty || TailSpanOf(chain) is not null ? null : WithTailSpan(chain, TailSpanFor(chain[^1].Row.State));
    }

    // A tail row as a span, or null where there is none.
    private static RowSpan<EnvelopeRow>? TailSpanFor(EnvelopeState? tailRow)
    {
        return tailRow is { } envelope ? new RowSpan<EnvelopeRow>(null, new EnvelopeRow(OffsetRows.FirstOffsetTicks, envelope), IsTail: true) : null;
    }

    // Splits the last row in two, or adds a row behind it on an instrument, on every subject with room for it, and opens the row it adds with the panel scrolled to show the whole of it.
    public override void AddRow()
    {
        AddOpened(base.AddRow, chain => NormalSpansOf(chain).Length);
    }

    // Puts a tail row behind the rows of every subject without one and opens it with the panel scrolled to show the whole of it.
    private void AddTailRow()
    {
        AddOpened(() => AddToEach(WithTailRowAdded), chain => chain.Length);
    }

    // Runs an add and leaves the row it adds, which stands at the index told from the chain before it, open and wholly in sight.
    private void AddOpened(Action add, Func<ImmutableArray<RowSpan<EnvelopeRow>>, int> addedIndexIn)
    {
        _openRowIndex = SharedChain(Subjects().Members) is { } chain ? addedIndexIn(chain) : null;
        add();

        if (_openRowIndex is int addedRowIndex && addedRowIndex < _rowSections.Count)
        {
            _rowSections[addedRowIndex].ScrollWholeIntoViewOnceLaidOut();
        }
    }

    // Shows the section, folding every row where the rows stand for something else now, and then each row's envelope, which row is open and the graph.
    public override void Show()
    {
        HangEnvelopeHandlers();
        object? owner = Owner();
        if (!Equals(owner, _shownOwner))
        {
            _shownOwner = owner;
            _openRowIndex = null;
        }

        base.Show();
        var members = Subjects().Members;
        AddTailButton.IsEnabled = SharedChain(members) is not null && CanAddToAny(members, WithTailRowAdded);
        ShowRowStates();
    }

    // Draws the graph again from the rows as they stand.
    public void RedrawGraph()
    {
        BindGraph(SharedChain(Subjects().Members));
    }

    // No count on the banner, whose middle holds the small graph.
    protected override int? BannerRowCount(int rowCount)
    {
        return null;
    }

    // Whether the rows standing were built for a different number of rows, with or without a tail row among them, or a key-on row locked otherwise, clearing them where they were.
    protected override bool AreRowsStale(ImmutableArray<RowSpan<EnvelopeRow>> chain)
    {
        return FieldRows.ClearIfStale(SectionParts.Rows, ImmutableArray.Create((chain.Length, TailSpanOf(chain) is not null, IsLockedRow(OffsetRows.FirstRowIndex))));
    }

    // Whether a row can be taken off: never the key-on row while it is locked, taking it off making the row after it key on.
    protected override bool CanRemoveRow(ImmutableArray<RowSpan<EnvelopeRow>> chain, int index)
    {
        return base.CanRemoveRow(chain, index) && !IsLockedRow(index);
    }

    // Builds one row's controls alone where there is one row, or a folding banner per row, with a row gap under the last.
    protected override void BuildRows(ImmutableArray<RowSpan<EnvelopeRow>> chain)
    {
        _editors.Clear();
        _rowSections.Clear();
        _bannerControls.Clear();
        for (int rowIndex = 0; rowIndex < chain.Length; rowIndex++)
        {
            _editors.Add(BuildEditor(rowIndex));
        }

        bool isRowAlone = IsRowAlone(chain.Length);
        SectionParts.Rows.Margin = isRowAlone ? default : new Thickness(0, 0, 0, Space.Px4);
        if (isRowAlone)
        {
            SectionParts.Rows.Children.Add(_editors[OffsetRows.FirstRowIndex]);
            return;
        }

        for (int rowIndex = 0; rowIndex < chain.Length; rowIndex++)
        {
            SectionParts.Rows.Children.Add(BuildRowSection(chain, rowIndex));
        }
    }

    // Every control a row is edited with: the banners' Length fields and bins, each row's own controls, and the button that adds the tail row.
    protected override IEnumerable<Control> RowControls()
    {
        return [.. _bannerControls, .. _editors.SelectMany(editor => editor.EditingControls), AddTailButton];
    }

    // Whether a press landed on something a row is edited with, which a row's banner is not: pressing it folds or opens the row.
    protected override bool IsOnEditingControl(object? hit)
    {
        return base.IsOnEditingControl(hit) && !(hit is Visual visual && visual.FindAncestorOfType<Button>(includeSelf: true)?.TemplatedParent is PanelSection);
    }

    // Hangs the graph's drag and the tail button's tooltip and press on the rows, once.
    private void HangEnvelopeHandlers()
    {
        if (_areEnvelopeHandlersHung)
        {
            return;
        }

        _areEnvelopeHandlersHung = true;
        Graph.Edited += OnGraphEdited;
        ToolTip.SetTip(AddTailButton, Tooltips.AddEnvelopeTailRow);
        AddTailButton.Click += OnAddTailClicked;
    }

    // Adds a tail row, moving every subject onto a chain of its own first where the rows are inert, in one undo step.
    private void OnAddTailClicked(object? sender, RoutedEventArgs e)
    {
        ClaimInertRows();
        AddTailRow();
    }

    // One row's controls, their edits written onto that row of every subject.
    private EnvelopeEditor BuildEditor(int rowIndex)
    {
        var editor = new EnvelopeEditor();
        editor.Edited += (source, change) => EditRowEnvelope(rowIndex, change, source);
        editor.ResetRequested += (source, resetFromBase) => ResetRowEnvelope(rowIndex, resetFromBase, source);
        return editor;
    }

    // One row's folding banner: its Length field or a tail row's word at the left, its bin beside the chevron where the row can be taken off, and the row's controls inside.
    private PanelSection BuildRowSection(ImmutableArray<RowSpan<EnvelopeRow>> chain, int rowIndex)
    {
        Control? removeButton = null;
        if (CanRemoveRow(chain, rowIndex))
        {
            removeButton = BuildRemoveButton(rowIndex);
            _bannerControls.Add(removeButton);
        }

        var section = new PanelSection
        {
            Content = _editors[rowIndex],
            BannerLeftContent = chain[rowIndex].IsTail ? new BannerField { Label = TailLabel } : BuildLengthField(chain, rowIndex),
            BannerRightContent = removeButton,
        };
        section.PropertyChanged += (_, change) =>
        {
            if (change.Property == PanelSection.IsOpenProperty)
            {
                OnRowSectionToggled(rowIndex, section.IsOpen);
            }
        };
        _rowSections.Add(section);
        return section;
    }

    // A row's Length field with its word, as one of the banners' controls.
    private BannerField BuildLengthField(ImmutableArray<RowSpan<EnvelopeRow>> chain, int rowIndex)
    {
        var lengthBox = BuildFieldBox(chain, rowIndex, SpanLengthField);
        lengthBox.Width = FieldRows.FieldWidth;
        _bannerControls.Add(lengthBox);
        return new BannerField { Label = FieldRows.LengthLabel, Content = lengthBox };
    }

    // Writes each row's envelope into its controls, opens the open row and folds the rest, and draws the graph.
    private void ShowRowStates()
    {
        if (SharedChain(Subjects().Members) is not { } chain || _editors.Count != chain.Length)
        {
            BindGraph(null);
            return;
        }

        if (_openRowIndex >= chain.Length)
        {
            _openRowIndex = null;
        }

        for (int rowIndex = 0; rowIndex < chain.Length; rowIndex++)
        {
            _editors[rowIndex].Show(chain[rowIndex].Row.State);
            _editors[rowIndex].IsEnabled = !IsLockedRow(rowIndex);
        }

        for (int rowIndex = 0; rowIndex < _rowSections.Count; rowIndex++)
        {
            _rowSections[rowIndex].IsOpen = rowIndex == _openRowIndex;
        }

        BindGraph(chain);
    }

    // Opens one row and folds the others as its banner is pressed open, or leaves every row folded as the open one is pressed shut, and redraws the graph with the open row's handles.
    private void OnRowSectionToggled(int rowIndex, bool isOpen)
    {
        if (isOpen)
        {
            _openRowIndex = rowIndex;
            for (int otherIndex = 0; otherIndex < _rowSections.Count; otherIndex++)
            {
                _rowSections[otherIndex].IsOpen = otherIndex == rowIndex;
            }
        }
        else if (_openRowIndex == rowIndex)
        {
            _openRowIndex = null;
        }
        else
        {
            return;
        }

        RedrawGraph();
    }

    // Draws the spans the note plays on both graphs at the times their rows take over, the tail row cutting short the ones in front of it, the section's with the handles of the one row there is
    // or of the open row, or nothing.
    private void BindGraph(ImmutableArray<RowSpan<EnvelopeRow>>? chain)
    {
        if (chain is not { } spans)
        {
            Graph.Bind(null, [], null);
            MiniGraph.Bind([]);
            return;
        }

        var timing = GraphTiming();
        var rows = RowsOf(spans);
        var drawnRows = AutoRows.IndexesPlayedOn(rows, timing.NoteLengthTicks).Zip(AutoRows.PlayedOn(rows, timing.NoteLengthTicks), (index, row) => (Index: index, Row: row)).ToList();
        if (TailSpanOf(spans) is { } tailSpan)
        {
            drawnRows.RemoveAll(drawn => drawn.Row.OffsetTicks >= timing.TailTick);
            drawnRows.Add((spans.Length - 1, tailSpan.Row.WithOffsetTicks(timing.TailTick)));
        }

        var changes = EnvelopeChange.OfRows(timing.Tempos, timing.KeyOnTick, drawnRows.Select(drawn => drawn.Row));

        // Where the row with the handles stands among the drawn ones, or none where the note never plays it.
        int? handlesRowIndex = HandlesRowIndex(spans.Length);
        int drawnIndex = drawnRows.FindIndex(drawn => drawn.Index == handlesRowIndex);
        Graph.Bind((_shownOwner, handlesRowIndex), changes, drawnIndex == NoDrawnRowIndex ? null : drawnIndex);
        MiniGraph.Bind(changes);
    }

    // The row whose handles the graph shows: the one row there is, or the open row, or none - and none where that row is locked.
    private int? HandlesRowIndex(int rowCount)
    {
        int? rowIndex = IsRowAlone(rowCount) ? OffsetRows.FirstRowIndex : _openRowIndex;
        if (rowIndex is int index && IsLockedRow(index))
        {
            return null;
        }

        return rowIndex;
    }

    // Whether a row is the key-on row while it is locked.
    private bool IsLockedRow(int rowIndex)
    {
        return rowIndex == OffsetRows.FirstRowIndex && IsKeyOnRowLocked?.Invoke() == true;
    }

    // Writes a drag on the graph onto the row whose handles it moved.
    private void OnGraphEdited(object handle, Func<EnvelopeState, EnvelopeState> change)
    {
        if (SharedChain(Subjects().Members) is not { } chain)
        {
            return;
        }

        if (HandlesRowIndex(chain.Length) is not int rowIndex)
        {
            return;
        }

        EditRowEnvelope(rowIndex, change, handle);
    }

    // Changes one row's envelope on every subject, coalescing on the row and the control the change came from.
    private void EditRowEnvelope(int rowIndex, Func<EnvelopeState, EnvelopeState> change, object source)
    {
        CommitToSharedChain(chain => rowIndex < chain.Length ? chain.SetItem(rowIndex, chain[rowIndex] with { Row = chain[rowIndex].Row with { State = change(chain[rowIndex].Row.State) } }) : chain,
            (SectionParts.Rows, rowIndex, source));
    }

    // Puts one field of one row's envelope back at each subject's own base envelope for that row, a tail row's being the one the row in front of it holds.
    private void ResetRowEnvelope(int rowIndex, Func<EnvelopeState, EnvelopeState, EnvelopeState> resetFromBase, object source)
    {
        CommitEach(Subjects(), subject =>
        {
            var chain = ChainOf(subject);
            if (rowIndex >= chain.Length)
            {
                return chain;
            }

            var baseEnvelope = chain[rowIndex].IsTail
                ? chain[rowIndex - 1].Row.State
                : subject.BaseEnvelopeAt(AutoRows.StartTicksOn(RowsOf(chain), subject.CapacityTicks)[rowIndex]);
            return chain.SetItem(rowIndex, chain[rowIndex] with { Row = chain[rowIndex].Row with { State = resetFromBase(baseEnvelope, chain[rowIndex].Row.State) } });
        }, (SectionParts.Rows, rowIndex, source));
    }
}
