using SpcStudio.Audio;
using SpcStudio.Import;
using SpcStudio.Model;

namespace SpcStudio;

// The text of every question and notice the app's windows put to the user, one entry each, with a parameter for each name or number the text mentions.
public static class QuestionsAndNotices
{
    public const string NewSongAction = "starting a new song";
    public const string OpenSongAction = "opening another song";
    public const string ImportMmlAction = "importing MML";
    public const string ImportMidiAction = "importing MIDI";
    public const string CloseAction = "closing";
    public const string TranscribeFromPlayerAction = "transcribing this SPC";
    public const string TranscribeFromMenuAction = "transcribing an SPC";
    public const string SongListName = "the song list";
    public const string Welcome = "Welcome to " + WindowTitles.App + "!";
    public const string ManualLinkLead = "If this is your first time here, be sure to ";
    public const string ManualLinkText = "check the manual";
    public const string ManualLinkEnd = ".";
    public const string ChooseAmkFolder = "Choose an AddmusicK folder for SPC Studio to work with.";
    public const string FeaturesDisabledWithoutAmk = "Without AddmusicK, some important features of SPC Studio will be disabled.";
    public const string SmwSamplesWithoutAmkFolder = "This song uses SMW samples, but no AddmusicK folder is set. Notes that play SMW samples stay silent until an AddmusicK folder is chosen.";
    public const string SearchSmwcSong = "Enter search term, song number or song page URL.";
    public const string NoSamplePath = "This song has no sample path. Name the folder under AddmusicK's samples directory that its samples should be written to.";
    public const string UpdateAction = "updating";
    public const string LatestVersionInUse = "You are using the latest " + WindowTitles.App + " version.";
    public const string UpdateCheckFailed = "An error occurred when checking for updates.";
    public const string UpdateDownloadFailed = "An error occurred when downloading the update.";
    public const string ChooseMmlFile = "The zip contains more than one MML file. Choose the one to import.";
    public const string WaitingForAmk = "Waiting for AddmusicK to finish...";
    public const string SelectInstrumentsForExtraction = "Select instruments for extraction.";
    public const string SelectSamplesForExtraction = "Select samples for extraction.";
    public const string SelectInstrumentsToAdd = "Select instruments to add.";
    public const string SelectSamplesToAdd = "Select samples to add.";
    public const string OnlyOriginalSmwInstruments = "This song uses only original SMW instruments.";
    public const string OnlyOriginalSmwSamples = "This song uses only original SMW samples.";
    public const string OpenInAudioEditorAnswer = "Open In " + WindowTitles.AudioEditor;
    public const string ImportAnywayAnswer = "Import Anyway";
    public const string CreateAnywayAnswer = "Create Anyway";
    private const int ShownSampleClashLimit = 10;
    private const string SmwInstrumentNoun = "SMW instrument";
    private const string UpdateNotInstalled = "The update could not be installed.";
    private const string SecondNoun = "second";

    private static readonly string LongSampleLength = CountedNoun.Of(LongSamples.LongestUnaskedSeconds, SecondNoun);

    // The import's warning that the one file chosen is long.
    public static readonly string LargeSampleChosen = $"The chosen sample is longer than {LongSampleLength}. It's recommended to edit it down in the "
        + $"{WindowTitles.AudioEditor} before processing it in the {WindowTitles.SampleEditor}.";

    // The import's warning that one or more of the several files chosen are long.
    public static readonly string LargeSamplesChosen = $"One or multiple samples are longer than {LongSampleLength}. It's recommended to edit them down in the "
        + $"{WindowTitles.AudioEditor} before processing them in the {WindowTitles.SampleEditor}.";

    // The Audio Editor's warning that the selection a sample is to be made from is long.
    public static readonly string LargeAudioChunkSelected = $"The selected audio chunk is longer than {LongSampleLength}. It's recommended to edit it down before "
        + $"processing it in the {WindowTitles.SampleEditor}.";

