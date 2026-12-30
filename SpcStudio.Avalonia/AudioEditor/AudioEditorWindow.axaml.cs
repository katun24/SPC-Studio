using System.IO;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SpcStudio.Audio;
using SpcStudio.Controls;
using SpcStudio.Model;
using SpcStudio.Theme;

namespace SpcStudio;

// The Audio Editor: a WAV, MP3 or FLAC file opened whole and shown as a waveform - a stereo file's two channels apart, each with a solo toggle, and
// mixable or playable mixed into one - cut, copied, pasted, mixed into and trimmed on either channel or both through the clipboard it shares with the Sample Editor, every
// change undoable, played as it sounds through an output device of its own under the transport bar's volume and speed, and the selection taken out of it
// as a new sample of the song.
public partial class AudioEditorWindow : WaveformWindow
{
    private const string LeftChannelName = "L";
    private const string RightChannelName = "R";
    private const string OpeningAudioFileLine = "Opening Audio File...";
    private const double OpeningWidth = 1400;
    private const double LeastWidth = 760;
    private const double TwoChannelWaveformHeight = 400;
    private const bool IsPlayedAsMonoWhenOpened = false;

    private static readonly int[] StereoChannels = [OpenedAudio.LeftChannel, OpenedAudio.RightChannel];
    private readonly WavePreviewTransport _wavePreview;
    private readonly IAudioOutput? _output;
    private readonly AudioFilePreview? _player;
    private readonly Func<bool> _isFollowPlaybackOn = () => false;
    private readonly MuteAndSolo _channelSolos = new(OpenedAudio.StereoChannelCount);
    private readonly AudioEditorHistory _history = new();
    private readonly MuteSoloToggle[] _soloToggles;
    private readonly RecentFiles<RecentFile> _recentFiles = new();
    private OpenedAudio? _audio;
    private object _waveIdentity = new();
    private bool _isWaveformSizedForTwoChannels = true;
    private bool _isPlayedAsMono = IsPlayedAsMonoWhenOpened;

    // Builds the window at its opening width with the waveform at its height for what it is sized for, opens an output device for its player where one
    // will open, ties the player to the waveform and the transport bar, puts a solo toggle beside each of a stereo file's channels, puts Undo and Redo and
    // the editing items shared with the Sample Editor in its Edit menu, and carries out the waveform's editing keys.
    public AudioEditorWindow() : base(OpeningWidth, LeastWidth)
    {
        InitializeComponent();
        EditKindMenuItems.FillWaveformEditMenu(EditMenu, _history, Undo, Redo, CanApplyEdit, ApplyEdit);
        KeepWaveformHeight(WaveFrame);
        SetWaveformHeight(WaveformHeightFor(_isWaveformSizedForTwoChannels));
        Transport.Buttons.UseTooltips(Tooltips.PlayOrLoopAudio, Tooltips.StopAudio, Tooltips.PauseAudio, Tooltips.StopPlayingAudio);
        WaveFrame.Waveform.EditRequested += ApplyEdit;
        WaveFrame.Waveform.SelectionChanged += ShowButtonAvailability;
        _soloToggles =
        [
            ChannelSoloToggle(OpenedAudio.LeftChannel, LeftChannelName, Tooltips.PlayLeftChannelSolo),
            ChannelSoloToggle(OpenedAudio.RightChannel, RightChannelName, Tooltips.PlayRightChannelSolo),
        ];
        ShowChannelPlayback();
        FieldResets.OnReset(MonoCheckBox, () => PlayAsMono(IsPlayedAsMonoWhenOpened));
        (_output, _player) = OpenPlayer();
        _wavePreview = new WavePreviewTransport(this, WaveFrame.Waveform, Transport.Buttons, () => _player, StartPlayerOn, (span, _) => RetargetPlayerOn(span));
        _wavePreview.PlayheadMoved += FollowPlayback;
        _wavePreview.PlayheadMoved += ShowPlaybackTime;
        _wavePreview.Stopped += ShowPlaybackTime;
        HookTransport();
        ShowButtonAvailability();
        Closed += (_, _) => _output?.Dispose();
    }

