using System.IO;
using SpcStudio.Audio;
using SpcStudio.Export;
using SpcStudio.Model;

namespace SpcStudio.Import;

// Turns a parsed MML file into a song, refusing the whole file wherever the song could not play as the ROM plays it.
public static partial class MmlImporter
{
    public const string DialogFilter = "AddmusicK MML (*.txt)|*.txt" + DialogFilters.Separator + DialogFilters.AllFiles;
    public const string Extension = ".txt";
    public const int StageCount = 3;
    public const int LibraryStageCount = 2;
    private const int EventsPerProgressReport = 1024;
    private const int RemoteBlockChannelNumber = -1;
    private const string ReadingStage = "Reading the song";
    private const string EventsReadStage = "events read";
    private const string TempoLaneName = "tempo";
    private const string SongVolumeLaneName = "song volume";

    // Reads a song's text from any folder, the samples it names from beside it or from an AddmusicK install, and any sample group it pulls in from that install.
    public static Song Load(string path, string? amkRoot, Action<string>? warn = null, Action<string, int, int>? progress = null, CancellationToken cancel = default)
    {
        var (file, songFolder) = ReadText(path, progress);
        return BuildFromInstall(file, amkRoot, songFolder, warn, progress, cancel);
    }

    // Reads only the instruments and samples a song's text declares, from any folder, as a song holding nothing else - the channels left unread, so
    // nothing they hold can refuse it.
    public static Song LoadLibrary(string path, string? amkRoot, Action<string, int, int>? progress = null, CancellationToken cancel = default)
    {
        var (file, songFolder) = ReadText(path, progress);
        return BindFromInstall(file, amkRoot, songFolder, (readSample, readGroup) => BuildLibrary(file, readSample, readGroup, progress, cancel));
    }

    // A song's text parsed, with the folder it stands in.
    private static (MmlFile File, string SongFolder) ReadText(string path, Action<string, int, int>? progress)
    {
        progress?.Invoke(ReadingStage, 0, 0);
        var file = MmlParser.Parse(File.ReadAllText(path));
        return (file, Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".");
    }

    // Binds a parsed file to a song, reading each sample it names from beside the song or from an AddmusicK install, and any sample group it
    // pulls in from the install, refusing a group the install does not define and every group where there is no install.
    public static Song BuildFromInstall(
        MmlFile file, string? amkRoot, string songFolder, Action<string>? warn = null, Action<string, int, int>? progress = null,
        CancellationToken cancel = default)
    {
        return BindFromInstall(file, amkRoot, songFolder, (readSample, readGroup) => Build(file, readSample, readGroup, warn, progress, cancel));
    }

    // Makes a song out of a parsed file by a binding step handed the sample and group readers over the song's folder and an AddmusicK install,
    // refusing a group the install does not define and every group where there is no install, then takes whole samples over trimmed ones.
    private static Song BindFromInstall(
        MmlFile file, string? amkRoot, string songFolder, Func<Func<string, byte[]?>, Func<string, IReadOnlyList<string>?>, Song> bind)
    {
        // The paths of each group the install's groups file defines, read once and only when asked, or null where there is no install or no such file.
        var sampleGroupsByName = new Lazy<IReadOnlyDictionary<string, IReadOnlyList<string>>?>(() => amkRoot is null ? null : SampleGroups.ReadPathsByGroup(amkRoot));

        // The paths of a group the install's groups file defines, or null where it defines no such group, refusing every group where there is no install.
        IReadOnlyList<string>? GroupPaths(string groupName, int line)
        {
            if (amkRoot is null)
            {
                throw MmlImportException.SampleGroupWithoutAmk(groupName, line);
            }

            return sampleGroupsByName.Value?.GetValueOrDefault(groupName);
        }

        if (file.Samples.FirstOrDefault(entry => entry.IsGroup && GroupPaths(entry.Name, entry.Line) is null) is { } undefinedGroup)
        {
            throw MmlImportException.SampleGroupNotInInstall(undefinedGroup.Name, undefinedGroup.Line);
        }

        var song = bind(
            name =>
            {
                string samplePath = AmkSampleLookup.PathOf(amkRoot, songFolder, name);
                if (!File.Exists(samplePath))
                {
                    throw amkRoot is null
                        ? MmlImportException.SampleNotBesideSong(name, samplePath)
                        : MmlImportException.SampleNotFound(name, AmkSampleLookup.BesideSong(songFolder, name), samplePath);
                }

                return File.ReadAllBytes(samplePath);
            },
            group => GroupPaths(group, MmlImportException.WholeSongLine));

        TakeWholeSamplesOverTrimmed(song, amkRoot, songFolder, file.SamplePath);
        return song;
    }

