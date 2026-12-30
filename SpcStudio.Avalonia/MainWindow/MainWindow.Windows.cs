using Avalonia.Interactivity;
using Avalonia.Controls;

using SpcStudio.Audio;
using SpcStudio.Export;
using SpcStudio.Import;
using SpcStudio.Model;

namespace SpcStudio;

// The main window's secondary windows - the Sample Editor, the Audio Editor, the SPC Player, the Instrument Picker and the song list - and what the
// Audio Editor and the SPC Player hand back: samples taken out of a file, samples and instruments extracted into the song, auditions of what the player
// points at, and transcriptions.
public partial class MainWindow
{
    private const string TranscribingLine = "Transcribing song from SPC...";
    private const string InstrumentLoadStage = "instruments loaded";
    private const int NoStepsBefore = 0;

    private SpcPlayerWindow? _spcPlayer;
    private AudioEditorWindow? _audioEditor;
    private SongListWindow? _songList;
    private PanelPlacement _spcPlayerPanelPlacement = new();

    // The window a box about an SPC Player extract stands over: the player, where the press was, or this window where the player has closed.
    private Window ExtractBoxOwner
    {
        get
        {
            return SecondaryOrThis(_spcPlayer);
        }
    }

    // The window a box about a picked instrument stands over: the picker, where the press was, or this window where the picker has closed.
    private Window PickerBoxOwner
    {
        get
        {
            return SecondaryOrThis(_picker);
        }
    }

    // Opens the sample editor on the current instrument's sample, or on the song's first where it plays none.
    private void OnSampleEditorClick(object? sender, RoutedEventArgs e)
    {
        ShowSampleEditor(CurrentInstrument is { } instrument ? _song.SampleFor(instrument)?.Id : null);
    }

    // Opens the sample editor on the sample the instrument panel's Sample row is showing.
    private void OnInstrumentSampleEdit(int sampleId)
    {
        ShowSampleEditor(sampleId);
    }

    // Opens the sample editor on a sample, or points the one already open at it and raises it.
    private void ShowSampleEditor(int? sampleId)
    {
        if (_sampleEditor is not null)
        {
            _sampleEditor.ShowSamples(_song, sampleId);
            _sampleEditor.Activate();
            return;
        }

        _sampleEditor = CreateSampleEditor();
        _sampleEditor.SetPreviewMixer(_audio?.Mixer);
        _sampleEditor.ShowSamples(_song, sampleId);
        ShowBeside(_sampleEditor);
    }

    // A sample editor with every request it raises wired to this window, forgotten here as it closes.
    private SampleEditorWindow CreateSampleEditor()
    {
        var editor = new SampleEditorWindow(_sampleEdits, _sampleHistory);
        editor.Closed += (_, _) => _sampleEditor = null;
        editor.LoopChanged += OnSampleLoopChanged;
        editor.LoopBlockChanged += OnSampleLoopBlockChanged;
        editor.PointsReplaced += OnSamplePointsReplaced;
        editor.PointsKept += OnSamplePointsKept;
        editor.PointsOverwritten += OnSamplePointsOverwritten;
        editor.PointsMixedIn += OnSamplePointsMixedIn;
        editor.LoopFound += OnSampleLoopFound;
        editor.LoopFitted += OnSampleLoopFitted;
        editor.EffectsChanged += OnSampleEffectsChanged;
        editor.PreviewPitchChanged += OnSamplePreviewPitchChanged;
        editor.RateChanged += OnSampleRateChanged;
        editor.UndoRequested += OnSampleUndo;
        editor.RedoRequested += OnSampleRedo;
        editor.CreateRequested += OnSampleCreateRequested;
        editor.DuplicateRequested += OnSampleDuplicateRequested;
        editor.ChordSampleCreated += OnSampleChordCreated;
        editor.DeleteRequested += OnSampleDeleteRequested;
        editor.RenameRequested += OnSampleRenameRequested;
        editor.ImportRequested += async () => await ImportSamplesFromEditor(editor);
        editor.ShowRecentFiles(_recentSampleEditorFiles, path => ImportSampleFilesFromEditor(editor, [path]));
        editor.AudioEditorRequested += () => ShowAudioEditor();
        editor.AudioEditorOnSampleRequested += sample => ShowAudioEditor(audioEditor => audioEditor.ShowSample(sample));
        return editor;
    }

    // Opens the Audio Editor, or raises the one already open.
    private void OnAudioEditorClick(object? sender, RoutedEventArgs e)
    {
        ShowAudioEditor();
    }

