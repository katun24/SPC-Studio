using Avalonia.Controls;
using Avalonia.Interactivity;
using SpcStudio.Controls;
using SpcStudio.Export;

namespace SpcStudio;

// The box that turns each of the MML export's optimizations on and off and sets how its lines are broken, reporting the whole set as each one changes.
public partial class MmlExportOptionsWindow : DialogWindow
{
    private const int LineLengthLimitStep = 1;

    private MmlExportOptions _options = MmlExportOptions.Default;
    private readonly BoundedField _lineLengthLimitField;
    private readonly BoundedField _barsPerLineField;

    // Each option's box, with how the option is read out of a set and written into one.
    private readonly OptionBox[] _optionBoxes;

    // Builds the box, each option's box going back to the option's default on a right-click.
    public MmlExportOptionsWindow()
    {
        InitializeComponent();
        _lineLengthLimitField = BoundedField.ForNumber(LineLengthLimitBox, MmlExportOptions.LineLengthLimitRange, MmlExportOptions.DefaultLineLengthLimit, () => LineLengthLimitStep);
        _barsPerLineField = BoundedField.ForNumberOrNone(BarsPerLineBox, MmlExportOptions.BarsPerLineRange);
        _optionBoxes =
        [
            new(LoopsBox, options => options.Loops, (options, isOn) => options with { Loops = isOn }),
            new(TransposedLoopsBox, options => options.TransposedLoops, (options, isOn) => options with { TransposedLoops = isOn }),
            new(LongNotesAndRestsAsLoopsBox, options => options.LongNotesAndRestsAsLoops, (options, isOn) => options with { LongNotesAndRestsAsLoops = isOn }),
            new(KeyOnRemoteCodeBox, options => options.KeyOnRemoteCode, (options, isOn) => options with { KeyOnRemoteCode = isOn }),
            new(RepeatedMidNoteCommandsAsRemoteCodeBox, options => options.RepeatedMidNoteCommandsAsRemoteCode,
                (options, isOn) => options with { RepeatedMidNoteCommandsAsRemoteCode = isOn }),
            new(HeldNotesAsLegatoBox, options => options.HeldNotesAsLegato, (options, isOn) => options with { HeldNotesAsLegato = isOn }),
            new(ArpeggiosAsFbBox, options => options.ArpeggiosAsFb, (options, isOn) => options with { ArpeggiosAsFb = isOn }),
            new(PitchEnvelopesBox, options => options.PitchEnvelopes, (options, isOn) => options with { PitchEnvelopes = isOn }),
            new(SingleChannelEchoChangesAsF403Box, options => options.SingleChannelEchoChangesAsF403, (options, isOn) => options with { SingleChannelEchoChangesAsF403 = isOn }),
            new(FuseSongLoopEndWithIntroBox, options => options.FuseSongLoopEndWithIntro, (options, isOn) => options with { FuseSongLoopEndWithIntro = isOn }),
            new(ShortenSongLoopToOneRepeatBox, options => options.ShortenSongLoopToOneRepeat, (options, isOn) => options with { ShortenSongLoopToOneRepeat = isOn }),
            new(TrimOneShotSamplesBox, options => options.TrimOneShotSamples, (options, isOn) => options with { TrimOneShotSamples = isOn }),
        ];
        foreach (var optionBox in _optionBoxes)
        {
            FieldResets.ResetsTo(optionBox.Box, () => optionBox.Read(MmlExportOptions.Default));
        }
    }

    // Builds the box showing the options given.
    public MmlExportOptionsWindow(MmlExportOptions options) : this()
    {
        _options = options;
        foreach (var optionBox in _optionBoxes)
        {
            optionBox.Box.IsChecked = optionBox.Read(options);
        }

        ShowWhetherLoopOptionsApply();
        _lineLengthLimitField.WriteValue(options.LineLengthLimit);
        if (options.BarsPerLine is int barsPerLine)
        {
            _barsPerLineField.WriteValue(barsPerLine);
        }

        _lineLengthLimitField.ValueChanged += OnLineFieldChanged;
        _barsPerLineField.ValueChanged += OnLineFieldChanged;
    }

    // Raised with the whole set as a box is ticked or a field changes.
    public event Action<MmlExportOptions>? OptionsChanged;

    // Reads every box into the set and reports it.
    private void OnOptionBoxChanged(object? sender, RoutedEventArgs e)
    {
        _options = _optionBoxes.Aggregate(_options, (options, optionBox) => optionBox.Write(options, optionBox.Box.IsChecked == true));
        ShowWhetherLoopOptionsApply();
        OptionsChanged?.Invoke(_options);
    }

    // Grays the boxes of the loops' own variations out while the loops' box is unticked: the transposed loops and the long notes and rests as loops.
    private void ShowWhetherLoopOptionsApply()
    {
        bool areLoopsWritten = LoopsBox.IsChecked == true;
        TransposedLoopsBox.IsEnabled = areLoopsWritten;
        LongNotesAndRestsAsLoopsBox.IsEnabled = areLoopsWritten;
    }

    // Reads both line fields into the set and reports it, the bar field's none reading as no breaks by bars.
    private void OnLineFieldChanged()
    {
        _options = _options with
        {
            LineLengthLimit = _lineLengthLimitField.Value,
            BarsPerLine = _barsPerLineField.Value,
        };
        OptionsChanged?.Invoke(_options);
    }

    // One option's check box, with how the option is read out of a set and written into one.
    private sealed record OptionBox(CheckBox Box, Func<MmlExportOptions, bool> Read, Func<MmlExportOptions, bool, MmlExportOptions> Write);
}