    // Swaps each sample the song read out of the trimmed folder for the whole one it was cut from, where that file can be read and its name is free.
    private static void TakeWholeSamplesOverTrimmed(Song song, string? amkRoot, string songFolder, string samplePath)
    {
        foreach (var trimmedSample in song.Samples)
        {
            if (SampleTrim.UntrimmedFileName(trimmedSample.FileName) is not { } wholeFileName || song.HasSample(wholeFileName))
            {
                continue;
            }

            if (ReadableFiles.BytesOrNull(AmkSampleLookup.PathOf(amkRoot, songFolder, Path.Combine(samplePath, wholeFileName))) is not { } wholeBytes)
            {
                continue;
            }

            try
            {
                song.ReplaceSample(Sample.FromBytes(wholeFileName, wholeBytes) with { Id = trimmedSample.Id });
            }
            catch (InvalidDataException)
            {
            }
        }
    }

    // Binds a parsed file to a song, taking sample bytes and sample groups from the two readers rather than from a disk.
    public static Song Build(
        MmlFile file, Func<string, byte[]?> readSample, Func<string, IReadOnlyList<string>?>? readGroup = null, Action<string>? warn = null,
        Action<string, int, int>? progress = null, CancellationToken cancel = default)
    {
        var song = NewSong(file);
        file = RewriteStreamsBeforeWalk(file, warn);
        var bound = BindLibrary(song, file, readSample, readGroup, progress, cancel);
        var globalTransposes = GlobalTransposes.From(file.Channels);

        // The driver's wait time at any tick, read off the light staccato toggles the first time it is asked for.
        var waitTimeAt = new Lazy<Func<int, int>>(() => MmlRemoteExpansion.WaitTimeLookup(file));

        var walked = WalkChannels(song, file, bound, globalTransposes, waitTimeAt, progress, cancel);
        int songEndTick = walked.EndTick ?? 0;
        if (songEndTick < 1)
        {
            throw MmlImportException.SongZeroTicks();
        }

        WarnTransposesAcrossLoop(file.DoesLoop, walked.TransposesAcrossLoop, songEndTick, warn);
        WarnGlobalTransposeAcrossLoop(file, walked.LoopTick, globalTransposes, songEndTick, warn);
        WarnNotesAtNoPitch(walked, warn);
        WarnIgnoredCommands(walked.IgnoredCommands, warn);
        var regionCommands = new RegionLaneCommands();
        var secondVibratoFades = new List<(int Channel, int Tick)>();
        ReadSongWideRegionLanes(song, walked, regionCommands, warn);
        for (int channel = 0; channel < Song.DriverChannelCount; channel++)
        {
            ApplyChannelLanes(song, file, channel, walked, regionCommands, secondVibratoFades, warn);
        }

        WarnSecondVibratoFades(secondVibratoFades, warn);

        // The channels' echo bits as they stand from each tick on, written once the roll's length is settled.
        var echoSendMasks = new List<(int Tick, int SendMask)>();
        ApplyEcho(song, walked, file.DoesLoop ? walked.LoopTick ?? 0 : null, echoSendMasks, warn);
        ApplyStaccato(song, walked.StaccatoToggles, songEndTick);
        if (walked.HasTempoImmunity)
        {
            song.HasTempoImmunity = true;
        }

        ApplyVelocityTable(song, walked.VelocityTableSwitches);
        PlaceMarkers(song, walked.LoopTick, songEndTick);

        // The units and markers as the file says them, which a change at the song's end would carry out along with the roll.
        var echoRuns = song.EchoRuns.ToList();
        var staccatoUnits = song.StaccatoUnits.ToList();
        var (endTick, loopTick) = (song.EndTick, song.LoopTick);
        ApplyRegionLanes(song, regionCommands, warn);
        for (int channel = 0; channel < Song.DriverChannelCount; channel++)
        {
            MoveFiredLaneChangesOntoNotes(song, channel, walked.BeforeKeyOffFires[channel]);
        }

        song.SetEchoRuns(echoRuns);
        song.SetStaccatoUnits(staccatoUnits);
        song.SetMarkers(endTick, loopTick);

        var cutsHeard = new CutsHeard();
        for (int channel = 0; channel < Song.DriverChannelCount; channel++)
        {
            CutNotes(
                song, channel, walked.CutsInsideNotes[channel], TuningCuts(song, channel, walked.EnvelopeWrites[channel]), walked.NotesReadFrom, walked.HandingNoteTicks[channel],
                waitTimeAt, cutsHeard);
            ApplyEnvelope(song, channel, walked.EnvelopeWrites[channel]);
            VerifyEnvelope(song, channel, walked.EnvelopeWrites[channel]);
            ApplyAmplify(song, channel, walked.Amplifies[channel]);
            BringBackTailRows(song, channel, walked.KeyOffTails[channel]);
            CountFiredRowsFromNoteEnds(song, channel, walked.BeforeKeyOffFires[channel]);
        }

        WarnCutsHeard(cutsHeard, warn);
        DropNotesPastEnd(song);
        ChannelEchoSends.WriteToSong(song, echoSendMasks);
        RemoveSilencedInstruments(song, bound);
        MoveShiftedDrumsOffSmw(song);
        SharedNoteValues.MoveMajorityValuesOntoInstruments(song);
        WarnManyNotes(song, warn);
        return song;
    }

