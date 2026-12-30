using Avalonia.Controls;
using Avalonia.Threading;
using SpcStudio.Audio;
using SpcStudio.Controls;
using SpcStudio.Model;

namespace SpcStudio;

// The song's samples and instruments: the Sample Editor's edits and its undo, importing samples, the instrument panel's buttons and edits, and the two instrument drop-downs.
public partial class MainWindow
{
    private const string SampleImportStage = "samples imported";
    private const string ImportingSampleLine = "Importing Sample...";
    private const int NoInstrumentIndex = -1;

    private static readonly string SampleImportFilePatterns = AudioFileReader.FilePatternsOf([Sample.BrrExtension, .. AudioFileReader.Extensions]);
    private static readonly string SampleImportFileFilter = $"Samples ({SampleImportFilePatterns}){DialogFilters.Separator}{SampleImportFilePatterns}" + DialogFilters.Separator
        + DialogFilters.BrrSample + DialogFilters.Separator + AudioFileReader.TypeFilters + DialogFilters.Separator + DialogFilters.AllFiles;

    private bool _isWritingInstrumentDropDowns;

    // The instrument each row of the two instrument drop-downs stands for, by row, null at the divider.
    private List<int?> _instrumentIdsByRow = [];

    // The instrument new notes are given, looked up in the song by its id each time it is asked for.
    private Instrument? CurrentInstrument
    {
        get
        {
            return _currentInstrumentId is int id ? _song.InstrumentById(id) : null;
        }
    }

    // Where the Sample Editor is looking, or nowhere while it is closed.
    private SampleView SampleEditorView
    {
        get
        {
            return _sampleEditor?.CurrentView ?? default;
        }
    }

    // Adds an empty sample to the song and puts the Sample Editor on it.
    private void OnSampleCreateRequested()
    {
        ShowNewSample(_song.CreateSample());
    }

    // Adds a copy of a sample of the song's own or of the sample group's to the song and puts the Sample Editor on it.
    private void OnSampleDuplicateRequested(int sampleId)
    {
        if (_song.SampleById(sampleId) is null)
        {
            return;
        }

        ShowNewSample(_song.DuplicateSample(sampleId));
    }

    // Adds the chord the Sample Editor's Create Chord Sample window made to the song under a free name and puts the Sample Editor on it.
    private void OnSampleChordCreated(Sample chord)
    {
        ShowNewSample(_song.AddSampleUnderFreeName(chord));
    }

    // Asks before deleting a sample, every instrument built on it and every note those play, and deletes them all where the answer is yes.
    private async void OnSampleDeleteRequested(int sampleId)
    {
        if (_song.OwnSampleById(sampleId) is not { } sample)
        {
            return;
        }

        int instrumentCount = _song.InstrumentCountUsingSample(sampleId);
        int noteCount = _song.NoteCountUsingSample(sampleId);
        if (!await MessageDialog.IsAnsweredYes((Window?)_sampleEditor ?? this, QuestionsAndNotices.DeleteSample(sample.Name, instrumentCount, noteCount), WindowTitles.Notices.DeleteSample))
        {
            return;
        }

        _song.DeleteSample(sampleId);
        ForgetDeletedNotesAndInstrument(noteCount);
        ShowSongAfterSampleDelete();
    }

    // Drops the selection where a delete took notes with it, and the current instrument, so the refresh falls back to the first one left.
    private void ForgetDeletedNotesAndInstrument(int deletedNoteCount)
    {
        if (deletedNoteCount > 0)
        {
            Roll.ClearSelection();
        }

        _currentInstrumentId = null;
    }

    // Empties both undo histories after a sample's delete and brings everything the delete reached up to date, recording no step.
    private void ShowSongAfterSampleDelete()
    {
        _history.Discard(_song);
        RefreshRollExtent();
        RefreshSequence();
        ShowChangedSampleList();
    }

    // Discards the Sample Editor's history for a sample list that has grown, brings the window up to date and puts the editor on the sample added.
    private void ShowNewSample(Sample sample)
    {
        ShowChangedSampleList();
        _sampleEditor?.ShowSamples(_song, sample.Id);
    }

    // Discards the Sample Editor's history for a sample list that has grown or shrunk and brings the window up to date.
    private void ShowChangedSampleList()
    {
        _sampleHistory.Discard(_song);
        RefreshInstruments();
        UpdateTitle();
    }

