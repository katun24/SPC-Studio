using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SpcStudio.Controls;
using SpcStudio.Export;
using SpcStudio.Import;
using SpcStudio.Model;

namespace SpcStudio;

// Writing the song out: the MML and its samples, the SPC, the zip of all three and the audio, and the menu item that reads a file the app does not open as a song - the songs of a ROM.
public partial class MainWindow
{
    private const string MmlFileKind = "MML";
    private const string SpcFileKind = "SPC";
    private const string NothingToExportMessage = "Place at least one note first.";
    private const string EveryChannelWithNotesMutedMessage = "Every channel with notes is muted.";
    private const string NoAmkDirectoryMessage = "No AddmusicK folder is set, so the song's samples cannot be written. Choose one in Options > Preferences.";
    private const string ReadingRomStage = "Reading the ROM";
    private const string SongsExtractedStage = "songs extracted";
    private const string ExportAudioOpeningLine = "Reading the song";
    private const string SecondsRenderedStage = "seconds rendered";

    private static readonly AudioExportKind WavExport = new(AudioFileFormat.Wav, WindowTitles.ExportToWav, PickerId.ExportWav, WindowTitles.Failures.FailedToExportToWav);
    private static readonly AudioExportKind Mp3Export = new(AudioFileFormat.Mp3, WindowTitles.ExportToMp3, PickerId.ExportMp3, WindowTitles.Failures.FailedToExportToMp3);

    // The Sample Path box, which can use a folder name the export can write to.
    private static readonly TextPrompt SamplePathPrompt = new(WindowTitles.SamplePath, QuestionsAndNotices.NoSamplePath, FieldChars.DiskName, null, DiskNameRules.IsValid);

    // Exports the MML to the .txt the song was imported from or last exported to, asking before overwriting it, or asking for one where there is none, and
    // then opens the .txt or says in a box where it went.
    private async void OnExportClick(object? sender, RoutedEventArgs e)
    {
        if (await ExportMmlToItsTxt(this) is { } path)
        {
            await ReportMmlWritten(path);
        }
    }

    // Exports the MML to a .txt chosen in a picker.
    private async void OnExportAsClick(object? sender, RoutedEventArgs e)
    {
        if (!await CanExportMml(this, WindowTitles.Failures.FailedToExportToMml))
        {
            return;
        }

        await ExportMmlAs();
    }

    // The .txt holding the song for the song list's Add Current Song: the one it was imported from or last exported to where the song is unchanged since,
    // and otherwise the one Export To MML writes, every box standing over the song list, once every sample edit asked for has been made; null where the
    // export did not go.
    private async Task<string?> MmlPathForSongList(Window songList)
    {
        await _sampleEdits.WhenEmpty();
        if (IsUnchangedSinceItsMml)
        {
            return _mmlPath;
        }

        return await ExportMmlToItsTxt(songList);
    }

    // Exports the MML to the .txt the song was imported from or last exported to, asking before overwriting it, or asking for one where there is none,
    // every box standing over a given window, answering the .txt written or null where nothing was.
    private async Task<string?> ExportMmlToItsTxt(Window owner)
    {
        if (!await CanExportMml(owner, WindowTitles.Failures.FailedToExportToMml))
        {
            return null;
        }

        string? path = _mmlPath is null ? await AskMmlPath(owner) : await PathIfOverwriteAgreed(owner, _mmlPath);
        if (path is null || !await TryWriteMml(owner, path))
        {
            return null;
        }

        return path;
    }

    // A .txt that is there where the user agrees to it being written over, asked over a given window, or null where they do not.
    private static async Task<string?> PathIfOverwriteAgreed(Window owner, string path)
    {
        var answer = await FolderExport.AskToWrite(owner, path, QuestionsAndNotices.OverwriteMml(Path.GetFileName(path)), MessageButtons.YesNo, WindowTitles.Notices.OverwriteMml);
        return answer == MessageAnswer.Yes ? path : null;
    }

