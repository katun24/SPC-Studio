namespace SpcStudio.Audio;

// The Audio Editor's own playback: a stretch of an opened file's points played as they are at the file's rate, or a multiple of it, under a volume,
// converted to the device's rate - a mono file the same on both sides, a stereo one each channel on its own side or the one heard alone on both - wrapping
// to a loop point or stopping at the end.
public sealed class AudioFilePreview : PointPreview, IAudioSource
{
    private const int NoRateYet = 1;

    private readonly int _deviceRateHz;
    private readonly StereoResampler _resampler = new(NoRateYet);
    private short[][] _channels = [];
    private int? _channelHeardAlone;
    private int _rateHz = NoRateYet;
    private double _playbackSpeed = 1;
    private float _playbackGain = StereoResampler.UnityGain;

    // Builds the preview for a device running at a rate.
    public AudioFilePreview(int deviceRateHz)
    {
        _deviceRateHz = deviceRateHz;
    }

    // The points handed the device so far, less the ones still waiting in the rate conversion.
    protected override int PlayedPosition
    {
        get
        {
            return Math.Max(0, Position - _resampler.AvailableSamples);
        }
    }

    // Plays a channel on both sides in place of each channel on its own, or each on its own again for null.
    public void HearChannelAlone(int? channel)
    {
        lock (PreviewLock)
        {
            _channelHeardAlone = channel;
        }
    }

    // Scales what is played by a gain between silence and one.
    public void SetPlaybackVolume(double gain)
    {
        lock (PreviewLock)
        {
            _playbackGain = (float)gain;
        }
    }

    // Plays the file at a multiple of its own rate, which moves its pitch with its speed.
    public void SetPlaybackSpeed(double speed)
    {
        lock (PreviewLock)
        {
            _playbackSpeed = speed;
            ApplyStep();
        }
    }

    // Starts previewing a stretch of a file's audio, wrapping back to a loop point at the end or stopping there where the loop is negative.
    public void Start(OpenedAudio audio, int start, int end, int loopPoint)
    {
        lock (PreviewLock)
        {
            LoadChannels(audio);
            _rateHz = audio.RateHz;
            ApplyStep();
            SetRange(audio.PointCount, start, end, loopPoint);
            StartFromRangeStart();
        }
    }

    // Plays other audio of the same length and rate in place of a loaded preview's, on from where it is.
    public void PlayInstead(OpenedAudio audio)
    {
        WhileLoaded(() => LoadChannels(audio));
    }

    // Re-aims a loaded preview at a new range of the same audio, a position left outside it going back to its start.
    public void Retarget(int start, int end, int loopPoint)
    {
        WhileLoaded(() =>
        {
            SetRange(Points!.Length, start, end, loopPoint);
            KeepPositionInRange();
        });
    }

    // Fills a run of the device's buffer with the preview's next frames at the device's rate, or with silence while nothing plays.
    public int Read(float[] buffer, int offset, int count)
    {
        lock (PreviewLock)
        {
            return _resampler.ReadOrSilence(buffer, offset, count, IsSounding && Points is not null, FillUpTo, _playbackGain);
        }
    }

    // Takes audio's channels as the ones played.
    private void LoadChannels(OpenedAudio audio)
    {
        _channels = audio.Channels;
        Points = audio.Channels[OpenedAudio.LeftChannel];
    }

    // Reads the file's points at its rate times the playback speed for every frame of the device's rate.
    private void ApplyStep()
    {
        _resampler.Step = _rateHz * _playbackSpeed / _deviceRateHz;
    }

    // Empties the rate conversion, so the next frames start on the next point.
    protected override void ClearReadHistory()
    {
        _resampler.Reset();
    }

    // Puts the next points into the rate conversion, each side's from the channel it plays, until it holds a number of them.
    private void FillUpTo(int pointsNeeded)
    {
        _resampler.EnsureCapacity(pointsNeeded);
        short[] leftSidePoints = ChannelOnSide(OpenedAudio.LeftChannel);
        short[] rightSidePoints = ChannelOnSide(OpenedAudio.RightChannel);
        while (_resampler.AvailableSamples < pointsNeeded)
        {
            int? point = NextPoint();
            _resampler.Left[_resampler.AvailableSamples] = LevelAt(leftSidePoints, point);
            _resampler.Right[_resampler.AvailableSamples] = LevelAt(rightSidePoints, point);
            _resampler.AvailableSamples++;
        }
    }

    // The channel a side of the device plays: the one heard alone where there is one and the side's own otherwise, held inside the channels loaded.
    private short[] ChannelOnSide(int side)
    {
        return _channels[Math.Min(_channelHeardAlone ?? side, _channels.Length - 1)];
    }

    // The next point to play, wrapping to the loop point at the end, or null past the end of a preview that does not loop, which stops it.
    private int? NextPoint()
    {
        if (HasEnded())
        {
            IsSounding = false;
            return null;
        }

        TryWrapAtEnd();
        return Position++;
    }

    // A channel's point as the device's level, or silence for no point.
    private static float LevelAt(short[] points, int? point)
    {
        return point is int index ? DspPoint.ToLevel(points[index]) : 0;
    }
}