    // Builds the window with the waveform's view following the playhead whenever the main window's Follow Playback is on, and the files last opened here
    // under the Audio menu's Recent Files.
    public AudioEditorWindow(Func<bool> isFollowPlaybackOn, RecentFiles<RecentFile> recentFiles) : this()
    {
        _isFollowPlaybackOn = isFollowPlaybackOn;
        _recentFiles = recentFiles;
        RecentFilesMenu.Wire(this, RecentFilesItem, recentFiles, OpenFile);
    }

    // Raised with the opened file's name, the selected points and their rate, for a sample to be made of them and added to the song.
    public event Action<string, short[], int>? SampleCreated;

    // Reads a file behind a progress box, shows it in place of whatever was showing and lists it in Recent Files, or says in a box why it cannot be read and keeps what was
    // showing, as it does where the box's Cancel is pressed.
    public async Task OpenFile(string path)
    {
        var read = await ProgressDialog.RunUnderOneLine(this, WindowTitles.OpenAudioFile, OpeningAudioFileLine, (_, _) => AudioFileReader.Read(path),
            ex => ex is IOException or InvalidDataException or UnauthorizedAccessException ? ex.Message : null);
        if (read.FailureMessage is { } failure)
        {
            await MessageDialog.Show(this, failure, WindowTitles.Failures.FailedToOpenAudioFile);
            return;
        }

        if (read.IsCancelled || read.Value is not { } audio)
        {
            return;
        }

        Show(audio, audio.FileName);
        _recentFiles.Remember(new RecentFile(path));
    }

    // Shows a sample of the song as the Sample Editor plays it, under its name, in place of whatever was showing.
    public void ShowSample(Sample sample)
    {
        Show(OpenedAudio.Mono(sample.FileName, sample.Decoded.Points, sample.PreviewRateHz), sample.Name);
    }

    // Opens audio in place of whatever was showing, its view starting again, with a name for it in the title bar, both channels heard each on its own
    // side, the transport bar's sliders back where they start and the history started again from it.
    private void Show(OpenedAudio audio, string shownName)
    {
        _waveIdentity = new object();
        Display(audio);
        _isPlayedAsMono = IsPlayedAsMonoWhenOpened;
        ClearChannelSolos();
        Transport.ResetPlayback();
        Title = WindowTitles.WithDocument(WindowTitles.AudioEditor, shownName);
        _history.Reset(CurrentState());
    }

    // Stops playback, which reads the audio being replaced, and draws audio in its place.
    private void Display(OpenedAudio audio)
    {
        _wavePreview.Stop();
        Draw(audio);
    }

    // Draws audio in place of whatever was showing, leaving playback as it is, the solo toggles and the Mono check box shown only for stereo and the
    // waveform at its height for the audio's channel count.
    private void Draw(OpenedAudio audio)
    {
        _audio = audio;
        WaveFrame.Waveform.Wave = WaveAudio.Of(audio, _waveIdentity);
        WaveFrame.Ruler.SetPointsPerSecond(audio.RateHz);
        WaveFrame.ChannelHeaders.IsVisible = audio.IsStereo;
        MonoCheckBox.IsVisible = audio.IsStereo;
        Transport.Buttons.IsEnabled = _player is not null;
        SizeWaveformFor(audio);
        ShowPlaybackTime();
        ShowButtonAvailability();
    }

    // Makes the waveform its height for audio's channel count where it is sized for the other count, keeping whatever height it was dragged to where not.
    private void SizeWaveformFor(OpenedAudio audio)
    {
        if (audio.IsStereo == _isWaveformSizedForTwoChannels)
        {
            return;
        }

        _isWaveformSizedForTwoChannels = audio.IsStereo;
        SetWaveformHeight(WaveformHeightFor(_isWaveformSizedForTwoChannels));
    }