    // The .txt the song list's Add From SPC writes: an .spc picked over the song list, transcribed under a progress host and exported into the music
    // folder under the .spc's own name with its samples in a folder of that name, asking before overwriting the .txt, every box standing over the host's
    // window; null where nothing was written.
    private async Task<string?> MmlPathOfSpcForSongList(string spcPath, ProgressHost host)
    {
        var failureTitle = WindowTitles.Failures.FailedToExportToMml;
        var boxOwner = host.BoxOwner;
        if (await TranscribedSpcFile(boxOwner, host, spcPath) is not { } song)
        {
            return null;
        }

        string songName = Path.GetFileNameWithoutExtension(spcPath);
        song.SamplePath = songName;
        if (!await CanExportMmlOf(boxOwner, song, failureTitle) || await AmkDirectoryOrSayMissing(boxOwner, failureTitle) is not { } amkDirectory
            || await PathIfOverwriteAgreed(boxOwner, AmkSongList.SongPath(amkDirectory, songName + MmlImporter.Extension)) is not { } path
            || !await TryWriteSongMml(boxOwner, song, path))
        {
            return null;
        }

        return path;
    }

    // Asks everything an MML export of the open song needs before its picker - what any song's export asks, then a sample folder - once every sample edit
    // asked for has been made, every box standing over a given window, answering whether it may go on.
    private async Task<bool> CanExportMml(Window owner, FailureTitle failureTitle)
    {
        await _sampleEdits.WhenEmpty();
        if (!await CanExportMmlOf(owner, _song, failureTitle))
        {
            return false;
        }

        return await EnsureSamplePath(owner);
    }

    // Asks everything an MML export of a song needs but its sample folder - something to export, nothing on an extra channel, an AddmusicK install, a
    // sample group it defines and no more instruments and samples than the driver plays - every box standing over a given window, answering whether it
    // may go on.
    private async Task<bool> CanExportMmlOf(Window owner, Song song, FailureTitle failureTitle)
    {
        if (!await CanExport(owner, song, failureTitle))
        {
            return false;
        }

        var exportedSong = ExportedChannelsOf(song);
        return await FitsDriverChannels(owner, exportedSong, failureTitle) && await AmkDirectoryOrSayMissing(owner, failureTitle) is not null
            && await HasInstallSampleGroup(owner, exportedSong) && await FitsDriverTables(owner, exportedSong, failureTitle);
    }

    // Whether an export of a song leaves out something on a channel that does not sound, as Only Export/Transcribe Unmuted Channels asks for.
    private bool LeavesChannelsOut(Song song)
    {
        return OnlyUnmutedChannelsItem.IsChecked && song.HasSilencedChannelContent;
    }

    // The song an export of a song works on: the song itself, or a copy without the channels the export leaves out.
    private Song ExportedChannelsOf(Song song)
    {
        return LeavesChannelsOut(song) ? song.WithoutSilencedChannels() : song;
    }

    // Answers whether the install defines a song's sample group, saying so in a box over a given window where it does not.
    private async Task<bool> HasInstallSampleGroup(Window owner, Song song)
    {
        if (MissingSampleGroupSentence(song) is not { } missingMessage)
        {
            return true;
        }

        await MessageDialog.Show(owner, missingMessage, WindowTitles.Notices.SampleGroupMissing);
        return false;
    }

    // Answers whether a song has anything to export, saying so in a box over a given window where it has not.
    private async Task<bool> CanExport(Window owner, Song song, FailureTitle failureTitle)
    {
        if (!ExportedChannelsOf(song).IsEmpty)
        {
            return true;
        }

        await MessageDialog.Show(owner, song.IsEmpty ? NothingToExportMessage : EveryChannelWithNotesMutedMessage, failureTitle);
        return false;
    }

    // Answers whether every extra channel of a song is bare, saying so in a box over a given window where one is not.
    private static async Task<bool> FitsDriverChannels(Window owner, Song song, FailureTitle failureTitle)
    {
        if (!song.HasExtraChannelContent)
        {
            return true;
        }

        await MessageDialog.Show(owner, QuestionsAndNotices.ExtraChannelsNotExported(Song.DriverChannelCount), failureTitle);
        return false;
    }

