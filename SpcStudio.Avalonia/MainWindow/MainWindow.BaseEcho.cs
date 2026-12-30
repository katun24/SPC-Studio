using Avalonia.Controls;
using SpcStudio.Controls;
using SpcStudio.Model;

namespace SpcStudio;

// The Song panel's BASE ECHO: the Echo Setup cell at the song's start, put down by the banner's '+' and taken away by its revert, its delay, feedback
// and filter, and the Echo Volume lane's first region.
public partial class MainWindow
{
    private const int StartRunRowCount = 1;
    private const int NoStartRunRowCount = 0;

    // BASE ECHO's four slider rows: the start cell's delay and feedback, and the echo volume's two sides at the song's start.
    private LaneStartField[] BaseEchoFields()
    {
        return
        [
            BaseEchoRunField(EchoSetting.Delay, BaseEchoDelaySlider, BaseEchoDelayBox),
            BaseEchoRunField(EchoSetting.Feedback, BaseEchoFeedbackSlider, BaseEchoFeedbackBox),
            FirstRegionField(EchoVolumes, BaseEchoLeftSlider, BaseEchoLeftBox),
            BaseEchoField(EchoVolumes, EchoSetting.VolumeRight, BaseEchoRightSlider, BaseEchoRightBox, () => _song.BaseEchoVolume(EchoSetting.VolumeRight),
                (source, value) => ApplyFirstRegion(EchoVolumes, source, EchoVolumes.BaseValue, null, value)),
        ];
    }

    // A row showing and setting one setting of the Echo Setup cell at the song's start.
    private LaneStartField BaseEchoRunField(EchoSetting setting, Slider slider, TextBox box)
    {
        return BaseEchoField(EchoUnits, setting, slider, box, () => _song.EchoUnitStateAt(0)[setting], (source, value) => ApplyBaseEchoRunSetting(setting, value, source));
    }

    // A row showing and setting one echo setting at the song's start, shown over the setting's shown range with the driver's default, the value it reads
    // and writes being the one the song holds.
    private static LaneStartField BaseEchoField(ChangeLane lane, EchoSetting setting, Slider slider, TextBox box, Func<int> heldValue, Action<Control, int> writeHeldValue)
    {
        return new(lane, slider, box, SnesEcho.ShownRange(setting), () => SnesEcho.ShownValueOf(setting, heldValue()), () => SnesEcho.ShownValueOf(setting, SnesEcho.Default(setting)),
            (source, value) => writeHeldValue(source, SnesEcho.HeldValueOf(setting, value)));
    }

    // Hooks up the banner's '+' and revert, and the coefficient boxes' typing and their losing the focus.
    private void WireBaseEcho()
    {
        BaseEchoSection.AddRequested += (_, _) => EchoUnits.SetStartUnit(true, BaseEchoSection);
        BaseEchoSection.RevertRequested += (_, _) => EchoUnits.SetStartUnit(false, BaseEchoSection);
        BaseEchoFilter.Typed += OnBaseEchoFilterTyped;
        BaseEchoFilter.LostFocus += (_, _) => ShowBaseEchoRun(null);
    }

    // Writes whether the Echo Setup lane holds a cell at the song's start into the banner, and that cell's filter into the coefficient boxes, leaving alone
    // the box an edit came from.
    private void ShowBaseEchoRun(object? source)
    {
        bool hasStartRun = EchoUnits.HasStartUnit;
        BaseEchoSection.RowCount = hasStartRun ? StartRunRowCount : NoStartRunRowCount;
        BaseEchoSection.CanRevert = hasStartRun;
        FlagGuard.RunWithFlagSet(ref _isWritingFieldsFromSong, () => BaseEchoFilter.Show(_song.FilterCoefficients(_song.EchoUnitStateAt(0).Filter), source));
    }

    // Points the cell at the song's start at the filter the coefficient boxes describe, as they are typed.
    private void OnBaseEchoFilterTyped(TextBox box)
    {
        if (_isWritingFieldsFromSong || FilterIndexIn(BaseEchoFilter) is not int filterIndex)
        {
            return;
        }

        ApplyBaseEchoRunSetting(EchoSetting.Filter, filterIndex, box);
    }

    // Writes one setting of the Echo Setup cell at the song's start, and into a cell editor open on that cell.
    private void ApplyBaseEchoRunSetting(EchoSetting setting, int value, Control source)
    {
        ApplyEchoRunSetting(0, setting, value, source);
        ReopenCellOnSongStart(EchoUnits);
    }
}
