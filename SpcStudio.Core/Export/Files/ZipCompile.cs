using System.IO;
using System.IO.Compression;
using System.Text;
using SpcStudio.Import;
using SpcStudio.Model;

namespace SpcStudio.Export;

// Writes a song as one zip: its MML, the SPC the user's AddmusicK compiles from it and its own samples in a folder named after its sample path.
public static class ZipCompile
{
    public const string DialogFilter = "Zip archive (*.zip)|*.zip" + DialogFilters.Separator + DialogFilters.AllFiles;

    // Compiles the MML of the song the export writes through AddmusicK and writes the zip, its MML and SPC named after a given file name, the song's
    // samples having to be in the install already.
    public static void Run(string? amkRoot, string mml, Song writtenSong, string fileName, string zipPath, CancellationToken cancel)
    {
        SpcExport.CompileWorkingSong(amkRoot, mml, fileName, dumpPath => WriteZip(zipPath, fileName, mml, dumpPath, writtenSong), cancel);
    }

    // Writes the zip of the MML, the dump AddmusicK wrote and the samples the song plays.
    private static void WriteZip(string zipPath, string fileName, string mml, string dumpPath, Song writtenSong)
    {
        try
        {
            File.WriteAllBytes(zipPath, ZipBytes(fileName, mml, File.ReadAllBytes(dumpPath), writtenSong));
        }
        catch (Exception exception)
        {
            throw AmkRunException.FileNotWritten(zipPath, exception.Message);
        }
    }

    // The bytes of a zip holding the MML and the SPC under a file name and the samples the song plays in its sample folder.
    private static byte[] ZipBytes(string fileName, string mml, byte[] spcBytes, Song writtenSong)
    {
        using var zipStream = new MemoryStream();
        using (var zip = new ZipArchive(zipStream, ZipArchiveMode.Create))
        {
            AddEntry(zip, fileName + MmlImporter.Extension, Encoding.UTF8.GetBytes(mml));
            AddEntry(zip, fileName + SpcExport.DumpExtension, spcBytes);
            foreach (var sample in SampleExport.UsedSamples(writtenSong))
            {
                AddEntry(zip, Path.Combine(writtenSong.SamplePath, sample.FileName), sample.FileBytes);
            }
        }

        return zipStream.ToArray();
    }

    // Adds a file to the zip under a path.
    private static void AddEntry(ZipArchive zip, string path, byte[] fileBytes)
    {
        using var entryStream = zip.CreateEntry(FolderPaths.ForwardSlashed(path)).Open();
        entryStream.Write(fileBytes);
    }
}