    // Answers whether a song uses no more instruments and samples than the driver can play, saying in one box over a given window which it uses too
    // many of where it does.
    private async Task<bool> FitsDriverTables(Window owner, Song song, FailureTitle failureTitle)
    {
        var overflows = new List<string>();

        int instrumentCount = DriverTableLimits.InstrumentEntryCount(song);
        if (instrumentCount > DriverTableLimits.MaxInstrumentEntries)
        {
            overflows.Add(QuestionsAndNotices.TooManyInstruments(instrumentCount, DriverTableLimits.MaxInstrumentEntries));
        }

        int groupSampleCount = InstallGroupOf(song)?.Entries.Count ?? 0;
        int sampleCount = DriverTableLimits.SampleSlotCount(song, groupSampleCount);
        if (sampleCount > DriverTableLimits.MaxSampleSlots)
        {
            overflows.Add(QuestionsAndNotices.TooManySamples(sampleCount, groupSampleCount, DriverTableLimits.MaxSampleSlots));
        }

        if (overflows.Count == 0)
        {
            return true;
        }

        await MessageDialog.Show(owner, string.Join(MessageDialog.ParagraphBreak, overflows), failureTitle);
        return false;
    }

    // Exports the MML to a .txt chosen in a picker, where one is chosen, and then opens the .txt or says in a box where it went.
    private async Task ExportMmlAs()
    {
        if (await AskMmlPath(this) is { } path && await TryWriteMml(this, path))
        {
            await ReportMmlWritten(path);
        }
    }

    // Asks in a picker over a given window where the MML goes, offering the song's title or the .txt the song last went to, or null where the picker was
    // dismissed.
    private Task<string?> AskMmlPath(Window owner)
    {
        return FilePickers.SaveFile(owner, WindowTitles.ExportToMmlPicker, MmlImporter.DialogFilter, SuggestedFileName(MmlImporter.Extension, _mmlPath), MmlImporter.Extension,
            PickerId.ExportMml, AppPaths.MusicFolder);
    }

    // The file name the song's title gives under an extension, with what a file name cannot carry taken out, or nothing where that leaves nothing.
    private string FileNameOfTitle(string extension)
    {
        string fileName = DiskNameRules.WithoutForbiddenCharacters(ShownSongTitle);
        return fileName.Length > 0 ? fileName + extension : "";
    }

    // The file name a picker offers under an extension: the song's title where it gives one, otherwise a given file's own name, and otherwise the word for
    // an untitled song.
    private string SuggestedFileName(string extension, string? fallbackPath)
    {
        string titleFileName = FileNameOfTitle(extension);
        if (titleFileName.Length > 0)
        {
            return titleFileName;
        }

        return fallbackPath is null ? UntitledSongName + extension : Path.ChangeExtension(Path.GetFileName(fallbackPath), extension);
    }

    // Opens a .txt the MML was just written to, or says in a box where it went.
    private async Task ReportMmlWritten(string path)
    {
        if (_doesOpenMmlAfterExport)
        {
            await SystemOpen.OpenOrSayFailure(this, path, WindowTitles.Failures.FailedToOpenExportedMml);
            return;
        }

        await ShowExportCompleteBox(MmlFileKind, path);
    }

    // The AddmusicK folder Preferences names where it is still there, or null with a box over a given window saying the samples have nowhere to go.
    private async Task<string?> AmkDirectoryOrSayMissing(Window owner, FailureTitle failureTitle)
    {
        string? directory = AppPaths.AmkDirectory;
        if (!string.IsNullOrEmpty(directory) && Directory.Exists(directory))
        {
            return directory;
        }

        await MessageDialog.Show(owner, NoAmkDirectoryMessage, failureTitle);
        return null;
    }

    // Asks in a box over a given window for a folder for the song's samples where it has samples of its own to write and none to write them to, as an undo
    // step of its own, answering false where the question was dismissed.
    private async Task<bool> EnsureSamplePath(Window owner)
    {
        if (DiskNameRules.IsValid(_song.SamplePath))
        {
            return true;
        }

        if (!_song.HasSamplePath && SampleExport.UsedSamples(ExportedChannelsOf(_song)).Count == 0)
        {
            return true;
        }

        if (await TextPromptDialog.Show(owner, SamplePathPrompt, _song.SamplePath) is not { } path)
        {
            return false;
        }

        _song.SamplePath = DiskNameRules.Normalize(path);
        ShowSongPanelFields();
        MarkModified();
        return true;
    }

