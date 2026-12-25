using SpcStudio.Audio;
using SpcStudio.Controls;
using SpcStudio.Model;

namespace SpcStudio;

// The sample editor's preview: the song's mixer's sample preview, driven by the waveform's shared transport and started and re-aimed on the sample
// showing at the Pitch row's rate, and the drop-down rows' auditions.
public partial class SampleEditorWindow
{
    private BrrMixer? _previewMixer;
    private int? _previewSampleId;

    // Points the window at the mixer previews play through, or at none where there is no audio device.
    public void SetPreviewMixer(BrrMixer? mixer)
    {
        _previewMixer = mixer;
    }

    // Ties the waveform's shared transport to the mixer's sample preview, forgetting which sample plays whenever it stops.
    private WavePreviewTransport BuildWavePreview()
    {
        var wavePreview = new WavePreviewTransport(this, Waveform, Transport, () => _previewMixer?.Preview, StartPreviewOn, RetargetPreviewOn);
        wavePreview.Stopped += () => _previewSampleId = null;
        return wavePreview;
    }

    // Starts the mixer's sample preview on a span of the sample showing, at the pitch register the Pitch row sets.
    private void StartPreviewOn(WavePreviewTransport.WaveSpan span)
    {
        AimPreviewAtSample((preview, sample) =>
        {
            _previewSampleId = sample.Id;
            preview.Start(sample.Decoded, span.StartPoint, span.EndPoint, span.LoopPoint, sample.PreviewPitchRegister);
        });
    }

    // Re-aims the mixer's sample preview at a span of the sample showing: the rack's own writes waiting for the loop to wrap, and every other taken up at
    // once, at the same moment of points at a new rate - the new rate over the old one.
    private void RetargetPreviewOn(WavePreviewTransport.WaveSpan span, double newRateOverOld)
    {
        AimPreviewAtSample((preview, sample) =>
        {
            if (_isRackWriting)
            {
                preview.RetargetAtLoop(sample.Decoded, span.StartPoint, span.EndPoint, span.LoopPoint, sample.PreviewPitchRegister);
                return;
            }

            preview.Retarget(sample.Decoded, span.StartPoint, span.EndPoint, span.LoopPoint, sample.PreviewPitchRegister, newRateOverOld);
        });
    }

    // Hands the mixer's sample preview and the sample showing to a step, where there are both.
    private void AimPreviewAtSample(Action<SamplePreview, Sample> aim)
    {
        if (_previewMixer is { } mixer && CurrentSample is { } sample)
        {
            aim(mixer.Preview, sample);
        }
    }

    // Plays a drop-down row's sample whole from its start at its own rate, looping where it loops, for as long as the row's play button is held, in place of
    // any preview.
    private void AuditionSampleRow(int index)
    {
        if (_previewMixer is not { } mixer || SampleBox.Items[index] is not DropDownRow row || _song?.SampleById(row.Id) is not { } sample)
        {
            return;
        }

        _wavePreview.Stop();
        mixer.Preview.StartWhole(sample);
    }

    // Numbers the ruler in the time the preview takes to play a sample, at its pitch.
    private void ShowRulerTime(Sample? sample)
    {
        if (sample is null)
        {
            return;
        }

        WaveFrame.Ruler.SetPointsPerSecond(SnesPitch.HzOfPitchRegister(sample.PreviewPitchRegister));
    }
}
