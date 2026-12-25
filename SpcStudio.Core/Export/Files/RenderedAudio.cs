using SpcStudio.Audio;

namespace SpcStudio.Export;

// The points a song's or a sample's audio export renders: at the DSP's own rate, and a mixer level as a 16-bit point.
public static class RenderedAudio
{
    public const int SampleRate = (int)DspPoint.SampleRate;

    // A mixer level as a 16-bit point, full scale being the largest positive point.
    public static short ToPoint(float level)
    {
        return DspPoint.Rounded(level * short.MaxValue);
    }
}