    // The waveform's height for two channels or for one.
    private static double WaveformHeightFor(bool isTwoChannels)
    {
        return isTwoChannels ? TwoChannelWaveformHeight : OneChannelWaveformHeight;
    }

    // What the editor shows now - its audio, which channels are soloed and whether they play mixed into one - with the view it is seen through.
    private AudioEditorState CurrentState()
    {
        return new AudioEditorState(_audio, [.. StereoChannels.Select(_channelSolos.IsSoloed)], _isPlayedAsMono, CurrentView());
    }

    // Where the waveform is looking: its zoom, its scroll, and the channels and the run of points selected.
    private AudioEditorView CurrentView()
    {
        var waveform = WaveFrame.Waveform;
        return new AudioEditorView(waveform.PixelsPerPoint, waveform.LeftmostPoint, waveform.SelectedChannels, waveform.SelectionStart, waveform.SelectionEnd);
    }

    // Puts the waveform back where a view was looking: its zoom, its scroll, and the channels and the run of points selected.
    private void ShowView(AudioEditorView view)
    {
        var waveform = WaveFrame.Waveform;
        waveform.PixelsPerPoint = view.PixelsPerPoint;
        waveform.LeftmostPoint = view.LeftmostPoint;
        waveform.SelectOnChannels(view.SelectedChannels, view.SelectionStart, view.SelectionEnd);
    }

    // Makes a change and takes what the editor then shows as an undo step made from a control, with the view it was changed through.
    private void RecordChange(Action change, object? source)
    {
        var viewBefore = CurrentView();
        change();
        _history.Record(CurrentState(), viewBefore, EditStep.UndoKeyFor(source));
    }

    // Steps back one change, where there is one.
    private void Undo()
    {
        _history.TryUndo(Restore);
    }

    // Steps forward one undone change, where there is one.
    private void Redo()
    {
        _history.TryRedo(Restore);
    }

    // Puts a state from the history back: its audio where it is not the audio showing, its solos, whether its channels play mixed into one, and the view
    // it was seen through.
    private void Restore(AudioEditorState state)
    {
        if (state.Audio is { } audio && !ReferenceEquals(audio, _audio))
        {
            DrawRestored(audio);
        }

        bool[] noChannelMuted = new bool[state.SoloedChannels.Length];
        _channelSolos.SetAll(noChannelMuted, state.SoloedChannels);
        _isPlayedAsMono = state.IsPlayedAsMono;
        ShowChannelPlayback();
        ShowView(state.View);
    }

    // Draws audio an undo or a redo puts back, playback going on into it where it is the audio showing mixed into one or back from that, and stopping
    // otherwise.
    private void DrawRestored(OpenedAudio audio)
    {
        if (IsShownAudioRemixed(audio))
        {
            Draw(audio);
            return;
        }

        Display(audio);
    }

    // Whether audio is the audio showing mixed into one or back from that: the same length over another count of channels.
    private bool IsShownAudioRemixed(OpenedAudio audio)
    {
        return _audio is { } shownAudio && audio.Channels.Length != shownAudio.Channels.Length && audio.PointCount == shownAudio.PointCount;
    }

    // A solo toggle for a channel with its tooltip, added under the channel's name to the column beside the waveform.
    private MuteSoloToggle ChannelSoloToggle(int channel, string channelName, string tooltip)
    {
        var toggle = MuteSoloToggle.CreateSolo(channel, OnChannelSoloToggled);
        ToolTip.SetTip(toggle.Button, tooltip);
        WaveFrame.ChannelHeaders.AddChannel(channelName, toggle.Button);
        return toggle;
    }

    // Solos a channel alone, taking the other's solo off, or unsolos it, as its toggle was pressed, as an undo step.
    private void OnChannelSoloToggled(int channel, bool isSoloed)
    {
        RecordChange(() =>
        {
            _channelSolos.Clear();
            _channelSolos.SetSoloed(channel, isSoloed);
            ShowChannelPlayback();
        }, _soloToggles[channel].Button);
    }

