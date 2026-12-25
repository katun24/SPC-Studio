using SpcStudio.Audio;

namespace SpcStudio.Export;

// A file type a song's or a sample's render is written as: the name an export calls it by, its extension, its picker's filter, and its writer, handed
// the path, the points, how many of them to write and the channels in a frame.
public sealed record AudioFileFormat(string Name, string Extension, string DialogFilter, Action<string, short[], int, int> Write)
{
    public static readonly AudioFileFormat Wav = new("WAV", Sample.WavExtension, WavWriter.DialogFilter, WavWriter.Write16Bit);
    public static readonly AudioFileFormat Mp3 = new("MP3", AudioFileReader.Mp3Extension, Mp3Writer.DialogFilter, Mp3Writer.Write);
}
