using System.IO;
using SpcStudio.Model;

namespace SpcStudio.Export;

// Writing constant-bitrate .mp3 files of 16-bit points at the DSP's own rate, encoded by LAME a chunk at a time.
public static class Mp3Writer
{
    public const string DialogFilter = DialogFilters.Mp3Audio + DialogFilters.Separator + DialogFilters.AllFiles;
    private const int KilobitsPerSecond = 320;
    private const int ChunkFrames = 4096;
    private const string EncodingFailedMessage = "The audio could not be encoded as MP3.";

    // Encodes the first points given, in frames of the channel count given, and writes them to a file.
    public static void Write(string path, short[] points, int pointCount, int channelsPerFrame)
    {
        IntPtr encoder = Mp3Native.spc_mp3_open(RenderedAudio.SampleRate, channelsPerFrame, KilobitsPerSecond);
        if (encoder == IntPtr.Zero)
        {
            throw new InvalidOperationException(EncodingFailedMessage);
        }

        try
        {
            using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
            WriteEncoded(encoder, stream, points, pointCount / channelsPerFrame, channelsPerFrame);
        }
        finally
        {
            Mp3Native.spc_mp3_close(encoder);
        }
    }

    // Encodes a count of frames of points a chunk at a time and then what the encoder still holds, writing the bytes of each to a stream, and then
    // writes the finished tag frame over the stream's first frame.
    private static void WriteEncoded(IntPtr encoder, Stream stream, short[] points, int frameCount, int channelsPerFrame)
    {
        var encodedBytes = new byte[Mp3Native.spc_mp3_encoded_size_limit(ChunkFrames)];
        for (int firstFrame = 0; firstFrame < frameCount; firstFrame += ChunkFrames)
        {
            int chunkFrameCount = Math.Min(ChunkFrames, frameCount - firstFrame);
            WriteBytes(stream, encodedBytes, Mp3Native.spc_mp3_encode(encoder, ref points[firstFrame * channelsPerFrame], chunkFrameCount, encodedBytes, encodedBytes.Length));
        }

        WriteBytes(stream, encodedBytes, Mp3Native.spc_mp3_flush(encoder, encodedBytes, encodedBytes.Length));

        stream.Seek(0, SeekOrigin.Begin);
        WriteBytes(stream, encodedBytes, Mp3Native.spc_mp3_tag_frame(encoder, encodedBytes, encodedBytes.Length));
    }

    // Writes the first bytes of a buffer to a stream, throwing where the encoder answered a failure rather than a count.
    private static void WriteBytes(Stream stream, byte[] encodedBytes, int encodedByteCount)
    {
        if (encodedByteCount < 0)
        {
            throw new InvalidOperationException(EncodingFailedMessage);
        }

        stream.Write(encodedBytes, 0, encodedByteCount);
    }
}