    // Takes every solo off, both channels heard.
    private void ClearChannelSolos()
    {
        _channelSolos.Clear();
        ShowChannelPlayback();
    }

    // Plays the channels mixed into one, or each on its own again, as the Mono check box is ticked or unticked.
    private void OnMonoClick(object? sender, RoutedEventArgs e)
    {
        PlayAsMono(MonoCheckBox.IsChecked == true);
    }

    // Plays the channels mixed into one, or each on its own again, as an undo step under the Mono check box, where that changes how they play.
    private void PlayAsMono(bool isPlayedAsMono)
    {
        if (isPlayedAsMono == _isPlayedAsMono)
        {
            return;
        }

        RecordChange(() =>
        {
            _isPlayedAsMono = isPlayedAsMono;
            ShowChannelPlayback();
        }, MonoCheckBox);
    }

    // Draws the Mono check box ticked or not and each solo toggle in its channel's state, grayed while Mono is ticked, and has the player play the one
    // channel left heard on both sides, each on its own side, or the two mixed into one - a loaded player on from where it is.
    private void ShowChannelPlayback()
    {
        MonoCheckBox.IsChecked = _isPlayedAsMono;
        for (int channel = 0; channel < _soloToggles.Length; channel++)
        {
            _soloToggles[channel].Button.IsEnabled = !_isPlayedAsMono;
            _soloToggles[channel].ShowState(_channelSolos.IsSoloed(channel), ThemeResource.TextPrimaryBrush);
        }

        _player?.HearChannelAlone(ChannelHeardAlone());
        if (_audio is not { } audio || _player is not { Point: not null } loadedPlayer)
        {
            return;
        }

        loadedPlayer.PlayInstead(PlayedAudio(audio));
    }

    // What the player plays of audio: its channels mixed into one where Mono is ticked on stereo audio, and the audio itself otherwise.
    private OpenedAudio PlayedAudio(OpenedAudio audio)
    {
        return _isPlayedAsMono && audio.IsStereo ? audio.MixedToMono() : audio;
    }

    // The one channel the solos leave heard, or null where they leave both or Mono is ticked.
    private int? ChannelHeardAlone()
    {
        if (_isPlayedAsMono)
        {
            return null;
        }

        int[] heardChannels = [.. StereoChannels.Where(channel => !_channelSolos.IsSilenced(channel))];
        return heardChannels.Length == 1 ? heardChannels[0] : null;
    }

    // Takes the transpose slider out of the transport bar, hands the bar's volume and speed to the player and its position slider to the marker, and
    // starts its sliders level with the waveform and ends its timer level with the frame.
    private void HookTransport()
    {
        Transport.LeaveOutTranspose();
        Transport.Buttons.IsEnabled = false;
        Transport.PlaybackChanged += ApplyPlayback;
        Transport.PositionMoved += point => WaveFrame.Waveform.MoveMarkerTo((int)Math.Round(point));
        WaveFrame.Waveform.MarkerMoved += ShowPlaybackTime;
        LayoutUpdated += (_, _) => Transport.AlignEnds(WaveFrame.Waveform, WaveFrame);
        ShowPlaybackTime();
    }

    // Hands the transport bar's volume and speed to the player.
    private void ApplyPlayback()
    {
        _player?.SetPlaybackVolume(Transport.VolumeGain);
        _player?.SetPlaybackSpeed(Transport.SpeedMultiplier);
    }

    // Writes the timer and the position slider from where the playhead is, or the marker while nothing is loaded to play, over the length of the audio -
    // all at the start while no audio shows.
    private void ShowPlaybackTime()
    {
        if (_audio is not { } audio)
        {
            Transport.ShowPosition(0, 0, 0, 0);
            return;
        }

        var waveform = WaveFrame.Waveform;
        int atPoint = waveform.PlayPoint ?? waveform.MarkerPoint;
        double rateHz = audio.RateHz;
        Transport.ShowPosition(atPoint, audio.PointCount, atPoint / rateHz, audio.PointCount / rateHz);
    }