    // Opens the Audio Editor, or raises the one already open, and answers it.
    private AudioEditorWindow ShowAudioEditor()
    {
        return ShowAudioEditor(_ => { });
    }

    // Opens the Audio Editor, or raises the one already open, with something put in it first - before a new one is shown, so it opens at the size
    // what it shows is given - and answers it.
    private AudioEditorWindow ShowAudioEditor(Action<AudioEditorWindow> showInEditor)
    {
        if (_audioEditor is not null)
        {
            _audioEditor.Activate();
            showInEditor(_audioEditor);
            return _audioEditor;
        }

        _audioEditor = new AudioEditorWindow(() => FollowPlaybackItem.IsChecked, _recentAudioEditorFiles);
        _audioEditor.Closed += (_, _) => _audioEditor = null;
        _audioEditor.SampleCreated += async (fileName, points, rateHz) => await AddSampleFromAudio(fileName, points, rateHz);
        showInEditor(_audioEditor);
        ShowBeside(_audioEditor);
        return _audioEditor;
    }

    // Makes a sample of points taken out of a file in the Audio Editor, adds it to the song and opens the Sample Editor on it.
    private async Task AddSampleFromAudio(string fileName, short[] points, int rateHz)
    {
        var sample = await Task.Run(() => Sample.FromPoints(fileName, points, rateHz));
        if (AddImportedSamples([sample]) is { } added)
        {
            ShowSampleEditor(added.Id);
        }
    }

    // Opens the SPC Player, or raises the one already open.
    private void OnSpcPlayerClick(object? sender, RoutedEventArgs e)
    {
        if (_spcPlayer is not null)
        {
            _spcPlayer.Activate();
            return;
        }

        _spcPlayer = CreateSpcPlayer();
        ShowBeside(_spcPlayer);
    }

    // An SPC Player with every request it raises wired to this window, forgotten here as it closes.
    private SpcPlayerWindow CreateSpcPlayer()
    {
        var player = new SpcPlayerWindow(() => FollowPlaybackItem.IsChecked, _spcPlayerPanelPlacement, _recentSpcPlayerFiles);
        player.Closing += (_, _) => _spcPlayerPanelPlacement = player.CaptureSidePanelPlacement();
        player.Closed += (_, _) => _spcPlayer = null;
        player.SampleExtracted += async brrBytes => await ExtractSample(brrBytes);
        player.InstrumentExtracted += async (brrBytes, envelope) => await ExtractInstrument(brrBytes, envelope);
        player.TranscribeRequested += async (spcPath, file, trace, endFrame, silencedVoicesMask) => await TranscribeFromPlayer(spcPath, file, trace, endFrame, silencedVoicesMask);
        WireSpcPlayerExtractions(player);
        return player;
    }

    // Opens the song list over the install Preferences names, or raises the one already open, saying in a box why not where the list cannot be read.
    private async void OnSongListClick(object? sender, RoutedEventArgs e)
    {
        if (_songList is not null)
        {
            _songList.Activate();
            return;
        }

        string? amkRoot = AppPaths.AmkDirectory;
        if (string.IsNullOrEmpty(amkRoot) || !Directory.Exists(amkRoot))
        {
            await MessageDialog.Show(this, AmkRunException.NoAmkFolder().Message, WindowTitles.Failures.FailedToOpenSongList);
            return;
        }

        AmkSongList list;
        try
        {
            list = AmkSongList.Read(amkRoot);
        }
        catch (AmkSongListException exception)
        {
            await MessageDialog.Show(this, exception.Message, WindowTitles.Failures.FailedToOpenSongList);
            return;
        }

        _songList = new SongListWindow(amkRoot, list, MmlPathForSongList, MmlPathOfSpcForSongList, RebuildAmkInstall, RebuildAmkInstallWhereUnbuilt, AdoptInstallGroups);
        _songList.Closed += (_, _) => _songList = null;
        _songList.LoadRequested += async path => await LoadFromSongList(path);
        ShowBeside(_songList);
    }

    // Imports a song the song list's row plays, after offering to save over the song list.
    private async Task LoadFromSongList(string path)
    {
        await ReplaceSongWithKnownFile(SongSourceKind.Mml, path, _songList);
    }

    // Opens the Instrument Picker from the Instruments menu.
    private void OnInstrumentPickerClick(object? sender, RoutedEventArgs e)
    {
        ShowInstrumentPicker();
    }