    // The samples' writes for a song in a given folder - the song's own and those of the song the export writes for it - asking once in a box over a given
    // window before overwriting files holding other bytes, or null where the user backed out.
    private static async Task<List<SampleWrite>?> PlanSamples(Window owner, string amkDirectory, string songFolder, Song song, Song writtenSong)
    {
        var samples = SampleExport.PlanWrites(amkDirectory, songFolder, song, writtenSong);
        var clashingSampleFileNames = samples.Where(write => write.HasClash).Select(write => write.Sample.FileName).ToList();
        if (clashingSampleFileNames.Count == 0)
        {
            return samples;
        }

        bool isOverwriteAgreed = await MessageDialog.IsAnsweredYes(owner, QuestionsAndNotices.OverwriteSamples(song.SamplePath, clashingSampleFileNames), WindowTitles.Notices.ExportSamples);
        return isOverwriteAgreed ? samples : null;
    }

    // The song the export of a song writes, once its samples and the song's own are where AddmusicK reads them for a song in a given folder with the clashes
    // settled, or null where they did not go, every box standing over a given window.
    private async Task<Song?> WrittenSongWithSamples(Window owner, Song song, string amkDirectory, string songFolder)
    {
        var exportedSong = ExportedChannelsOf(song);
        var writtenSong = SampleTrim.SongToExport(exportedSong, _exportOptions);
        if (await PlanSamples(owner, amkDirectory, songFolder, exportedSong, writtenSong) is not { } samples)
        {
            return null;
        }

        if (SampleExport.WritePlanned(samples) is not { } failure)
        {
            return writtenSong;
        }

        await MessageDialog.Show(owner, failure, WindowTitles.Failures.FailedToExportSamples);
        return null;
    }

    // Writes the open song's samples and then its MML, making the .txt the one the next export goes to and the song one that matches it where no channel was
    // left out, every box standing over a given window, answering whether it went.
    private async Task<bool> TryWriteMml(Window owner, string path)
    {
        if (!await TryWriteSongMml(owner, _song, path))
        {
            return false;
        }

        _mmlPath = path;
        MarkWhetherMatchesMml();
        UpdateTitle();
        return true;
    }

    // Writes a song's samples and then its MML into a .txt, every box standing over a given window, answering whether it went.
    private async Task<bool> TryWriteSongMml(Window owner, Song song, string path)
    {
        if (await AmkDirectoryOrSayMissing(owner, WindowTitles.Failures.FailedToExportToMml) is not { } amkDirectory
            || await WrittenSongWithSamples(owner, song, amkDirectory, Path.GetDirectoryName(Path.GetFullPath(path))!) is not { } writtenSong)
        {
            return false;
        }

        return await MessageDialog.TryOrSayFailure(owner, () => File.WriteAllText(path, MmlExporter.Build(writtenSong, _exportOptions)), WindowTitles.Failures.FailedToExportToMml);
    }

    // Says in a box where an export wrote its file.
    private async Task ShowExportCompleteBox(string fileKind, string path)
    {
        await MessageDialog.Show(this, $"Exported {fileKind} to: {path}", WindowTitles.Successes.ExportComplete);
    }

    // Reads every song out of an AddmusicK-patched ROM behind a progress box and writes one song file each into a chosen folder, reporting the songs it skipped.
    private async void OnExtractRomClick(object? sender, RoutedEventArgs e)
    {
        string? romPath = await FilePickers.OpenFile(this, WindowTitles.ExtractRom, RomFile.DialogFilter, PickerId.ExtractRom, AppPaths.AmkFolder);
        if (romPath is null)
        {
            return;
        }

        string? folder = await FilePickers.PickFolder(this, WindowTitles.SelectExtractionFolderPicker, PickerId.ExtractRomDestination, AppPaths.ProjectsFolder);
        if (folder is null)
        {
            return;
        }

        int songCount = 0;

        var extractionOutcome = await ProgressDialog.Run(this, WindowTitles.ExtractingSongsFromRom, ReadingRomStage,
            (progress, cancel) => RomExtract.WriteSongFiles(romPath, folder, IsSongExtracted, (done, count) => progress(SongsExtractedStage, done, songCount = count), cancel),
            ex => ex is RomReadException or IOException ? ex.Message : null);

        if (extractionOutcome.FailureMessage is { } failure)
        {
            await MessageDialog.Show(this, failure, WindowTitles.Failures.FailedToExtractMusic);
            return;
        }

        var results = extractionOutcome.Value ?? [];

        BoxTitle reportTitle = !extractionOutcome.IsCancelled && results.All(result => result.IsWritten)
            ? WindowTitles.Successes.SongsExtractedFromRom
            : WindowTitles.Notices.SongsExtractedFromRom;
        await MessageDialog.Show(this, ExtractReport(results, folder, songCount, extractionOutcome.IsCancelled), reportTitle);
    }

