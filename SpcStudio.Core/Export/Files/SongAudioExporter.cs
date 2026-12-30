using SpcStudio.Audio;
using SpcStudio.Model;

namespace SpcStudio.Export;

// Renders a song to a 16-bit stereo audio file at the DSP's own rate, through a mixer of its own fed the same events playback is.
public static class SongAudioExporter
{
    private const double TailSeconds = 3.0;
    private const double LoudestSilenceDecibels = -70.0;
    private const double DecibelsPerFactorOfTen = 20.0;

    // The loudest point past the song's end that is too quiet to be heard.
    private static readonly short LoudestSilentPoint = (short)(short.MaxValue * Math.Pow(10, LoudestSilenceDecibels / DecibelsPerFactorOfTen));

    // Renders the song once from tick 0 to an end tick, its notes cut where the export under the options cuts them, reporting seconds rendered out of the
    // song's own, and writes a file of the format given only once all of it is rendered, so a cancelled render writes nothing.
    public static void Write(Song song, int endTick, MmlExportOptions exportOptions, AudioFileFormat format, string path, Action<int, int>? progress = null,
        CancellationToken cancel = default)
    {
        var (points, frameCount) = Render(song, endTick, exportOptions, progress, cancel);

        cancel.ThrowIfCancellationRequested();

        format.Write(path, points, frameCount * IAudioSource.ChannelsPerFrame, IAudioSource.ChannelsPerFrame);
    }

    // The song's interleaved points with what is too quiet to be heard taken off the tail's end, and how many frames are left.
    private static (short[] Points, int FrameCount) Render(Song song, int endTick, MmlExportOptions exportOptions, Action<int, int>? progress, CancellationToken cancel)
    {
        var (events, songFrames) = SequenceBuilder.BuildIgnoringMuting(song, exportOptions, endTick);

        var mixer = new BrrMixer(RenderedAudio.SampleRate);
        mixer.StartSequence(events, songFrames);

        long tailFrames = (long)(TailSeconds * RenderedAudio.SampleRate);
        int renderFrames = (int)Math.Min(songFrames + tailFrames, int.MaxValue / IAudioSource.ChannelsPerFrame);
        var points = new short[renderFrames * IAudioSource.ChannelsPerFrame];

        int totalSeconds = (int)Math.Max(1, songFrames / RenderedAudio.SampleRate);
        progress?.Invoke(0, totalSeconds);

        mixer.ReadFrames(renderFrames, (chunkLevels, frame, chunkFrames) =>
        {
            for (int index = 0; index < chunkFrames * IAudioSource.ChannelsPerFrame; index++)
            {
                points[frame * IAudioSource.ChannelsPerFrame + index] = RenderedAudio.ToPoint(chunkLevels[index]);
            }

            progress?.Invoke((int)Math.Min((frame + chunkFrames) / RenderedAudio.SampleRate, totalSeconds), totalSeconds);
        }, cancel);

        int tailStartPoint = (int)Math.Min(songFrames, renderFrames) * IAudioSource.ChannelsPerFrame;
        int silentEndFrames = DspPoint.TrailingSilentCount(points.AsSpan(tailStartPoint), LoudestSilentPoint) / IAudioSource.ChannelsPerFrame;
        return (points, renderFrames - silentEndFrames);
    }
}
