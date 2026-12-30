using System.IO;
using System.Text.Json;
using SpcStudio.Controls;
using SpcStudio.Export;

namespace SpcStudio;

// What the app remembers between sessions in its own folder: the window's placement, the panels', the app's preferences and Loop Options, where each file
// dialog was last used, the song that was open and the files each window's Recent Files lists.
public sealed class AppSettings
{
    public const bool DefaultOpenMmlAfterExport = true;
    public const bool DefaultDoesRomExtractionIncludeSmwOriginals = false;
    public const bool DefaultDoesCheckForUpdatesAtLaunch = true;
    private const string SettingsFileName = "settings.json";

    private static readonly string SettingsFilePath = Path.Combine(AppPaths.SettingsDirectory, SettingsFileName);
    private static readonly JsonSerializerOptions IndentedJsonOptions = new() { WriteIndented = true };

    public int Left { get; set; }
    public int Top { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool Maximized { get; set; }
    public PanelPlacement InstrumentPanel { get; set; } = new();
    public PanelPlacement NotePanel { get; set; } = new();
    public PanelPlacement SongPanel { get; set; } = new();
    public PanelPlacement ChannelPanel { get; set; } = new();
    public PanelPlacement PanelGroup { get; set; } = new();
    public PanelPlacement SpcPlayerPanels { get; set; } = new();
    public bool FollowPlayback { get; set; } = true;
    public bool AuditionNotes { get; set; } = true;
    public bool DoesPlacementDragResize { get; set; }
    public bool ShowOtherChannels { get; set; } = true;
    public bool ShowAllTones { get; set; }
    public bool DoesSelectionOpenNotePanel { get; set; }
    public bool DoesRegroupDynamicVoices { get; set; } = SpcTranscriptionOptions.DefaultDoesRegroupDynamicVoices;
    public bool DoesLeaveOutMutedChannels { get; set; }
    public bool IsRulerCountingTicks { get; set; }
    public int DragScrollColumns { get; set; } = EdgeScroll.DefaultStepColumns;
    public int ZoomStepPercent { get; set; } = RollMetrics.DefaultZoomStepPercent;
    public bool IsShortestLoopPreferred { get; set; } = LoopOptions.DefaultIsShortestLoopPreferred;
    public bool DoesFindLoopTryStartsBetweenBlocks { get; set; } = LoopOptions.DefaultDoesFindLoopTryStartsBetweenBlocks;
    public bool DoesFindLoopFitToBlocks { get; set; } = LoopOptions.DefaultDoesFindLoopFitToBlocks;
    public bool DoesFindLoopFlattenVolume { get; set; } = LoopOptions.DefaultDoesFindLoopFlattenVolume;
    public bool DoesFindLoopCrossfade { get; set; } = LoopOptions.DefaultDoesFindLoopCrossfade;
    public bool DoesFindLoopSmoothCycles { get; set; } = LoopOptions.DefaultDoesFindLoopSmoothCycles;
    public int SmoothCyclesEffectPercent { get; set; } = LoopOptions.DefaultSmoothCyclesEffectPercent;
    public int CrossfadeLengthPercent { get; set; } = LoopOptions.DefaultCrossfadeLengthPercent;
    public int FitLoopMaxRateLossPercent { get; set; } = LoopOptions.DefaultFitLoopMaxRateLossPercent;
    public string? AmkDirectory { get; set; }
    public string? RomPath { get; set; }
    public bool OpenMmlAfterExport { get; set; } = DefaultOpenMmlAfterExport;
    public bool DoesRomExtractionIncludeSmwOriginals { get; set; } = DefaultDoesRomExtractionIncludeSmwOriginals;
    public bool DoesCheckForUpdatesAtLaunch { get; set; } = DefaultDoesCheckForUpdatesAtLaunch;
    public string? OutputDevice { get; set; }
    public MmlExportOptions MmlExport { get; set; } = MmlExportOptions.Default;
    public string? SongPath { get; set; }
    public List<RecentSongFile> RecentFiles { get; set; } = new();
    public List<RecentFile> RecentSpcPlayerFiles { get; set; } = new();
    public List<RecentFile> RecentSampleEditorFiles { get; set; } = new();
    public List<RecentFile> RecentAudioEditorFiles { get; set; } = new();

    // The folder each file dialog was last used in, keyed by the dialog's picker id.
    public Dictionary<string, string> LastFolders { get; set; } = new();

    // The saved settings, or null where there are none, they cannot be read or they would put the window at no size.
    public static AppSettings? Load()
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                return null;
            }

            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsFilePath));
            if (settings is null || settings.Width <= 0 || settings.Height <= 0)
            {
                return null;
            }

            return settings;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Writes the settings to the app's folder, letting a failure pass.
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.SettingsDirectory);
            File.WriteAllText(SettingsFilePath, JsonSerializer.Serialize(this, IndentedJsonOptions));
        }
        catch (Exception)
        {
        }
    }
}