    // Gives a sample the name its rename finished with, as an undo step of the Sample Editor's own, or says in a box why the name is refused.
    private async void OnSampleRenameRequested(int sampleId, string name)
    {
        if (_song.OwnSampleById(sampleId) is not { } sample)
        {
            return;
        }

        if (_song.SampleNameRefusal(sample, name) is { } refusal)
        {
            await MessageDialog.Show((Window?)_sampleEditor ?? this, refusal, WindowTitles.Failures.FailedToRenameSample);
            return;
        }

        EditSample(sampleId, renamed => renamed.WithName(name), SampleEditorView, null, ShowRenamedSample);
    }

    // Shows a sample's new name in the instrument panel's drop-down and the Sample Editor's.
    private void ShowRenamedSample()
    {
        ShowCurrentInstrument();
        _sampleEditor?.ShowSamples(_song);
    }

    // Sets or clears a sample's loop flag, as an undo step of its own.
    private void OnSampleLoopChanged(int sampleId, bool doesLoop)
    {
        EditSample(sampleId, sample => sample.WithLoopFlag(doesLoop), SampleEditorView, null, null);
    }

    // Moves a sample's loop point to the start of a block, a whole loop marker drag being one undo step.
    private void OnSampleLoopBlockChanged(int sampleId, int block, object? undoSource)
    {
        EditSample(sampleId, sample => sample.WithLoopBlock(block), SampleEditorView, undoSource, null);
    }

    // Deletes, cuts or pastes a run of a sample's points, as an undo step of its own.
    private void OnSamplePointsReplaced(int sampleId, int start, int count, short[] points, SampleView after)
    {
        EditSample(sampleId, sample => sample.WithPointsReplaced(start, count, points), after, null, null);
    }

    // Takes a sample's points between a start and an end out but for a run inside them, as an undo step of its own.
    private void OnSamplePointsKept(int sampleId, int start, int end, int keptStart, int keptEnd, SampleView after)
    {
        EditSample(sampleId, sample => sample.WithOnlyRunKeptWithin(start, end, keptStart, keptEnd), after, null, null);
    }

    // Fades a run of a sample's points by writing the faded points over them, as an undo step of its own.
    private void OnSamplePointsOverwritten(int sampleId, int start, short[] points, SampleView after)
    {
        EditSample(sampleId, sample => sample.WithPointsOverwritten(start, points), after, null, null);
    }

    // Adds points onto a sample's from a point on, as Paste Mixed mixes them in, as an undo step of its own.
    private void OnSamplePointsMixedIn(int sampleId, int start, short[] points, SampleView after)
    {
        EditSample(sampleId, sample => sample.WithPointsMixedIn(start, points), after, null, null);
    }

    // Cuts a sample off after the loop Apply Loop found, fitted to whole blocks first where a fit is given, puts Apply Loop's points from its start to the
    // loop's end in place and sets it looping from the loop's start.
    private void OnSampleLoopFound(int sampleId, LoopFit? fit, int loopStart, short[] pointsToLoopEnd, SampleView after)
    {
        EditSampleRate(sampleId, sample => fit is { } loopFit ? sample.WithLoopFittedFrom(loopFit, pointsToLoopEnd) : sample.WithLoopFrom(loopStart, pointsToLoopEnd), after, null);
    }

    // Fits a sample's loop to whole blocks by lowering its rate.
    private void OnSampleLoopFitted(int sampleId, LoopFit fit, SampleView after)
    {
        EditSampleRate(sampleId, sample => sample.WithLoopFitted(fit), after, null);
    }

    // Gives a sample the effects the rack asked for, a whole gesture on one of the rack's controls being one undo step.
    private void OnSampleEffectsChanged(int sampleId, SampleRack effects, object effectControl)
    {
        EditSample(sampleId, sample => sample.WithEffects(effects), SampleEditorView, effectControl, null);
    }

    // Sets the rate the Sample Editor plays a sample at, or puts it back on the sample's own C4 for no register, a whole gesture on one of the Pitch row's
    // controls being one undo step.
    private void OnSamplePreviewPitchChanged(int sampleId, int? pitchRegister, object pitchControl)
    {
        EditSample(sampleId, sample => pitchRegister is int chosen ? sample.WithPreviewPitchRegister(chosen) : sample.WithPreviewOnOwnC4(), SampleEditorView,
            pitchControl, null);
    }