    // Open Audio File's shortcut, undo's and redo's keys, the play keys and the waveform's keys, ahead of whatever has the focus.
    protected override void HandleWindowKeyDown(KeyEventArgs e)
    {
        if (ButtonStandIns.TryPressOnShortcut(e, [(Shortcuts.OpenAudioFile, OpenAudioFileButton)]))
        {
            return;
        }

        TakeWaveformWindowKey(e, _wavePreview, WaveFrame, Undo, Redo, null);
    }

    // An output device started on a player of the window's own, or neither where no device will open.
    private static (IAudioOutput? Output, AudioFilePreview? Player) OpenPlayer()
    {
        try
        {
            var output = new MiniAudioOutput();
            var player = new AudioFilePreview(output.SampleRate);
            output.Start(player);
            return (output, player);
        }
        catch (InvalidOperationException)
        {
            return (null, null);
        }
    }

    // Scrolls the waveform's view after the playhead where Follow Playback is on.
    private void FollowPlayback()
    {
        if (_isFollowPlaybackOn())
        {
            WaveFrame.KeepPlayheadInView();
        }
    }

    // Starts the player on a span of the file showing, as Mono has it played.
    private void StartPlayerOn(WavePreviewTransport.WaveSpan span)
    {
        if (_audio is { } audio)
        {
            _player?.Start(PlayedAudio(audio), span.StartPoint, span.EndPoint, span.LoopPoint);
        }
    }

    // Re-aims the player at a span of the file showing, which is never at another rate.
    private void RetargetPlayerOn(WavePreviewTransport.WaveSpan span)
    {
        _player?.Retarget(span.StartPoint, span.EndPoint, span.LoopPoint);
    }

    // Asks the user for a WAV, MP3 or FLAC file and opens it.
    private async void OnOpenAudioFileClick(object? sender, RoutedEventArgs e)
    {
        if (await FilePickers.OpenFile(this, WindowTitles.OpenAudioFile, AudioFileReader.DialogFilter, PickerId.OpenAudioFile, AppPaths.SamplesFolder) is { } path)
        {
            await OpenFile(path);
        }
    }

    // Grays the Create Sample button while nothing is selected, and the Mix To Mono button while the audio is not stereo.
    private void ShowButtonAvailability()
    {
        CreateSampleButton.IsEnabled = _audio is not null && WaveFrame.Waveform.HasSelection;
        MixToMonoButton.IsEnabled = _audio is { IsStereo: true };
    }

    // Grays each item of the Audio menu whose button is grayed, as the menu opens.
    private void OnAudioMenuOpened(object? sender, RoutedEventArgs e)
    {
        ButtonStandIns.GrayLikeButtons([(CreateSampleItem, CreateSampleButton), (MixToMonoItem, MixToMonoButton)]);
    }

    // Shows the file with its two channels mixed into one, in place of the two, keeping the view and playing on into it, as an undo step.
    private void OnMixToMonoClick(object? sender, RoutedEventArgs e)
    {
        if (_audio is not { IsStereo: true } audio)
        {
            return;
        }

        RecordChange(() =>
        {
            Draw(audio.MixedToMono());
            ClearChannelSolos();
        }, sender);
    }

