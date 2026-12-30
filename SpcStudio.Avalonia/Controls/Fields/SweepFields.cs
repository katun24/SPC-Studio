using SpcStudio.Model;

namespace SpcStudio.Controls;

// The two sweeps' own fields, fresh rows and lists of rows, written once for both panels.
public static class SweepFields
{
    private const string RateLabel = "Rate";
    private const string ExtentLabel = "Extent";
    private const string AmountLabel = "Amount";
    private const int FreshRate = 12;
    private const int FreshVibratoExtent = 64;
    private const int FreshTremoloAmount = 64;

    private static readonly RowSectionTooltips VibratoTooltips = new(Tooltips.AddVibratoRow, Tooltips.ClearVibrato);
    private static readonly RowSectionTooltips TremoloTooltips = new(Tooltips.AddTremoloRow, Tooltips.ClearTremolo);

    // The vibrato's three: Rate, Extent and Fade, the Extent and the Fade each held to the other's limit.
    private static readonly IReadOnlyList<SweepField<VibratoRow>> VibratoFields =
    [
        new(RateLabel, row => row.Rate, (row, rate) => row with { Rate = rate }, (_, _) => SnesVibrato.Range(VibratoSetting.Rate)),
        new(ExtentLabel, row => row.Extent, (row, extent) => row with { Extent = extent },
            (rows, index) => new ValueRange(SnesVibrato.MinExtentOf(rows[index]), SnesVibrato.Range(VibratoSetting.Extent).Max)),
        new(FieldRows.FadeLabel, row => row.FadeTicks, (row, fadeTicks) => row with { FadeTicks = fadeTicks },
            (rows, index) => new ValueRange(SnesVibrato.Range(VibratoSetting.Fade).Min, SnesVibrato.MaxFadeIn(rows, index)))
        {
            IsLocked = SnesVibrato.IsFadeTaken,
        },
    ];

    // The tremolo's two: Rate and Amount.
    private static readonly IReadOnlyList<SweepField<TremoloRow>> TremoloFields =
    [
        new(RateLabel, row => row.Rate, (row, rate) => row with { Rate = rate }, (_, _) => SnesTremolo.Range(TremoloSetting.Rate)),
        new(AmountLabel, row => row.Amount, (row, amount) => row with { Amount = amount }, (_, _) => SnesTremolo.Range(TremoloSetting.Amount)),
    ];

    // The vibrato's rows over the subjects they edit.
    public static SweepRows<VibratoRow> VibratoRows(ListSectionParts parts, Func<RowSubjects<IListHost<VibratoRow>>> subjects, InertClaim? inertClaim = null)
    {
        return new SweepRows<VibratoRow>
        {
            SectionParts = parts,
            SectionTooltips = VibratoTooltips,
            Fields = VibratoFields,
            FreshRow = new VibratoRow(OffsetRows.FirstOffsetTicks, FreshRate, FreshVibratoExtent),
            FreshRowBehind = row => row with { IsOff = false, FadeTicks = SnesVibrato.MinFadeTicks },
            IsOff = row => row.IsOff,
            WithRowOff = SnesVibrato.WithRowOff,
            Subjects = subjects,
            InertClaim = inertClaim,
        };
    }

    // The tremolo's rows over the subjects they edit.
    public static SweepRows<TremoloRow> TremoloRows(ListSectionParts parts, Func<RowSubjects<IListHost<TremoloRow>>> subjects, InertClaim? inertClaim = null)
    {
        return new SweepRows<TremoloRow>
        {
            SectionParts = parts,
            SectionTooltips = TremoloTooltips,
            Fields = TremoloFields,
            FreshRow = new TremoloRow(OffsetRows.FirstOffsetTicks, FreshRate, FreshTremoloAmount),
            FreshRowBehind = row => row with { IsOff = false },
            IsOff = row => row.IsOff,
            WithRowOff = (rows, index, isOff) => rows.SetItem(index, rows[index] with { IsOff = isOff }),
            Subjects = subjects,
            InertClaim = inertClaim,
        };
    }
}