    // Converts a sample from its kept audio to a rate, a whole gesture on one of the Rate row's controls being one undo step.
    private void OnSampleRateChanged(int sampleId, int rateHz, object rateControl)
    {
        EditSampleRate(sampleId, sample => sample.ConvertedTo(rateHz), SampleEditorView, rateControl);
    }

    // Puts an edit of a sample that can change its rate in place under the undo key of the control it came from, or as an undo step of its own for none,
    // and shows the tuning the instrument panel's instrument now sounds with.
    private void EditSampleRate(int sampleId, Func<Sample, Sample> edit, SampleView after, object? undoSource)
    {
        EditSample(sampleId, edit, after, undoSource, ShowCurrentInstrument);
    }

    // Queues an edit of a sample with the Sample Editor's view as it stands, the view given after it, the undo key it is recorded under and what follows
    // it once made; an edit from a control sets a value outright, so a newer one from the same gesture replaces it while it waits.
    private void EditSample(int sampleId, Func<Sample, Sample> edit, SampleView after, object? undoSource, Action? afterEdit)
    {
        var before = SampleEditorView;
        var undoKey = EditStep.UndoKeyFor(undoSource);
        _sampleEdits.Add(sampleId, undoSource is null ? null : undoKey, () => MakeSampleEdit(sampleId, edit, before, after, undoKey, afterEdit));
    }

    // Makes an edit of a sample off the UI thread and puts it in place of the one it was made from, in the song and in every voice sounding it, records it
    // with the views on either side of it, redraws the editor and runs what follows it, where the song still holds that sample and the edit changed anything.
    private async Task MakeSampleEdit(int sampleId, Func<Sample, Sample> edit, SampleView before, SampleView after, object? undoKey, Action? afterEdit)
    {
        var song = _song;
        if (song.OwnSampleById(sampleId) is not { } sample)
        {
            return;
        }

        var edited = await Task.Run(() => edit(sample));
        if (!ReferenceEquals(song, _song) || !ReferenceEquals(song.OwnSampleById(sampleId), sample) || ReferenceEquals(edited, sample))
        {
            return;
        }

        SwapSoundingAudio(sample, edited);
        _song.ReplaceSample(edited);
        MarkSamplesModified(before, after, undoKey);
        _sampleEditor?.ShowEditedSample();
        afterEdit?.Invoke();
    }

    // Hands every voice sounding a sample the audio that has just replaced it, to be taken up at the voice's own next loop wrap with the tuning that keeps
    // its pitch at the rate the new audio is at.
    private void SwapSoundingAudio(Sample replaced, Sample replacement)
    {
        if (_audio is null)
        {
            return;
        }

        _audio.Mixer.ReplaceVoiceAudio(replaced.Decoded, replacement.Decoded, replacement.RateFractionOfOriginal);
    }

    // Rebuilds the sequence and records a sample edit in the Sample Editor's history under its undo key, with where the editor was looking on either side
    // of it.
    private void MarkSamplesModified(SampleView before, SampleView after, object? undoKey)
    {
        RefreshSequence();
        if (!_sampleHistory.Record(_song, before, after, undoKey))
        {
            return;
        }

        UpdateTitle();
    }

    // Takes back the Sample Editor's last edit, once every edit asked for has been made.
    private void OnSampleUndo()
    {
        StepSampleHistory(_sampleHistory.TryUndo);
    }

    // Puts back the Sample Editor's last edit taken back, once every edit asked for has been made.
    private void OnSampleRedo()
    {
        StepSampleHistory(_sampleHistory.TryRedo);
    }

    // Takes a step through the Sample Editor's history one way, once every edit asked for has been made, putting back the state stepped to.
    private async void StepSampleHistory(Func<Action<SampleSnapshot>, bool> tryStep)
    {
        await _sampleEdits.WhenEmpty();
        tryStep(RestoreSampleSnapshot);
    }

    // Puts a state from the Sample Editor's history back, every sounding voice handed the audio that took its sample's place, and the editor with it.
    private void RestoreSampleSnapshot(SampleSnapshot snapshot)
    {
        var samplesBeforeById = _song.Samples.ToDictionary(sample => sample.Id);
        snapshot.Restore(_song);
        foreach (var restored in _song.Samples)
        {
            if (samplesBeforeById.TryGetValue(restored.Id, out var replaced))
            {
                SwapSoundingAudio(replaced, restored);
            }
        }

        RefreshSequence();
        UpdateTitle();
        ShowCurrentInstrument();
        _sampleEditor?.ShowRestoredState(_song, snapshot.View);
    }