    // Asks for the selection to be made a sample of the song - the selected channels mixed into one where both are selected - asking first where it is
    // long.
    private async void OnCreateSampleClick(object? sender, RoutedEventArgs e)
    {
        var waveform = WaveFrame.Waveform;
        if (_audio is not { } audio || !waveform.HasSelection)
        {
            return;
        }

        int pointCount = waveform.SelectedPointCount;
        if (LongSamples.IsLong(pointCount, audio.RateHz) && await MessageDialog.AskWithNamedAnswers(this, QuestionsAndNotices.LargeAudioChunkSelected,
            WindowTitles.Notices.CreateLargeSample, QuestionsAndNotices.CreateAnywayAnswer) != MessageAnswer.Yes)
        {
            return;
        }

        short[] selectedPoints = audio.CopiedPointsIn(waveform.SelectedChannels, waveform.SelectionStart, pointCount).MonoPoints();
        SampleCreated?.Invoke(audio.FileName, selectedPoints, audio.RateHz);
    }

    // Whether an edit has something to act on: a file showing, and what the Sample Editor's same edit needs.
    private bool CanApplyEdit(SampleEditKind kind)
    {
        return _audio is not null && PointEditRules.HasSomethingToActOn(kind, WaveFrame.Waveform);
    }

    // Carries out one of the editing keys or Edit menu items where it has something to act on: Copy and Cut put the selected channels' points on the
    // clipboard, Cut and Delete take them out, Paste puts the clipboard's in over the selection or at the marker, Paste Mixed adds them on from either,
    // and Trim keeps only the selection - each but Copy an undo step.
    private void ApplyEdit(SampleEditKind kind)
    {
        if (!CanApplyEdit(kind) || _audio is not { } audio)
        {
            return;
        }

        var waveform = WaveFrame.Waveform;
        var selectedChannels = waveform.SelectedChannels;
        int selectionStart = waveform.SelectionStart;
        int selectedPointCount = waveform.SelectedPointCount;
        if (PointEditRules.CopiesSelection(kind))
        {
            WaveformClipboard.Copied = audio.CopiedPointsIn(selectedChannels, selectionStart, selectedPointCount);
        }

        if (PointEditRules.RemovesSelection(kind))
        {
            ShowEdit(audio.WithPointsRemoved(selectedChannels, selectionStart, selectedPointCount), selectedChannels, selectionStart, selectionStart);
            return;
        }

        switch (kind)
        {
            case SampleEditKind.Paste:
                PasteCopied(audio, (pastePlace, pastedRuns) => audio.WithPointsReplaced(pastePlace.Channels, pastePlace.FirstPoint, pastePlace.ReplacedPointCount, pastedRuns));
                break;

            case SampleEditKind.PasteMixed:
                PasteCopied(audio, (pastePlace, pastedRuns) => audio.WithPointsMixedIn(pastePlace.Channels, pastePlace.FirstPoint, pastedRuns));
                break;

            case SampleEditKind.Trim:
                ShowEdit(audio.Trimmed(selectionStart, selectionStart + selectedPointCount), selectedChannels, 0, selectedPointCount);
                break;
        }
    }

    // Pastes the copied points where a paste goes, one run for each of its channels converted to the audio's rate, through an edit given that place and
    // the runs, leaving the pasted points selected.
    private void PasteCopied(OpenedAudio audio, Func<PastePlace, short[][], OpenedAudio> paste)
    {
        if (WaveformClipboard.Copied is not { } copied)
        {
            return;
        }

        var pastePlace = PointEditRules.PastePlaceIn(WaveFrame.Waveform);
        short[][] pastedRuns = copied.ChannelsAt(pastePlace.Channels.Count, audio.RateHz);
        ShowEdit(paste(pastePlace, pastedRuns), pastePlace.Channels, pastePlace.FirstPoint, pastePlace.FirstPoint + pastedRuns[0].Length);
    }

    // Shows audio an edit made in place of what was showing, keeping the view, with a run of points selected on a run of channels, as an undo step.
    private void ShowEdit(OpenedAudio edited, ChannelRange selectedChannels, int selectionStart, int selectionEnd)
    {
        RecordChange(() =>
        {
            Display(edited);
            WaveFrame.Waveform.SelectOnChannels(selectedChannels, selectionStart, selectionEnd);
        }, null);
    }
}