    // Whether a song read out of a ROM is extracted: every song where SMW's original songs are included, and every other song where they are not.
    private bool IsSongExtracted(RomSong song)
    {
        return _doesRomExtractionIncludeSmwOriginals || !SmwOriginalSongs.IsOriginal(song);
    }

    // What the extraction did as one message: how many songs were written, then the ones that were not, grouped by the reason.
    private static string ExtractReport(IReadOnlyList<RomExtractResult> results, string folder, int songCount, bool isCancelled)
    {
        int writtenSongCount = results.Count(result => result.IsWritten);
        var report = new StringBuilder();
        report.Append(isCancelled
            ? $"Extraction was cancelled after {results.Count} of {songCount} songs. {writtenSongCount} were extracted into {folder}."
            : $"{writtenSongCount} of {results.Count} songs were extracted into {folder}.");

        var unwrittenSongs = results.Where(result => !result.IsWritten).ToList();
        AppendBySongs(report, $"{unwrittenSongs.Count} could not be converted:", unwrittenSongs.Select(result => (result.Slot, result.Reason!)));
        return report.ToString();
    }

    // Appends a heading and then each message once, under the songs that gave it, the most often given first, or nothing where there are no messages.
    private static void AppendBySongs(StringBuilder report, string heading, IEnumerable<(int Slot, string Message)> messages)
    {
        var messageGroupsMostGivenFirst = messages.GroupBy(message => message.Message).OrderByDescending(group => group.Count()).ToList();
        if (messageGroupsMostGivenFirst.Count == 0)
        {
            return;
        }

        report.Append(MessageDialog.ParagraphBreak + heading);
        foreach (var messageGroup in messageGroupsMostGivenFirst)
        {
            string songNumbersOfMessage = SentenceList.Of(messageGroup.Select(message => $"${message.Slot:X2}"));
            report.Append(MessageDialog.ParagraphBreak + $"{songNumbersOfMessage}\n{messageGroup.Key}");
        }
    }

    // Has AddmusicK compile the song with its samples behind a progress box and keeps the .spc it writes where a picker says.
    private async void OnExportSpcClick(object? sender, RoutedEventArgs e)
    {
        string? spcPath = await CompileSong(WindowTitles.ExportToSpc, WindowTitles.Failures.FailedToExportToSpc,
            () => FilePickers.SaveFile(this, WindowTitles.ExportToSpc, SpcExport.DialogFilter, SuggestedFileName(SpcExport.DumpExtension, _songPath), SpcExport.DumpExtension,
                PickerId.ExportSpc, AppPaths.ProjectsFolder),
            compile => cancel => SpcExport.Run(compile.AmkDirectory, compile.Mml, compile.ChosenPath, cancel));
        if (spcPath is not null)
        {
            await ShowExportCompleteBox(SpcFileKind, spcPath);
        }
    }

    // Has AddmusicK compile the song with its samples behind a progress box, writes the .spc with the MML and the samples into a zip where a picker
    // says, and opens the zip.
    private async void OnCompileSongToZipClick(object? sender, RoutedEventArgs e)
    {
        string? zipPath = await CompileSong(WindowTitles.CompileSongToZip, WindowTitles.Failures.FailedToCompileSongToZip,
            () => FilePickers.SaveFile(this, WindowTitles.CompileSongToZip, ZipCompile.DialogFilter, SuggestedFileName(SongZip.Extension, _songPath), SongZip.Extension,
                PickerId.CompileSongToZip, AppPaths.ProjectsFolder),
            compile =>
            {
                string mmlAndSpcName = Path.GetFileNameWithoutExtension(SuggestedFileName(MmlImporter.Extension, compile.ChosenPath));
                return cancel => ZipCompile.Run(compile.AmkDirectory, compile.Mml, compile.WrittenSong, mmlAndSpcName, compile.ChosenPath, cancel);
            });
        if (zipPath is not null)
        {
            await SystemOpen.OpenOrSayFailure(this, zipPath, WindowTitles.Failures.FailedToOpenCompiledZip);
        }
    }