    // Imports the files the user picks over the Sample Editor as samples of the song.
    private async Task ImportSamplesFromEditor(SampleEditorWindow editor)
    {
        await ImportSampleFilesFromEditor(editor, await PickSampleFiles(editor));
    }

    // Imports files as samples of the song over the Sample Editor, listing each one imported in its Recent Files.
    private async Task ImportSampleFilesFromEditor(SampleEditorWindow editor, IReadOnlyList<string> paths)
    {
        foreach (string importedPath in await ImportSampleFiles(editor, paths))
        {
            _recentSampleEditorFiles.Remember(new RecentFile(importedPath));
        }
    }

    // Picks any number of .brr, .wav, .mp3 and .flac files to import as samples in a file dialog over a window, answering their paths.
    private static Task<IReadOnlyList<string>> PickSampleFiles(Window owner)
    {
        return FilePickers.OpenFiles(owner, WindowTitles.ImportSamples, SampleImportFileFilter, PickerId.ImportSamples, AppPaths.SamplesFolder);
    }

    // Imports files as samples of the song, each file on its own, once the user says to go on where any is long, says once what was refused and answers
    // the paths of those imported.
    private async Task<IReadOnlyList<string>> ImportSampleFiles(Window owner, IReadOnlyList<string> paths)
    {
        if (paths.Count == 0 || !await IsImportOfLongFilesConfirmed(owner, paths))
        {
            return [];
        }

        var refusals = new List<string>();
        var samplesRead = await ProgressDialog.Run(owner, WindowTitles.ImportSamples, "Reading the files", (progress, cancel) => ReadSampleFiles(paths, refusals, progress, cancel), ex => ex.Message);
        if (samplesRead.FailureMessage is { } failure)
        {
            await MessageDialog.Show(owner, failure, WindowTitles.Failures.FailedToImportSamples);
            return [];
        }

        if (samplesRead.Value is not { } loaded)
        {
            return [];
        }

        AddImportedSamples([.. loaded.Select(readFile => readFile.Sample)]);
        await ShowImportRefusals(owner, refusals, NameRefusals.SampleNoun);
        return [.. loaded.Select(readFile => readFile.Path)];
    }

    // Reads sample files behind the progress box, answering each sample with its file's path, a file that cannot be read adding its reason to the refusals rather than stopping the rest.
    private static List<(string Path, Sample Sample)> ReadSampleFiles(IReadOnlyList<string> paths, List<string> refusals, JobProgress progress, CancellationToken cancel)
    {
        var samples = new List<(string Path, Sample Sample)>();
        for (int fileIndex = 0; fileIndex < paths.Count; fileIndex++)
        {
            string path = paths[fileIndex];
            progress(SampleImportStage, fileIndex, paths.Count);
            try
            {
                samples.Add((path, Sample.Load(path, (block, blockCount) => progress(SampleImportStage, fileIndex, paths.Count, ProgressDialog.DoneFraction(block, blockCount)), cancel)));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                refusals.Add(ex.Message);
            }
        }

        progress(SampleImportStage, paths.Count, paths.Count);
        return samples;
    }

    // Adds samples read from files or taken from another song to the song, one under a name the song already holds taking the first free copy number, puts
    // the Sample Editor on the last one added and answers it, or none where nothing was added.
    private Sample? AddImportedSamples(IReadOnlyList<Sample> loaded)
    {
        Sample? lastAdded = null;
        foreach (var sample in loaded)
        {
            lastAdded = _song.AddSampleUnderFreeName(sample);
        }

        if (lastAdded is null)
        {
            return null;
        }

        ShowNewSample(lastAdded);
        return lastAdded;
    }