    // A song holding only the instruments and samples a parsed file declares, every instrument whose envelope can never open taken out again.
    private static Song BuildLibrary(
        MmlFile file, Func<string, byte[]?> readSample, Func<string, IReadOnlyList<string>?> readGroup, Action<string, int, int>? progress, CancellationToken cancel)
    {
        var song = NewSong(file);
        var bound = BindLibrary(song, WithRemoteBlocksAsChannels(file), readSample, readGroup, progress, cancel);
        RemoveSilencedInstruments(song, bound);
        return song;
    }

    // The file with each remote code block's instrument changes and sample loads standing as a channel of their own, so binding reaches what a block
    // selects without the channels having been rewritten.
    private static MmlFile WithRemoteBlocksAsChannels(MmlFile file)
    {
        return file with { Channels = [.. file.Channels, .. file.RemoteBlocks.Values.Select(BindingChannelOf)] };
    }

    // A remote code block's instrument changes and sample loads as a channel binding can read.
    private static MmlChannel BindingChannelOf(IReadOnlyList<MmlEvent> blockEvents)
    {
        return new MmlChannel(RemoteBlockChannelNumber, [.. blockEvents.Where(blockEvent => blockEvent is MmlInstrumentChange or MmlSampleLoad)], EndTick: 0);
    }

    // An empty song carrying the file's own settings.
    private static Song NewSong(MmlFile file)
    {
        return new Song
        {
            IsLooping = file.DoesLoop,
            HasTempoImmunity = file.HasTempoImmunity,
            SpcTags = file.SpcTags,
            SamplePath = DiskNameRules.Normalize(file.SamplePath),
            SampleGroup = SampleGroupOf(file),
        };
    }

    // The file with every construct the walk does not read rewritten into ordinary events, in the order each depends on the one before - where a channel's
    // arpeggio steps run remote code, at the steps the streams give before any remote code runs, refused where the remote code moves them.
    internal static MmlFile RewriteStreamsBeforeWalk(MmlFile file, Action<string>? warn)
    {
        file = MmlLoopPassLayout.LaidOut(file);
        file = MmlRestBends.LiftOffStreams(file);
        var restSkippingPatch = RestKeyOffPatch.SkippingPatch(file);
        if (restSkippingPatch is not null)
        {
            file = file with { Channels = MmlRemoteExpansion.RingThroughRestsUnderPatch(file, restSkippingPatch) };
        }

        MmlArpeggioExpansion.RefuseInRemoteCode(file);
        MmlArpeggioExpansion.RefuseBesideRemoteCode(file);
        RefuseHeldCutTies(file);
        bool doStepsRunRemoteCode = MmlArpeggioExpansion.HasKeyOnCodeBesideArpeggio(file);
        var keyOnsFound = doStepsRunRemoteCode ? StreamsBehindRemoteCode(file, null).KeyOnsByChannel : new Dictionary<int, ArpeggioKeyOns>();
        var (rewritten, keyOnsPlaced) = StreamsBehindRemoteCode(file with { Channels = MmlRemoteExpansion.ExpandChannels(file, keyOnsFound, restSkippingPatch is null, warn) }, warn);
        if (doStepsRunRemoteCode)
        {
            MmlArpeggioExpansion.RefuseStepsMoved(file, keyOnsFound, keyOnsPlaced);
        }

        return rewritten;
    }