    // Opens the Instrument Picker, or raises the one already open.
    private void ShowInstrumentPicker()
    {
        if (_picker is not null)
        {
            _picker.Activate();
            return;
        }

        _picker = CreateInstrumentPicker();
        _picker.ShowFolders(_pickerOpenFolders);
        ShowBeside(_picker);
    }

    // An Instrument Picker with every request it raises wired to this window, forgotten here as it closes.
    private InstrumentPickerWindow CreateInstrumentPicker()
    {
        var picker = new InstrumentPickerWindow(_pickerHistory, _instrumentFiles);
        picker.Closed += (_, _) => _picker = null;
        picker.AddRequested += async path => await AddPickedInstrument(path);
        picker.FolderAddRequested += async (folderPath, paths) => await AddPickedFolder(picker, folderPath, paths);
        picker.AuditionRequested += AuditionInstrumentFile;
        picker.AuditionReleased += ReleaseAudition;
        return picker;
    }

    // Adds a picked instrument file to the song, loading it off the window's thread first where it is not loaded yet.
    private async Task AddPickedInstrument(string path)
    {
        var pickedFor = _song;
        var read = await Task.Run(() => _instrumentFiles.Read(path));
        await AddPickedReads(PickerBoxOwner, pickedFor, [read]);
    }

    // Adds every instrument file under a picked folder to the song, loading them behind a progress box first where any is not loaded yet, and adds
    // nothing where the box is cancelled.
    private async Task AddPickedFolder(Window owner, string folderPath, IReadOnlyList<string> paths)
    {
        var pickedFor = _song;
        if (paths.All(path => _instrumentFiles.CurrentRead(path) is not null))
        {
            await AddPickedReads(PickerBoxOwner, pickedFor, [.. paths.Select(_instrumentFiles.Read)]);
            return;
        }

        string openingLine = QuestionsAndNotices.AddingInstrumentsFromFolder(Path.GetFileName(folderPath));
        var loading = await ProgressDialog.Run(owner, WindowTitles.Notices.AddingInstruments, openingLine, (progress, cancel) => LoadInstrumentFiles(paths, progress, cancel));
        if (loading.Value is not { } reads)
        {
            return;
        }

        await AddPickedReads(PickerBoxOwner, pickedFor, reads);
    }

    // Loads instrument files behind the progress box, counting each one as it is loaded.
    private List<InstrumentFileRead> LoadInstrumentFiles(IReadOnlyList<string> paths, JobProgress progress, CancellationToken cancel)
    {
        var reads = new List<InstrumentFileRead>();
        foreach (string path in paths)
        {
            cancel.ThrowIfCancellationRequested();
            reads.Add(_instrumentFiles.Read(path));
            progress(InstrumentLoadStage, reads.Count, paths.Count);
        }

        return reads;
    }

    // Adds what was read of picked instrument files to the song they were picked for and brings the instrument panel to the front, adding nothing
    // where another song has been opened since, a refusal said over a window.
    private async Task AddPickedReads(Window owner, Song pickedFor, IReadOnlyList<InstrumentFileRead> reads)
    {
        if (_song != pickedFor || await AddInstrumentReads(owner, reads) is null)
        {
            return;
        }

        ShowPanel(PanelTab.Instrument);
    }

    // A secondary window where it is open, or this window where it has closed.
    private Window SecondaryOrThis(Window? secondary)
    {
        return secondary ?? this;
    }

    // Sounds an instrument file's instrument at its audition pitch through a copy of the song, for as long as the picker's button is held.
    private void AuditionInstrumentFile(InstrumentFile file)
    {
        var songCopy = _song.Copy();

        Instrument instrument;
        try
        {
            instrument = file.AddTo(songCopy);
        }
        catch (InvalidDataException)
        {
            return;
        }

        AuditionInstrumentAtAuditionPitch(songCopy, instrument);
    }

    // Closes every secondary window that is open, the panel windows closed rather than docked.
    private void CloseSecondaryWindows()
    {
        _sampleEditor?.Close();
        _audioEditor?.Close();
        _spcPlayer?.Close();
        _songList?.Close();
        _picker?.Close();
        foreach (var slot in PanelSlots)
        {
            slot.Window?.CloseWithoutDocking();
        }

        _groupWindow?.CloseWithoutDocking();
    }

    // Puts a sample the SPC Player handed over into the song, and says so over the player.
    private async Task ExtractSample(byte[] brrBytes)
    {
        if (await AddExtractedSample(brrBytes) is not { } sample)
        {
            return;
        }

        ShowChangedSampleList();
        await ReportExtracted(sample.Name, WindowTitles.Successes.SampleAdded);
    }

