using System.Collections.Immutable;
using SpcStudio.Model;

namespace SpcStudio.Controls;

// The rows of a section that can be left without any - the pitch bend's, the vibrato's and the tremolo's: every row can be taken off, the revert button takes off all of them, and '+' puts the
// first one back.
public abstract class ClearableRows<TRow, THost> : SpanRows<TRow, THost> where TRow : struct, IOffsetRow<TRow> where THost : IListHost<TRow>
{
    // The row '+' puts in an empty section.
    protected abstract TRow FirstRow { get; }

    // One subject's spans with one more: the first row where it has none, and otherwise the last row split or a row added behind it.
    protected override ImmutableArray<RowSpan<TRow>>? WithNormalRowAdded(THost subject, ImmutableArray<RowSpan<TRow>> chain, int? shortestSplitTicks)
    {
        return chain.IsEmpty ? [new RowSpan<TRow>(null, FirstRow)] : base.WithNormalRowAdded(subject, chain, shortestSplitTicks);
    }

    // Any row can be taken off, the last one left too.
    protected override bool CanRemoveRow(ImmutableArray<RowSpan<TRow>> chain, int index)
    {
        return true;
    }

    // What the revert button leaves of the spans: none.
    protected override ImmutableArray<RowSpan<TRow>> RevertedChain(ImmutableArray<RowSpan<TRow>> chain)
    {
        return [];
    }

    // The count of the rows, one of them alone counted too.
    protected override int? BannerRowCount(int rowCount)
    {
        return rowCount;
    }
}