    // Whether to change the sample group of a song with no free ARAM left from the default one to the optimized one.
    public static readonly string ChangeToOptimizedGroup = $"This song has no free ARAM left. Change sample group to {SampleGroups.DirectiveOf(Song.OptimizedSampleGroup)} to save 12.5 kB?";

    // What the progress box over a folder's add in the Instrument Picker says before the first instrument has loaded.
    public static string AddingInstrumentsFromFolder(string folderName)
    {
        return $"Adding instruments from folder '{folderName}'...";
    }

    // That reading an SPC found neither a loop nor an end in the time it reads for.
    public static string NoLoopOrEndFound(int readMinutes)
    {
        return $"No loop or end of the song was found in the first {readMinutes} minutes.";
    }

    // Whether to save a document before an action that throws its changes away.
    public static string SaveChangesBefore(string documentName, string action)
    {
        return $"Save changes to {documentName} before {action}?";
    }

    // Whether to overwrite the samples of other bytes already in the sample folder, naming as many of them as the box has room for.
    public static string OverwriteSamples(string samplePath, IReadOnlyList<string> clashes)
    {
        string overwriteWhat = clashes.Count == 1 ? "it" : "them";
        return $"{samplePath} already holds {DifferentSamplesHeld(clashes)}Overwrite {overwriteWhat}?";
    }

    // Whether to overwrite the samples of other bytes a song brings into the install that are already in the samples folder, naming as many of them as the box has room for.
    public static string OverwriteImportedSamples(IReadOnlyList<string> clashes)
    {
        string overwriteWhat = clashes.Count == 1 ? "this sample" : "these samples";
        return $"The samples folder already holds {DifferentSamplesHeld(clashes)}Overwrite {overwriteWhat}?";
    }

    // What an overwrite question says is already held, up to its paragraph break before the question: the different samples, named one per line up to a limit.
    private static string DifferentSamplesHeld(IReadOnlyList<string> clashes)
    {
        string shownClashNames = string.Join("\n", clashes.Take(ShownSampleClashLimit));
        if (clashes.Count > ShownSampleClashLimit)
        {
            shownClashNames += $"\nand {clashes.Count - ShownSampleClashLimit} more";
        }

        string whatIsHeld = clashes.Count == 1 ? "a different sample of this name" : "different samples of these names";
        return $"{whatIsHeld}:" + MessageDialog.ParagraphBreak + shownClashNames + MessageDialog.ParagraphBreak;
    }

    // That a path picked or typed as the ROM is not one the app takes.
    public static string NotValidRom(string romPath)
    {
        return $"{romPath} is not a valid ROM.";
    }

    // Whether to overwrite a file already in the folder an export writes into.
    public static string OverwriteFile(string fileName)
    {
        return $"{fileName} is already in that folder. Overwrite it?";
    }

    // Whether to overwrite the MML an export goes to.
    public static string OverwriteMml(string mmlName)
    {
        return $"Overwrite existing MML '{mmlName}'?";
    }

    // Whether to delete a sample: what goes with it, and the undo history it costs.
    public static string DeleteSample(string sampleName, int instrumentCount, int noteCount)
    {
        return $"Delete {sampleName}?{SampleDeleteCascade(instrumentCount, noteCount)} Deleting a sample cannot be undone.";
    }

    // Whether to delete an instrument and the notes it plays.
    public static string DeleteInstrument(string instrumentName, int noteCount)
    {
        return $"{instrumentName} is played by {CountedNoun.Of(noteCount, CountedNoun.NoteNoun)}. Delete it and those notes?";
    }

    // Whether to untick SMW Samples where SMW instruments with changes would go with it.
    public static string LoseSmwInstrumentChanges(int changedInstrumentCount)
    {
        return $"{CountedNoun.Of(changedInstrumentCount, SmwInstrumentNoun)} {CountedNoun.WordFor(changedInstrumentCount, "has", "have")} changes in the song that will be lost. "
            + $"Untick {SettingLabels.SmwSamples} anyway?";
    }