    // Puts a sample the SPC Player handed over into the song with an instrument on it under the envelope it sent, selects the instrument, and says so
    // over the player.
    private async Task ExtractInstrument(byte[] brrBytes, EnvelopeState envelope)
    {
        if (await AddExtractedSample(brrBytes) is not { } sample)
        {
            return;
        }

        _sampleHistory.Discard(_song);
        var instrument = _song.CreateNumberedInstrument(sample);
        instrument.Envelope = envelope;
        SelectAddedInstrument(instrument);
        await ReportExtracted(instrument.Name, WindowTitles.Successes.InstrumentAdded);
    }

    // Says over the SPC Player that what it handed over was added to the song under a name.
    private async Task ReportExtracted(string name, SuccessTitle title)
    {
        await MessageDialog.Show(ExtractBoxOwner, QuestionsAndNotices.AddedToSong(name), title);
    }

    // Adds an extracted sample to the song under a free name, or says over the player why its bytes were refused.
    private async Task<Sample?> AddExtractedSample(byte[] brrBytes)
    {
        Sample sample;
        try
        {
            sample = Sample.FromBytes(_song.FreeSampleName(), brrBytes);
        }
        catch (Exception ex)
        {
            await MessageDialog.Show(ExtractBoxOwner, ex.Message, WindowTitles.Failures.FailedToExtractSample);
            return null;
        }

        return _song.AddSample(sample);
    }

    // Replaces the song with a transcription of the SPC Player's dump up to a frame, once the open song may be discarded, the voices the player silences left
    // out where Only Export/Transcribe Unmuted Channels is ticked.
    private async Task TranscribeFromPlayer(string spcPath, SpcFile file, SpcTrace trace, long endFrame, int silencedVoicesMask)
    {
        int leftOutVoicesMask = OnlyUnmutedChannelsItem.IsChecked ? silencedVoicesMask : 0;
        if (trace.IsOnlyPlayedByVoices(leftOutVoicesMask, endFrame))
        {
            await MessageDialog.Show(ExtractBoxOwner, EveryChannelWithNotesMutedMessage, WindowTitles.Failures.FailedToTranscribeSpc);
            return;
        }

        if (!await ConfirmDiscard(QuestionsAndNotices.TranscribeFromPlayerAction, _spcPlayer))
        {
            return;
        }

        await TranscribeBehindProgress(ExtractBoxOwner, spcPath,
            (reportDoneFraction, cancel) => TranscribeTraceAsWholeJob(file, trace.EndingAt(endFrame, cancel).WithoutVoices(leftOutVoicesMask), reportDoneFraction, cancel));
    }

    // Picks an .spc, plays it through and replaces the song with its transcription, the SPC Player left out.
    private async void OnTranscribeSpcClick(object? sender, RoutedEventArgs e)
    {
        await ReplaceSongWithFile(SongSourceKind.Spc, () => SpcFileOpening.PickPath(this, WindowTitles.TranscribeFromSpcPicker));
    }

    // Has the transcriptions from here on regroup the voices of a song whose driver picks them as it plays, or leave them.
    private void OnRegroupDynamicVoicesClick(object? sender, RoutedEventArgs e)
    {
        SpcTranscriptionOptions.DoesRegroupDynamicVoices = RegroupDynamicVoicesItem.IsChecked;
    }

    // Reads an .spc, saying in a box why where it cannot be read, plays it through and replaces the song with its transcription.
    private async Task TranscribeSpcFile(string path)
    {
        if (await TranscribedSpcFile(this, ProgressHost.OwnBox(this), path) is not { } song)
        {
            return;
        }

        AdoptTranscription(song, path);
    }

    // Plays an .spc through and transcribes the trace into a song, the two passes and the transcription's stages one run of steps.
    private static Song TraceAndTranscribe(SpcFile file, Action<double> reportDoneFraction, CancellationToken cancel)
    {
        const int progressStepCount = SpcTrace.MaxPassCount + SpcTranscribe.StageCount;
        var passes = new EqualStepsProgress(progressStepCount, 0, reportDoneFraction);
        var trace = SpcTrace.Run(file.FileBytes, passes.Report, cancel);
        return TranscribeTrace(file, trace, progressStepCount, SpcTrace.MaxPassCount, reportDoneFraction, cancel);
    }

