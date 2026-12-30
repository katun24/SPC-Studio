using System.IO;
using System.Runtime.InteropServices;
using SpcStudio.Model;

namespace SpcStudio.Audio;

// A WAV, MP3 or FLAC file read as its channels of points at the file's own rate, two at most, a file faster than the SNES can play converted down to a
// rate it can, or refused where it cannot be read - for the Audio Editor and for importing samples alike.
public static class AudioFileReader
{
    public const string Mp3Extension = ".mp3";
    public const string FlacExtension = ".flac";
    private const string UnreadableFileMessage = "The file could not be read as WAV, MP3 or FLAC audio.";
    private const string FilePatternSeparator = ";";
    private const string AnyFileNamePattern = "*";
    private const int ConvertedRateHz = 96000;

    private static readonly double MaxPlayableRateHz = SnesPitch.HzOfPitchRegister(SnesPitch.MaxPitchRegister);

    // The extensions of the files read as audio, in the order the file pickers list them.
    public static readonly string[] Extensions = [Sample.WavExtension, Mp3Extension, FlacExtension];

    // The file picker patterns of the files read as audio, one after another.
    public static readonly string FilePatterns = FilePatternsOf(Extensions);

    // Each audio file type's own line of a file picker's filter, one after another.
    public static readonly string TypeFilters = DialogFilters.WavAudio + DialogFilters.Separator + DialogFilters.Mp3Audio + DialogFilters.Separator + DialogFilters.FlacAudio;

    // The Audio Editor's file picker filter: the three types together, each alone, and every file.
    public static readonly string DialogFilter = $"Audio files ({FilePatterns}){DialogFilters.Separator}{FilePatterns}" + DialogFilters.Separator + TypeFilters
        + DialogFilters.Separator + DialogFilters.AllFiles;

    // The file picker patterns of a run of extensions, one after another.
    public static string FilePatternsOf(IEnumerable<string> extensions)
    {
        return string.Join(FilePatternSeparator, extensions.Select(extension => AnyFileNamePattern + extension));
    }

    // Whether a file's extension says it is read as audio rather than as BRR blocks.
    public static bool IsAudioFile(string path)
    {
        return Extensions.Any(extension => FileExtension.Matches(path, extension));
    }

    // Reads a file's audio, converted down to a rate the SNES can play where it is faster.
    public static OpenedAudio Read(string path)
    {
        return FromBytes(Path.GetFileName(path), File.ReadAllBytes(path));
    }

    // A file's audio from its bytes already in hand, in its own channels or two where it has more, converted down to a rate the SNES can play where it
    // is faster.
    public static OpenedAudio FromBytes(string fileName, byte[] fileBytes)
    {
        var (channels, rateHz) = Decoded(fileBytes);
        if (rateHz <= MaxPlayableRateHz)
        {
            return new OpenedAudio(fileName, channels, rateHz);
        }

        double rateFraction = ConvertedRateHz / (double)rateHz;
        return new OpenedAudio(fileName, [.. channels.Select(points => PointResampler.Resampled(points, rateFraction))], ConvertedRateHz);
    }

    // A file's bytes decoded to its channels of points, two at most, at the file's own rate, or refused where they hold no audio the decoders can read.
    private static (short[][] Channels, int RateHz) Decoded(byte[] fileBytes)
    {
        if (spc_audio_decode(fileBytes, (nuint)fileBytes.Length, out IntPtr decodedPoints, out ulong pointCount, out uint rateHz, out uint channelCount) == 0)
        {
            throw new InvalidDataException(UnreadableFileMessage);
        }

        try
        {
            ulong interleavedCount = pointCount * channelCount;
            if (pointCount == 0 || channelCount == 0 || interleavedCount > (ulong)Array.MaxLength)
            {
                throw new InvalidDataException(UnreadableFileMessage);
            }

            var interleaved = new short[interleavedCount];
            Marshal.Copy(decodedPoints, interleaved, 0, interleaved.Length);
            return (Deinterleaved(interleaved, (int)channelCount), (int)rateHz);
        }
        finally
        {
            spc_audio_free_decoded(decodedPoints);
        }
    }

    // Points interleaved across a number of channels, each channel's points apart.
    private static short[][] Deinterleaved(short[] interleaved, int channelCount)
    {
        int pointCount = interleaved.Length / channelCount;
        var channels = new short[channelCount][];
        for (int channel = 0; channel < channelCount; channel++)
        {
            channels[channel] = new short[pointCount];
            for (int point = 0; point < pointCount; point++)
            {
                channels[channel][point] = interleaved[point * channelCount + channel];
            }
        }

        return channels;
    }

    // Decodes a whole file held in memory to 16-bit points at its own rate in its own channels, two at most, interleaved, answering non-zero where it
    // could.
    [DllImport(MiniAudioOutput.NativeLibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int spc_audio_decode(byte[] fileBytes, nuint byteCount, out IntPtr points, out ulong pointCount, out uint sampleRate,
        out uint channelCount);

    // Frees the points a decode handed back.
    [DllImport(MiniAudioOutput.NativeLibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern void spc_audio_free_decoded(IntPtr points);
}