    // Whether to delete an instrument file.
    public static string DeleteInstrumentFile(string instrumentName)
    {
        return $"Delete {instrumentName}?";
    }

    // Whether to delete a folder of instruments and everything in it.
    public static string DeleteFolder(string folderName, int instrumentCount)
    {
        return $"Delete the folder {folderName} and the {CountedNoun.Of(instrumentCount, NameRefusals.InstrumentNoun)} in it?";
    }

    // Whether to delete a channel and the notes on it.
    public static string DeleteChannel(int channelNumber, int noteCount)
    {
        return $"Channel {channelNumber} holds {CountedNoun.Of(noteCount, CountedNoun.NoteNoun)}. Delete it and those notes?";
    }

    // That the song cannot go to AddmusicK while a channel past the driver's own holds anything.
    public static string ExtraChannelsNotExported(int driverChannelCount)
    {
        return $"A song with more than {driverChannelCount} channels cannot be exported.";
    }

    // That the song cannot go to AddmusicK while it uses more instruments than the driver can play.
    public static string TooManyInstruments(int instrumentCount, int maxInstrumentCount)
    {
        return $"The song uses {instrumentCount} instruments, and AddmusicK can play at most {maxInstrumentCount} in one song.";
    }

    // That the song cannot go to AddmusicK while it uses more samples than the driver can play, counting its sample group's where it has one.
    public static string TooManySamples(int sampleCount, int groupSampleCount, int maxSampleCount)
    {
        string groupClause = groupSampleCount > 0 ? $", counting the {groupSampleCount} of its sample group" : "";
        return $"The song uses {sampleCount} samples{groupClause}, and AddmusicK can play at most {maxSampleCount} in one song.";
    }

    // That a run of AddmusicK inserted every song in the list into a ROM, named by its file name.
    public static string SongsInsertedIntoRom(string romFileName)
    {
        return $"All songs were successfully inserted into {romFileName}.";
    }

    // That the song list ran out of free song slots before a number of the songs picked last could be added.
    public static string SongSlotsRanOut(int leftOutCount)
    {
        string leftOutSongs = CountedNoun.WordFor(leftOutCount, "the last picked song was", $"the last {leftOutCount} picked songs were");
        return $"The song list ran out of free song slots, so {leftOutSongs} not added.";
    }

    // That an instrument or a sample taken from the SPC Player was added to the song under a name.
    public static string AddedToSong(string name)
    {
        return $"{name} was added to the song.";
    }

    // Whether to download and install a newer release of the app.
    public static string UpdateAvailable(string version)
    {
        return $"{AppAtVersion(version)} is available. Download and install now?";
    }

    // What the progress box says while a newer release downloads.
    public static string DownloadingUpdate(string version)
    {
        return $"Downloading {AppAtVersion(version)}...";
    }

    // That an update could not be installed into the app's folder, which cannot be written to.
    public static string CannotWriteTo(string folder)
    {
        return $"Cannot write to {folder}.";
    }

    // That an update could not be installed, with what the system said.
    public static string UpdateInstallFailed(string systemMessage)
    {
        return $"{UpdateNotInstalled} {systemMessage}";
    }

    // The app named at a version, as the update's texts name a release.
    private static string AppAtVersion(string version)
    {
        return $"{WindowTitles.App} version {version}";
    }

    // The sentence naming the instruments and notes a sample's delete takes with it, or nothing where no instrument is built on the sample.
    private static string SampleDeleteCascade(int instrumentCount, int noteCount)
    {
        if (instrumentCount == 0)
        {
            return "";
        }

        string playedBy = $" It is played by {CountedNoun.Of(instrumentCount, NameRefusals.InstrumentNoun)}";
        if (noteCount == 0)
        {
            return $"{playedBy}, which will be deleted too.";
        }

        return $"{playedBy} and {CountedNoun.Of(noteCount, CountedNoun.NoteNoun)}, which will be deleted too.";
    }
}
