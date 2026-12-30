namespace SpcStudio.Audio;

// The sample editor's own playback: a stretch of one sample's audio, stepped through at a pitch register and read through the DSP's gaussian
// interpolation as a voice reads them, summed straight into the mixer's main buses, wrapping to a loop point or stopping at the end.
public sealed class SamplePreview : PointPreview
{
    private readonly GaussianWindow _interpolation = new();
    private readonly Func<int?> _readNextPoint;
    private BrrSample? _audio;
    private BrrSample? _audioAtNextWrap;
    private int _pitchRegister;

    // Builds the preview, handing its interpolation the one reader of points it takes them through.
    public SamplePreview()
    {
        _readNextPoint = ReadNextPoint;
    }

    // Starts previewing a stretch of audio at a pitch register, wrapping back to a loop point at the end or stopping there where the loop is negative.
    public void Start(BrrSample audio, int start, int end, int loopPoint, int pitchRegister)
    {
        lock (PreviewLock)
        {
            LoadAudio(audio);
            SetRangeAndPitch(audio.Points, start, end, loopPoint, pitchRegister);
            StartFromRangeStart();
        }
    }

    // Starts previewing a sample whole from its first point at the pitch register the Sample Editor plays it at, wrapping back to its loop point where it loops.
    public void StartWhole(Sample sample)
    {
        StartWholeWrappingTo(sample, LoopPointOfWhole(sample.Decoded.DoesLoop, sample.Decoded.LoopStartPoint));
    }

    // Starts previewing a sample whole from its first point at the pitch register the Sample Editor plays it at, over and over, as Shift with Play loops it.
    public void StartWholeLooped(Sample sample)
    {
        StartWholeWrappingTo(sample, LoopPointOfWholeLooped(sample.Decoded.DoesLoop, sample.Decoded.LoopStartPoint));
    }

    // Re-aims a loaded preview at new audio, a new range and a new pitch register, the audio taken up at once, at the same moment of it where it is the
    // same audio at another rate - the new rate over the old one.
    public void Retarget(BrrSample audio, int start, int end, int loopPoint, int pitchRegister, double newRateOverOld)
    {
        RetargetLoaded(audio, start, end, loopPoint, pitchRegister, newAudio => TakeAudioAtRate(newAudio, newRateOverOld));
    }

    // Re-aims a loaded preview at new audio, a new range and a new pitch register, the audio waiting for the preview's own loop wrap where it is
    // looping and playing.
    public void RetargetAtLoop(BrrSample audio, int start, int end, int loopPoint, int pitchRegister)
    {
        RetargetLoaded(audio, start, end, loopPoint, pitchRegister, TakeAudioAtLoopWrap);
    }

    // Sums the preview's next points into a stretch of the main buses, centered, and answers how many of the stretch's frames it sounded.
    internal int MixInto(float[] left, float[] right, int start, int count)
    {
        lock (PreviewLock)
        {
            if (!IsSounding || Points is null)
            {
                return 0;
            }

            for (int i = 0; i < count; i++)
            {
                float nextPointLevel = DspPoint.ToLevel(_interpolation.InterpolatedPoint);
                left[start + i] += nextPointLevel;
                right[start + i] += nextPointLevel;
                if (!_interpolation.TryAdvance(_pitchRegister, _readNextPoint))
                {
                    IsSounding = false;
                    return i + 1;
                }
            }

            return count;
        }
    }

    // Empties the interpolation window, as a key-on does.
    protected override void ClearReadHistory()
    {
        _interpolation.Clear();
    }

    // Lets go of the audio and of any staged for the wrap.
    protected override void OnStopped()
    {
        _audioAtNextWrap = null;
        _audio = null;
    }

    // Starts previewing a sample whole from its first point at the pitch register the Sample Editor plays it at, wrapping back to a loop point at its end.
    private void StartWholeWrappingTo(Sample sample, int loopPoint)
    {
        Start(sample.Decoded, start: 0, end: sample.Decoded.Points.Length, loopPoint, sample.PreviewPitchRegister);
    }

    // The next point the interpolation takes in, wrapping to the loop point and taking up audio waiting for the wrap there, or null at the end of a
    // preview that does not loop.
    private int? ReadNextPoint()
    {
        if (HasEnded())
        {
            return null;
        }

        var passBefore = Points!;
        if (TryWrapAtEnd())
        {
            TakeAudioWaitingForWrap();
            DecodeNextLoopPassAtOwnLoop(passBefore);
        }

        return Points![Position++];
    }

    // Re-aims a loaded preview at new audio, a new range and a new pitch register, the audio handed over as the re-aim asks, and leaves an unloaded
    // one alone.
    private void RetargetLoaded(BrrSample audio, int start, int end, int loopPoint, int pitchRegister, Action<BrrSample> takeAudio)
    {
        WhileLoaded(() =>
        {
            SetRangeAndPitch(audio.Points, start, end, loopPoint, pitchRegister);
            takeAudio(audio);
            KeepPositionInRange();
        });
    }

    // Holds audio and the points it is read through.
    private void LoadAudio(BrrSample audio)
    {
        _audio = audio;
        Points = audio.PointsForPlayback();
    }

    // Reads from new audio at once, dropping any that was waiting for the wrap.
    private void TakeAudio(BrrSample audio)
    {
        LoadAudio(audio);
        _audioAtNextWrap = null;
    }

    // Reads from new audio at once, the position moved to the same moment of it by the new rate over the old one.
    private void TakeAudioAtRate(BrrSample audio, double newRateOverOld)
    {
        TakeAudio(audio);
        Position = Sample.PointAfterRateChange(Position, newRateOverOld);
    }

    // Stages new audio for the loop wrap where the preview is looping and playing, and takes it at once otherwise.
    private void TakeAudioAtLoopWrap(BrrSample audio)
    {
        if (LoopPoint != NoLoop && IsSounding)
        {
            _audioAtNextWrap = audio;
            return;
        }

        TakeAudio(audio);
    }

    // Holds a range and a loop point to the points they are over and takes the pitch register to step at.
    private void SetRangeAndPitch(short[] points, int start, int end, int loopPoint, int pitchRegister)
    {
        SetRange(points.Length, start, end, loopPoint);
        _pitchRegister = pitchRegister;
    }

    // Takes up any audio waiting for the wrap, the range and the position held to it.
    private void TakeAudioWaitingForWrap()
    {
        if (_audioAtNextWrap is not { } waiting)
        {
            return;
        }

        TakeAudio(waiting);
        End = Math.Min(End, waiting.Points.Length);
        if (Position >= waiting.Points.Length)
        {
            Position = 0;
        }
    }

    // Decodes the audio's next loop pass over the points it is read through where the wrap is the audio's own, from its last point back to its loop point.
    private void DecodeNextLoopPassAtOwnLoop(short[] passBefore)
    {
        if (_audio is not { } audio || LoopPoint != audio.LoopStartPoint || End != audio.Points.Length)
        {
            return;
        }

        audio.DecodeNextLoopPass(passBefore, Points!);
    }
}