    // Imports the one .brr, .wav, .mp3 or .flac file the user picks as a sample of the song, once the user says to go on where it is long, and points the
    // current instrument at it.
    private async void OnInstrumentSampleImport()
    {
        string? path = await FilePickers.OpenFile(this, WindowTitles.ImportSample, SampleImportFileFilter, PickerId.ImportSamples, AppPaths.SamplesFolder);
        if (path is null || !await IsImportOfLongFilesConfirmed(this, [path]))
        {
            return;
        }

        var sampleRead = await ProgressDialog.RunUnderOneLine(this, WindowTitles.ImportSample, ImportingSampleLine,
            (reportDoneFraction, cancel) => Sample.Load(path, (block, blockCount) => reportDoneFraction(ProgressDialog.DoneFraction(block, blockCount)), cancel), ex => ex.Message);
        if (sampleRead.FailureMessage is { } failure)
        {
            await MessageDialog.Show(this, failure, WindowTitles.Failures.FailedToImport(1, NameRefusals.SampleNoun));
            return;
        }

        if (sampleRead.Value is not { } loadedSample || AddImportedSamples([loadedSample]) is not { } addedSample)
        {
            return;
        }

        Instruments.SwitchToImportedSample(addedSample.Id);
    }

    // Whether an import of files may go on: at once where none is a long .wav, .mp3 or .flac, and otherwise as the user answers a box over a window - one
    // file's box offering to open it in the Audio Editor instead, which answers no.
    private async Task<bool> IsImportOfLongFilesConfirmed(Window owner, IReadOnlyList<string> paths)
    {
        if (!await Task.Run(() => paths.Any(LongSamples.IsLongFile)))
        {
            return true;
        }

        if (paths.Count > 1)
        {
            return await MessageDialog.AskWithNamedAnswers(owner, QuestionsAndNotices.LargeSamplesChosen, WindowTitles.Notices.ImportLargeSamples,
                QuestionsAndNotices.ImportAnywayAnswer) == MessageAnswer.Yes;
        }

        var answer = await MessageDialog.AskWithNamedAnswers(owner, QuestionsAndNotices.LargeSampleChosen, WindowTitles.Notices.ImportLargeSample,
            QuestionsAndNotices.OpenInAudioEditorAnswer, QuestionsAndNotices.ImportAnywayAnswer);
        if (answer == MessageAnswer.Yes)
        {
            await ShowAudioEditor().OpenFile(paths[0]);
        }

        return answer == MessageAnswer.No;
    }

    // Says in one box every refusal of an import batch, where there is any.
    private static async Task ShowImportRefusals(Window owner, List<string> refusals, string noun)
    {
        if (refusals.Count == 0)
        {
            return;
        }

        await MessageDialog.Show(owner, string.Join(MessageDialog.ParagraphBreak, refusals), WindowTitles.Failures.FailedToImport(refusals.Count, noun));
    }

    // Brings the instrument panel forward, adds an instrument on SMW's piano sample, the newest sample or the noise generator, and starts editing its name.
    private void OnCreateInstrument()
    {
        ShowPanel(PanelTab.Instrument);
        SelectAddedInstrumentAndRename(CreateInstrumentOnSmwPianoNewestSampleOrNoise());
    }

    // Adds an instrument on SMW's piano sample where the SMW instruments are on, and otherwise on the song's newest sample, or on the noise generator
    // where the song has no sample, under the first numbered instrument name no other instrument has.
    private Instrument CreateInstrumentOnSmwPianoNewestSampleOrNoise()
    {
        if (_song.CreateInstrumentOnSmwPianoSample() is { } pianoSampleInstrument)
        {
            return pianoSampleInstrument;
        }

        if (_song.NewestSample is { } sample)
        {
            return _song.CreateNumberedInstrument(sample);
        }

        return _song.CreateNumberedNoiseInstrument();
    }

    // Adds the instruments in the .spcins files the user picks to the song, and their samples with them, bringing the instrument panel forward once
    // files are picked.
    private async void OnImportInstrument()
    {
        var paths = await FilePickers.OpenFiles(this, WindowTitles.ImportInstrumentsPicker, InstrumentFile.DialogFilter, PickerId.ImportInstruments, AppPaths.InstrumentsFolder);
        if (paths.Count == 0)
        {
            return;
        }

        ShowPanel(PanelTab.Instrument);
        await AddInstrumentReads(this, [.. paths.Select(InstrumentFileRead.Of)]);
    }

    // Adds what was read of .spcins files to the song, selects the last instrument added and says once what was refused, returning that instrument or
    // null where none was added.
    private async Task<Instrument?> AddInstrumentReads(Window owner, IReadOnlyList<InstrumentFileRead> reads)
    {
        var refusals = new List<string>();
        int sampleCountBefore = _song.Samples.Count;
        var lastAdded = AddReadInstruments(reads, refusals);
        if (_song.Samples.Count != sampleCountBefore)
        {
            _sampleHistory.Discard(_song);
        }

        if (lastAdded is not null)
        {
            SelectAddedInstrument(lastAdded);
        }

        await ShowImportRefusals(owner, refusals, NameRefusals.InstrumentNoun);
        return lastAdded;
    }

