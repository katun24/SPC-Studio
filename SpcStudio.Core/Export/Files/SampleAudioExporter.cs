using SpcStudio.Audio;

namespace SpcStudio.Export;

// Renders a sample to a 16-bit mono audio file at the DSP's own rate, once from its first point to its last, as the Sample Editor's play button sounds it.
public static class SampleAudioExporter
{
    private const int MonoChannelsPerFrame = 1;
    private const int RenderChunkFrames = 4096;

    // Renders a sample and writes it to a file of the format given.
    public static void Write(Sample sample, AudioFileFormat format, string path)
    {
        var points = Render(sample);
        format.Write(path, points, points.Length, MonoChannelsPerFrame);
    }

    // A sample's points stepped through once, at the pitch register the Sample Editor plays it at and through the preview's interpolation, as 16-bit
    // points.
    private static short[] Render(Sample sample)
    {
        var preview = new SamplePreview();
        preview.Start(sample.Decoded, start: 0, end: sample.Decoded.Points.Length, PointPreview.NoLoop, sample.PreviewPitchRegister);

        var points = new List<short>();
        var levels = new float[RenderChunkFrames];
        var unusedRightLevels = new float[RenderChunkFrames];
        int chunkFrameCount;
        do
        {
            Array.Clear(levels);
            Array.Clear(unusedRightLevels);
            chunkFrameCount = preview.MixInto(levels, unusedRightLevels, 0, RenderChunkFrames);
            points.AddRange(levels.Take(chunkFrameCount).Select(RenderedAudio.ToPoint));
        }
        while (chunkFrameCount == RenderChunkFrames);

        return [.. points];
    }
}