    // The file with the passes behind the remote code's expansion run and its arpeggios expanded, and where the arpeggios key on.
    private static (MmlFile File, IReadOnlyDictionary<int, ArpeggioKeyOns> KeyOnsByChannel) StreamsBehindRemoteCode(MmlFile file, Action<string>? warn)
    {
        file = file with { Channels = SoundByLastBytes(file) };
        file = file with { Channels = SoundThroughLegato(file) };
        file = file with { Channels = MmlRestBends.PlaceOnNotes(file.Channels) };
        file = file with { Channels = ResolveFineTune(file.Channels) };
        var (channels, keyOnsByChannel) = MmlArpeggioExpansion.ExpandChannels(file, warn);
        return (file with { Channels = channels }, keyOnsByChannel);
    }

    // Walks every channel in turn, placing the notes and gathering everything else, and reports how many events have been read.
    private static WalkedCommands WalkChannels(
        Song song, MmlFile file, BoundLibrary bound, GlobalTransposes globalTransposes, Lazy<Func<int, int>> waitTimeAt, Action<string, int, int>? progress,
        CancellationToken cancel)
    {
        var walked = new WalkedCommands();
        int eventCount = file.Channels.Sum(channel => channel.Events.Count);
        int eventsRead = 0;
        progress?.Invoke(EventsReadStage, 0, eventCount);

        // Counts one event read, reporting the count and checking for cancellation once in a while.
        void CountEventRead()
        {
            if (++eventsRead % EventsPerProgressReport != 0)
            {
                return;
            }

            cancel.ThrowIfCancellationRequested();
            progress?.Invoke(EventsReadStage, eventsRead, eventCount);
        }

        foreach (var channel in file.Channels)
        {
            new ChannelWalk(song, file, channel, bound, globalTransposes, waitTimeAt, walked, CountEventRead).Run();
        }

        return walked;
    }

    // Reads the tempo and the song volume commands into the base values and the commands their regions are made of.
    private static void ReadSongWideRegionLanes(Song song, WalkedCommands walked, RegionLaneCommands regionCommands, Action<string>? warn)
    {
        ApplyFadedLane(
            SongWideInDriverOrder(walked.Tempos), walked.LoopTick, TempoLaneName, song.BaseTempo, (value, _) => song.BaseTempo = value, regionCommands.Tempos, warn);
        ApplyFadedLane(
            SongWideInDriverOrder(walked.MasterVolumes), walked.LoopTick, SongVolumeLaneName, song.BaseMasterVolume, (value, _) => song.BaseMasterVolume = value,
            regionCommands.MasterVolumes, warn);
    }

    // Reads one channel's own lanes: its volume and pan into region commands, and its vibrato, tremolo and legato onto the song.
    private static void ApplyChannelLanes(
        Song song, MmlFile file, int channel, WalkedCommands walked, RegionLaneCommands regionCommands, List<(int Channel, int Tick)> secondVibratoFades, Action<string>? warn)
    {
        ApplyFadedLane(
            walked.ChannelVolumes[channel], walked.LoopTick, $"channel #{channel} volume", song.BaseChannelVolume(channel),
            (value, _) => song.SetBaseChannelVolume(channel, value), regionCommands.ChannelVolumes[channel], warn);
        ApplyFadedLane(
            walked.Pans[channel], walked.LoopTick, $"channel #{channel} pan", song.BasePan(channel),
            (value, surround) =>
            {
                song.SetBasePan(channel, value);
                song.SetBaseSurround(channel, surround);
            },
            regionCommands.Pans[channel], warn);
        ApplyVibrato(song, channel, walked.Vibratos[channel], secondVibratoFades);
        ApplyTremolo(song, channel, walked.Tremolos[channel]);
        if (file.Channels.FirstOrDefault(written => written.Number == channel) is { } writtenChannel)
        {
            ApplyLegato(song, writtenChannel, walked.SilentNoteTicks[channel], walked.HandingNoteTicks[channel]);
            if (LegatoOverLoop.Of(file, writtenChannel) is { } overLoop)
            {
                ApplyLegatoOverLoop(song, channel, overLoop, walked.SilentNoteTicks[channel], walked.HandingNoteTicks[channel]);
            }
        }
    }