    // Adds the instrument of each .spcins file read to the song, a file that could not be read adding its reason to the refusals, and returns the last
    // one added.
    private Instrument? AddReadInstruments(IReadOnlyList<InstrumentFileRead> reads, List<string> refusals)
    {
        Instrument? lastAdded = null;
        foreach (var read in reads)
        {
            if (read.File is null)
            {
                refusals.Add(read.Refusal);
                continue;
            }

            lastAdded = read.File.AddTo(_song);
        }

        return lastAdded;
    }

    // Adds a copy of the current instrument, selects it and starts editing its name.
    private void OnDuplicateInstrument()
    {
        if (CurrentInstrument is not { } instrument)
        {
            return;
        }

        SelectAddedInstrumentAndRename(_song.DuplicateInstrument(instrument.Id));
    }

    // Selects every note in the song playing the current instrument.
    private void OnSelectInstrumentNotes()
    {
        if (CurrentInstrument is not { } instrument)
        {
            return;
        }

        Roll.SelectMatching((_, note) => note.InstrumentId == instrument.Id);
    }

    // Writes the current instrument and the sample it plays to the .spcins file the user picks, once every sample edit asked for has been made.
    private async void OnExportInstrument()
    {
        await _sampleEdits.WhenEmpty();
        if (CurrentInstrument is not { } instrument)
        {
            return;
        }

        var kind = new FileExportKind(WindowTitles.ExportInstrumentPicker, InstrumentFile.DialogFilter, InstrumentFile.Extension, PickerId.ExportInstrument,
            AppPaths.InstrumentsFolder, WindowTitles.Failures.FailedToExportInstrument);
        await FileExport.WriteOne(this, kind, ExportedFileOf(_song, instrument));
    }

    // Writes every instrument the drop-downs offer, each with the sample it plays, to a .spcins file in a folder the user picks, once every sample edit asked
    // for has been made, and reports what landed and what did not.
    private async void OnExportAllInstruments()
    {
        await _sampleEdits.WhenEmpty();
        if (_song.PickableInstruments.Count == 0)
        {
            return;
        }

        await ExportInstrumentsToFolder(this, _song, _song.PickableInstruments);
    }

    // Writes some of a song's instruments, each with the sample it plays, to a .spcins file in a folder the user picks, and reports what landed and what did
    // not, every box over a window.
    private static Task ExportInstrumentsToFolder(Window owner, Song song, IEnumerable<Instrument> instruments)
    {
        var kind = new FolderExportKind(NameRefusals.InstrumentNoun, WindowTitles.SelectExportFolderPicker, PickerId.ExportAllInstruments, AppPaths.InstrumentsFolder,
            WindowTitles.Notices.ExportInstruments, WindowTitles.Successes.InstrumentsExported);
        return FolderExport.WriteAll(owner, kind, instruments.Select(instrument => ExportedFileOf(song, instrument)).ToList());
    }

    // An instrument of a song as an export writes it: a file named after it, holding it and the sample it plays.
    private static ExportedFile ExportedFileOf(Song song, Instrument instrument)
    {
        return new ExportedFile(InstrumentFile.FileNameFor(instrument.Name), path => InstrumentFile.Save(path, instrument, song.SampleFor(instrument)));
    }

    // Selects an instrument just added to the song and starts editing its name.
    private void SelectAddedInstrumentAndRename(Instrument instrument)
    {
        SelectAddedInstrument(instrument);
        PostInstrumentRename();
    }

    // Brings the instrument panel forward and starts editing the current instrument's name, where it can be renamed.
    private void OnRenameInstrument()
    {
        ShowPanel(PanelTab.Instrument);
        PostInstrumentRename();
    }

    // Starts editing the current instrument's name once the instrument panel has been brought forward.
    private void PostInstrumentRename()
    {
        Dispatcher.UIThread.Post(() => Instruments.StartRename(), DispatcherPriority.Input);
    }

    // Deselects every note, makes an instrument just added to the song the current one and records the edit.
    private void SelectAddedInstrument(Instrument instrument)
    {
        Roll.ClearSelection();
        _currentInstrumentId = instrument.Id;
        ShowChangedInstrumentList();
    }

