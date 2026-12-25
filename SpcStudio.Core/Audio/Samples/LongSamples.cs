using System.IO;

namespace SpcStudio.Audio;

// The length past which a sample is long, which importing a .wav, an .mp3 or a .flac and taking a sample out of the Audio Editor both ask about first.
public static class LongSamples
{
    public const int LongestUnaskedSeconds = 1;

    // Whether a run of points at a rate lasts longer than a sample normally does.
    public static bool IsLong(int pointCount, int rateHz)
    {
        return IsLongSeconds(pointCount / (double)rateHz);
    }

    // Whether a file is a .wav, an .mp3 or a .flac that lasts longer than a sample normally does, a file that cannot be read being left for the import to
    // refuse.
    public static bool IsLongFile(string path)
    {
        if (!AudioFileReader.IsAudioFile(path))
        {
            return false;
        }

        try
        {
            var audio = AudioFileReader.Read(path);
            return IsLong(audio.PointCount, audio.RateHz);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Whether a length in seconds is longer than a sample normally runs.
    private static bool IsLongSeconds(double seconds)
    {
        return seconds > LongestUnaskedSeconds;
    }
}