    // Puts the end and loop markers where the file says, refusing a loop point at or past the end.
    private static void PlaceMarkers(Song song, int? loopTick, int songEndTick)
    {
        if (loopTick is { } loop && loop >= songEndTick)
        {
            throw MmlImportException.LoopPointNotBeforeEnd(loop, songEndTick);
        }

        song.SetMarkers(songEndTick, loopTick ?? 0);
    }

    // Leaves out every note the ROM never plays, those past the song's end, cutting one that runs across the end to it.
    private static void DropNotesPastEnd(Song song)
    {
        for (int channel = 0; channel < Song.DriverChannelCount; channel++)
        {
            song.SetChannelNotes(channel, [.. song.NotesInsideSong(channel)]);
        }
    }

    // Turns the collected commands of the four region lanes into their regions, now that the roll's length is known.
    private static void ApplyRegionLanes(Song song, RegionLaneCommands regionCommands, Action<string>? warn)
    {
        ApplyRegions(regionCommands.Tempos, TempoLaneName, (tick, value, fades, fadeTo, _) => song.SetTempoChange(tick, value, fades, fadeTo), warn);
        ApplyRegions(
            regionCommands.MasterVolumes, SongVolumeLaneName, (tick, value, fades, fadeTo, _) => song.SetVolumeChange(tick, value, fades, fadeTo), warn);
        for (int channel = 0; channel < Song.DriverChannelCount; channel++)
        {
            int number = channel;
            ApplyRegions(
                regionCommands.ChannelVolumes[channel], $"channel #{number} volume",
                (tick, value, fades, fadeTo, _) => song.SetChannelVolumeChange(number, tick, value, fades, fadeTo), warn);
            ApplyRegions(
                regionCommands.Pans[channel], $"channel #{number} pan",
                (tick, value, fades, fadeTo, surround) => song.SetPanChange(number, tick, value, fades, fadeTo, surround), warn);
        }
    }

    // Takes out the instruments whose envelope can never open, with every note that plays one and any sample made for one that nothing else plays.
    private static void RemoveSilencedInstruments(Song song, BoundLibrary bound)
    {
        if (bound.SilencedInstruments.Count == 0)
        {
            return;
        }

        foreach (int instrumentId in bound.SilencedInstruments)
        {
            song.DeleteInstrument(instrumentId);
        }

        foreach (int sample in bound.SynthesizedSampleIds)
        {
            if (song.InstrumentCountUsingSample(sample) == 0)
            {
                song.DeleteSample(sample);
            }
        }
    }

    // One empty set of ticks for each channel.
    private static HashSet<int>[] TickSetPerChannel()
    {
        return [.. Enumerable.Range(0, Song.DriverChannelCount).Select(_ => new HashSet<int>())];
    }

    // One empty list for each channel.
    private static List<T>[] ListPerChannel<T>()
    {
        return [.. Enumerable.Range(0, Song.DriverChannelCount).Select(_ => new List<T>())];
    }

    // The commands of the four region lanes as the file wrote them, held until the roll's length is known.
    private sealed class RegionLaneCommands
    {
        public List<CollectedRegionCommand> Tempos { get; } = [];
        public List<CollectedRegionCommand> MasterVolumes { get; } = [];
        public List<CollectedRegionCommand>[] ChannelVolumes { get; } = ListPerChannel<CollectedRegionCommand>();
        public List<CollectedRegionCommand>[] Pans { get; } = ListPerChannel<CollectedRegionCommand>();
    }
}