    // Redraws everything that shows the song's instruments and records the edit, with the control it came from, after instruments were added or taken out.
    private void ShowChangedInstrumentList(object? source = null)
    {
        RefreshInstruments();
        MarkModified(source);
    }

    // Puts the current SMW instrument back at SMW's own values, as an edit of the button it came from.
    private void OnRevertInstrument(object source)
    {
        if (CurrentInstrument is not { IsSmw: true } instrument)
        {
            return;
        }

        _song.RevertSmwInstrument(instrument.Id);
        OnInstrumentEdited(source);
    }

    // Deletes the current instrument and every note that plays it, asking first where any note does.
    private async void OnDeleteInstrument()
    {
        if (CurrentInstrument is not { IsSmw: false } instrument)
        {
            return;
        }

        int noteCount = _song.NoteCountUsingInstrument(instrument.Id);
        if (!await IsInstrumentDeleteConfirmed(instrument, noteCount))
        {
            return;
        }

        _song.DeleteInstrument(instrument.Id);
        ForgetDeletedNotesAndInstrument(noteCount);
        ShowChangedInstrumentList();
    }

    // Whether an instrument may go: always where no note plays it, and otherwise where the user answers yes to deleting those notes with it.
    private async Task<bool> IsInstrumentDeleteConfirmed(Instrument instrument, int noteCount)
    {
        if (noteCount == 0)
        {
            return true;
        }

        return await MessageDialog.IsAnsweredYes(this, QuestionsAndNotices.DeleteInstrument(instrument.Name, noteCount), WindowTitles.Notices.DeleteInstrument);
    }

    // Rebuilds both instrument drop-downs from the song and points the panels, the roll and the Sample Editor at it, the current instrument falling back
    // to the first one and then to none where it has gone.
    private void RefreshInstruments()
    {
        if (CurrentInstrument is not { } current || !_song.PickableInstruments.Contains(current))
        {
            _currentInstrumentId = _song.StartingInstrument?.Id;
        }

        FlagGuard.RunWithFlagSet(ref _isWritingInstrumentDropDowns, ShowInstrumentItems);
        ShowInstrumentSelection();
        Roll.CurrentInstrumentId = _currentInstrumentId;
        Roll.Refresh();
        ShowCurrentInstrumentInPanels();
        _sampleEditor?.ShowSamples(_song);
    }

    // Shows the current instrument in the instrument panel and brings the note panel up to date with it.
    private void ShowCurrentInstrumentInPanels()
    {
        ShowCurrentInstrument();
        ShowNotePanel();
    }

    // Shows the current instrument in the instrument panel, the instrument sounding endlessly following it there.
    private void ShowCurrentInstrument()
    {
        Instruments.Show(_song, CurrentInstrument);
        FollowCurrentInstrumentWithEndlessAudition();
    }

    // Gives both instrument drop-downs a list of their own holding a row per instrument a note can be given, and notes which instrument each row stands for.
    private void ShowInstrumentItems()
    {
        Instruments.InstrumentItems = InstrumentRows();
        var noteRows = InstrumentRows();
        NoteInstrumentBox.ItemsSource = noteRows;
        _instrumentIdsByRow = [.. noteRows.Select(row => (row as InstrumentItem)?.Id)];
    }

    // The rows of an instrument drop-down: the instruments a note can be given in the song's order, a divider between the song's own and the SMW ones,
    // each marked by whether any note plays its instrument.
    private List<object> InstrumentRows()
    {
        var rows = DividedGroups.Join<object>(_song.PickableInstruments.GroupBy(instrument => instrument.IsSmw).Select(group => group.Select(InstrumentItem.Of)), () => UnpickableRows.Divider());
        UsageMarks.MarkInstrumentRows(_song, rows);
        return rows;
    }

    // Marks the rows of every drop-down listing instruments or samples by whether any note uses theirs, which any edit can change.
    private void MarkUnusedRows()
    {
        UsageMarks.MarkInstrumentRows(_song, NoteInstrumentBox.Items);
        Instruments.MarkUnusedRows();
        _sampleEditor?.MarkUnusedRows();
    }

    // Picking an instrument from the instrument panel's drop-down.
    private void OnInstrumentPicked(object? picked)
    {
        SelectPickedInstrument(picked);
    }

    // Picking an instrument from the note panel's drop-down, which does what the instrument panel's does.
    private void OnNoteInstrumentSelected(object? sender, SelectionChangedEventArgs e)
    {
        SelectPickedInstrument(NoteInstrumentBox.SelectedItem);
    }

