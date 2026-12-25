using System.Runtime.InteropServices;

namespace SpcStudio.Export;

// The spcmp3 shim's functions, declared once.
internal static class Mp3Native
{
    private const string Library = "spcmp3";

    // Opens an encoder for constant-bitrate MP3 of 16-bit points at a rate in one or two channels, or answers a null handle where LAME refuses the settings.
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr spc_mp3_open(int rateHz, int channelCount, int kilobitsPerSecond);

    // The most bytes encoding a count of frames, or the flush after them, can write.
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int spc_mp3_encoded_size_limit(int frameCount);

    // Encodes a count of frames of interleaved points from the one given on into a buffer, answering the bytes written or a negative number on failure.
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int spc_mp3_encode(IntPtr encoder, ref short firstPoint, int frameCount, byte[] outBytes, int outSize);

    // Encodes what the encoder still holds into a buffer, answering the bytes written or a negative number on failure.
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int spc_mp3_flush(IntPtr encoder, byte[] outBytes, int outSize);

    // Copies the finished tag frame, which goes over the placeholder frame the encoding began with, into a buffer once the encoder is flushed, answering
    // the bytes copied or a negative number where it does not fit.
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int spc_mp3_tag_frame(IntPtr encoder, byte[] outBytes, int outSize);

    // Frees an encoder.
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern void spc_mp3_close(IntPtr encoder);
}