    // Transcribes a traced dump into a song as a job of its own, its stages the job's only steps.
    private static Song TranscribeTraceAsWholeJob(SpcFile file, SpcTrace trace, Action<double> reportDoneFraction, CancellationToken cancel)
    {
        return TranscribeTrace(file, trace, SpcTranscribe.StageCount, NoStepsBefore, reportDoneFraction, cancel);
    }

    // Transcribes a traced dump into a song, its stages counted as steps of a whole job from a given step on.
    private static Song TranscribeTrace(SpcFile file, SpcTrace trace, int stepCount, int firstStepIndex, Action<double> reportDoneFraction, CancellationToken cancel)
    {
        var stages = new EqualStepsProgress(stepCount, firstStepIndex, reportDoneFraction);
        if (SpcTranscriptionOptions.DoesRegroupDynamicVoices)
        {
            return SpcTranscribe.ToSongRegroupingVoices(file, trace, progress: stages.Report, cancel: cancel);
        }

        return SpcTranscribe.ToSong(file, trace, progress: stages.Report, cancel: cancel);
    }

    // Runs a transcription of an .spc behind one progress box and opens its song in place of the song, listing the .spc among the recent files, a failure shown over a given window.
    private async Task TranscribeBehindProgress(Window failureOwner, string spcPath, Func<Action<double>, CancellationToken, Song> transcribe)
    {
        if (await TranscribedSong(ProgressHost.OwnBox(this), failureOwner, WindowTitles.TranscribingFromSpc, WindowTitles.Failures.FailedToTranscribeSpc, transcribe) is not { } song)
        {
            return;
        }

        AdoptTranscription(song, spcPath);
    }

    // Opens a transcribed song in place of the song, listing its .spc among the recent files.
    private void AdoptTranscription(Song song, string spcPath)
    {
        AdoptSong(song, songPath: null, mmlPath: null);
        _recentSongFiles.Remember(new RecentSongFile(spcPath, SongSourceKind.Spc));
    }

    // The song an .spc transcribes into under a progress host, as Transcribe From SPC reads and transcribes it, with every box over a window, or null where
    // it could not be read or transcribed, saying in a box why.
    private async Task<Song?> TranscribedSpcFile(Window owner, ProgressHost host, string spcPath)
    {
        return await TranscribedSpc(owner, host, spcPath, WindowTitles.TranscribingFromSpc, WindowTitles.Failures.FailedToOpenSpc, WindowTitles.Failures.FailedToTranscribeSpc);
    }

    // The song an .spc transcribes into under a progress host with a title, with every box over a window, or null where it could not be read or
    // transcribed, saying in a box under a failure title of each why.
    private static async Task<Song?> TranscribedSpc(Window owner, ProgressHost host, string spcPath, ProgressTitle progressTitle, FailureTitle readFailureTitle,
        FailureTitle transcribeFailureTitle)
    {
        if (await SpcFileOpening.ReadOrSay(owner, spcPath, readFailureTitle) is not { } file)
        {
            return null;
        }

        return await TranscribedSong(host, owner, progressTitle, transcribeFailureTitle, (reportDoneFraction, cancel) => TraceAndTranscribe(file, reportDoneFraction, cancel));
    }

    // Runs a transcription of an .spc under a progress host with a title and answers its song, or null where it was cancelled or failed, a failure shown
    // under a failure title over a given window.
    private static async Task<Song?> TranscribedSong(ProgressHost host, Window failureOwner, ProgressTitle progressTitle, FailureTitle failureTitle,
        Func<Action<double>, CancellationToken, Song> transcribe)
    {
        var run = await host.Run(progressTitle, TranscribingLine, transcribe);
        if (run.FailureMessage is { } failure)
        {
            await MessageDialog.Show(failureOwner, failure, failureTitle);
            return null;
        }

        return run.Value;
    }

    // What a transcription says once its song is open: the tempo it was placed at and how often that changes, then each warning.
    private static string TranscriptionReport(Song song, IEnumerable<string> warnings)
    {
        string tempoParagraph = $"Transcribed at tempo {song.BaseTempo}, which is about {SnesTiming.TempoToBpm(song.BaseTempo):F0} beats a minute."
            + TempoChangesSentence(song.TempoChanges.Count);
        string[] paragraphs = [tempoParagraph, .. warnings];
        return string.Join(MessageDialog.ParagraphBreak, paragraphs);
    }

    // The sentence saying how often a transcribed song's tempo changes, empty where it never does.
    private static string TempoChangesSentence(int changeCount)
    {
        return changeCount switch
        {
            0 => "",
            1 => " The tempo changes once in the song.",
            _ => $" The tempo changes {changeCount} times in the song.",
        };
    }
}