    // Asks everything a compile of the song needs and then a path, writes the song's samples into the install and runs the job a compile gives behind a
    // progress box under a title, showing what AddmusicK printed where it wrote nothing; answers the path where the job ran through, or null.
    private async Task<string?> CompileSong(string title, FailureTitle failureTitle, Func<Task<string?>> askPath, Func<SongCompile, Action<CancellationToken>> compileJobOf)
    {
        if (!await CanExportMml(this, failureTitle) || await askPath() is not { } chosenPath || await AmkDirectoryOrSayMissing(this, failureTitle) is not { } amkDirectory
            || await WrittenSongWithSamples(this, _song, amkDirectory, SpcExport.WorkingSongFolder(amkDirectory)) is not { } writtenSong)
        {
            return null;
        }

        string? mml = null;
        if (!await MessageDialog.TryOrSayFailure(this, () => mml = MmlExporter.Build(writtenSong, _exportOptions), failureTitle) || mml is null)
        {
            return null;
        }

        var compileJob = compileJobOf(new SongCompile(amkDirectory, mml, writtenSong, chosenPath));
        try
        {
            bool isWritten = await RunFileWrite(title, RunningAmkStage, failureTitle, (_, cancel) => compileJob(cancel), ex => ex is AmkRunException { AmkOutput: null } ? ex.Message : null);
            return isWritten ? chosenPath : null;
        }
        catch (AmkRunException exception) when (exception.AmkOutput is { } amkOutput)
        {
            await AmkOutputWindow.Show(this, amkOutput);
            return null;
        }
    }

    // Renders the song to a .wav chosen in a picker behind a progress box.
    private async void OnExportWavClick(object? sender, RoutedEventArgs e)
    {
        await ExportSongAudio(WavExport);
    }

    // Renders the song to an .mp3 chosen in a picker behind a progress box.
    private async void OnExportMp3Click(object? sender, RoutedEventArgs e)
    {
        await ExportSongAudio(Mp3Export);
    }

    // Renders the song to an audio file of an export's format chosen in a picker behind a progress box, once every sample edit asked for has been made.
    private async Task ExportSongAudio(AudioExportKind kind)
    {
        await _sampleEdits.WhenEmpty();
        if (!await CanExport(this, _song, kind.FailureTitle))
        {
            return;
        }

        var format = kind.Format;
        string? chosen = await FileExport.AskPath(this, kind.FileExportKindIn(AppPaths.ProjectsFolder), SuggestedFileName(format.Extension, _songPath));
        if (chosen is null)
        {
            return;
        }

        var song = ExportedChannelsOf(_song);
        int endTick = _song.PlaybackEndTick(0);
        await RunFileExport(kind.Title, ExportAudioOpeningLine, format.Name, kind.FailureTitle, chosen,
            (progress, cancel) => SongAudioExporter.Write(song, endTick, _exportOptions, format, chosen, (done, total) => progress(SecondsRenderedStage, done, total), cancel), ex => ex.Message);
    }

    // Writes a file behind a progress box, reporting a failure under its title, and where the file was written says so in a box.
    private async Task RunFileExport(string title, string openingLine, string fileKind, FailureTitle failureTitle, string path, Action<JobProgress, CancellationToken> write,
        Func<Exception, string?> failureMessageOf)
    {
        if (await RunFileWrite(title, openingLine, failureTitle, write, failureMessageOf))
        {
            await ShowExportCompleteBox(fileKind, path);
        }
    }

    // Writes a file behind a progress box, reporting a failure under its title, answering whether it was written.
    private async Task<bool> RunFileWrite(string title, string openingLine, FailureTitle failureTitle, Action<JobProgress, CancellationToken> write,
        Func<Exception, string?> failureMessageOf)
    {
        var writeOutcome = await ProgressDialog.Run(this, title, openingLine,
            (progress, cancel) =>
            {
                write(progress, cancel);
                return true;
            },
            failureMessageOf);

        if (writeOutcome.FailureMessage is { } failure)
        {
            await MessageDialog.Show(this, failure, failureTitle);
            return false;
        }

        return writeOutcome.Value;
    }

    // What a compile of the song has to hand: the install, the text AddmusicK reads, the song it was built from and the path the user chose.
    private readonly record struct SongCompile(string AmkDirectory, string Mml, Song WrittenSong, string ChosenPath);
}