    // Selects the instrument of a drop-down row the user picked, ignoring a selection written into the drop-downs from the song.
    private void SelectPickedInstrument(object? picked)
    {
        if (_isWritingInstrumentDropDowns || picked is not InstrumentItem item)
        {
            return;
        }

        SelectInstrument(item.Id);
    }

    // Makes an instrument the current one, re-points the selected notes at it as an undo step of its own, and shows it in both panels and in the note preview
    // under a still cursor.
    private void SelectInstrument(int instrumentId)
    {
        MakeInstrumentCurrent(instrumentId);
        if (Roll.SetSelectedInstrument(instrumentId))
        {
            MarkModified();
        }

        ShowInstrumentSelection();
        ShowCurrentInstrumentInPanels();
        Roll.ContentMoved();
    }

    // Makes an instrument the current one, and the one the roll places notes with.
    private void MakeInstrumentCurrent(int instrumentId)
    {
        _currentInstrumentId = instrumentId;
        Roll.CurrentInstrumentId = instrumentId;
    }

    // Points the instrument panel's drop-down at the current instrument and the note panel's at the selected notes' own.
    private void ShowInstrumentSelection()
    {
        int currentInstrumentIndex = _currentInstrumentId is int id ? IndexOfInstrument(id) : NoInstrumentIndex;
        int noteIndex = SelectedNotesInstrumentIndex(currentInstrumentIndex);
        FlagGuard.RunWithFlagSet(ref _isWritingInstrumentDropDowns, () =>
        {
            Instruments.SelectedInstrumentIndex = currentInstrumentIndex;
            NoteInstrumentBox.SelectedIndex = noteIndex;
        });
    }

    // Where the selected notes' shared instrument sits in the drop-downs: nowhere where they play more than one, and the current instrument's place where nothing is selected.
    private int SelectedNotesInstrumentIndex(int currentIndex)
    {
        var notes = Roll.SelectedNotes;
        if (notes.Count == 0)
        {
            return currentIndex;
        }

        return FieldInput.SharedValue(notes, note => note.InstrumentId) is int sharedId ? IndexOfInstrument(sharedId) : NoInstrumentIndex;
    }

    // Where an instrument sits in the drop-downs, or nowhere where they do not offer it.
    private int IndexOfInstrument(int instrumentId)
    {
        return _instrumentIdsByRow.IndexOf(instrumentId);
    }

    // Refuses a note for want of an instrument, bringing the instrument panel forward with the message.
    private async void OnPlacementRefused()
    {
        ShowPanel(PanelTab.Instrument);
        await MessageDialog.Show(this, "Create an instrument before placing notes.", WindowTitles.Notices.NoInstrument);
    }

    // Gives the current instrument the name its rename finished with, as an undo step of its own, or says in a box why the name is refused.
    private async void OnInstrumentRenameRequested(string name)
    {
        if (CurrentInstrument is not { } instrument)
        {
            return;
        }

        if (_song.InstrumentNameRefusal(instrument, name) is { } refusal)
        {
            await MessageDialog.Show(this, refusal, WindowTitles.Failures.FailedToRenameInstrument);
            return;
        }

        instrument.Name = name;
        OnInstrumentEdited(Instruments);
    }

    // Brings everything an instrument panel edit reaches up to date and records it, a run of edits from one field being one undo step.
    private void OnInstrumentEdited(object source)
    {
        if (_song.SyncNotesWithInstruments())
        {
            AdoptQuantization(Roll.SelectedNotes);
            ShowQuantization();
        }

        MarkModified(source);
        RetuneSoundingInstrument();
        RefreshInstruments();
        RefreshInstrumentDefaultLanes();
        ShowNotePanel();
    }

    // Puts the current instrument's tuning into the notes already sounding it.
    private void RetuneSoundingInstrument()
    {
        if (_audio is null || CurrentInstrument is not { } instrument)
        {
            return;
        }

        _audio.Mixer.RetuneInstrument(instrument, _song.SoundingTuningOf(instrument));
    }

    // Redraws the lanes whose override lines follow an instrument's defaults: the channel volume, the pan and the channel echo.
    private void RefreshInstrumentDefaultLanes()
    {
        ChannelVolumes.Refresh();
        Pans.Refresh();
        ChannelEchoes.Refresh();
    }
}
