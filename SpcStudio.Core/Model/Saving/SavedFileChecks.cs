using System.Collections.Immutable;
using System.IO;

namespace SpcStudio.Model;

// The refusals both saved files make: a value outside its range, and the values and chains a note and an instrument both carry.
internal static class SavedFileChecks
{
    public const string TempoName = "tempo";
    public const string SongVolumeName = "song volume";
    public const string VolumeName = "volume";
    public const string PanName = "pan";
    public const string AmplifyName = "amplify";
    public const string VibratoName = "vibrato";
    public const string TremoloName = "tremolo";

    // Refuses a value outside a range, the message naming where it was found and what it is.
    public static void RequireInRange(string where, string what, int value, ValueRange range)
    {
        RequireInRange(where, what, value, range.Min, range.Max);
    }

    // Refuses a fractional value outside a range, the message naming where it was found and what it is.
    public static void RequireInRange(string where, string what, double value, double minimum, double maximum)
    {
        if (!(value >= minimum && value <= maximum))
        {
            throw new InvalidDataException($"{where} has {what} {value}, outside {minimum}..{maximum}.");
        }
    }

    // Refuses a q gate, a q velocity or an $EE fine tune out of range, and the one q AddmusicK will not take.
    public static void RequirePlayedValues(string where, int gate, int velocity, int fineTune)
    {
        RequireInRange(where, "gate", gate, SnesTiming.GateRange);
        RequireInRange(where, "velocity", velocity, SnesVolume.VelocityRange);
        if (Note.QuantizationOf(gate, velocity) < Note.MinQuantization)
        {
            throw new InvalidDataException($"{where} has a gate and a velocity of 0 together, which AddmusicK cannot write.");
        }

        RequireInRange(where, "fine tune", fineTune, SnesPitch.FineTuneRange);
    }

    // Refuses an amplify out of its range.
    public static void RequireAmplify(string where, int amplify)
    {
        RequireInRange(where, AmplifyName, amplify, SnesVolume.AmplifyRange);
    }

    // Refuses a pan out of the pan table's range.
    public static void RequirePan(string where, int pan)
    {
        RequireInRange(where, PanName, pan, SnesVolume.PanIndexRange);
    }

    // Refuses a packed surround pair that is not one of the four.
    public static void RequireSurround(string where, int packedSurround)
    {
        RequireInRange(where, "surround", packedSurround, SnesSurround.PackedRange);
    }

    // Refuses a channel volume out of its range.
    public static void RequireVolume(string where, int volume)
    {
        RequireInRange(where, VolumeName, volume, SnesVolume.ChannelVolumeRange);
    }

    // Refuses volume rows setting or ramping to a volume out of range.
    public static void RequireVolumeChain(string where, ImmutableArray<NoteVolumeRegion> chain)
    {
        foreach (var row in chain)
        {
            RequireVolume(where, NoteVolume.Lane.ValueOf(row.State));
            RequireVolume(where, NoteVolume.Lane.EndValueOf(row));
        }
    }

    // Refuses pan rows setting or ramping to a pan out of range.
    public static void RequirePanChain(string where, ImmutableArray<NotePanRegion> chain)
    {
        foreach (var row in chain)
        {
            RequirePan(where, NotePan.Lane.ValueOf(row.State));
            RequirePan(where, NotePan.Lane.EndValueOf(row));
        }
    }

    // Refuses vibrato rows holding a value out of range or breaking either of the driver's two fade rules.
    public static void RequireVibratoRows(string where, ImmutableArray<VibratoRow> rows)
    {
        for (int rowIndex = 0; rowIndex < rows.Length; rowIndex++)
        {
            var row = rows[rowIndex];
            RequireSweepRate(where, VibratoName, row.Rate);
            RequireInRange(where, "a vibrato extent of", row.Extent, SnesVibrato.Range(VibratoSetting.Extent));
            RequireInRange(where, "a vibrato fade of", row.FadeTicks, SnesVibrato.Range(VibratoSetting.Fade));
            if (row.FadeTicks > row.Extent)
            {
                throw new InvalidDataException($"{where} has a vibrato fade of {row.FadeTicks} ticks over an extent of {row.Extent}.");
            }

            if (row.IsFading && SnesVibrato.IsFadeTaken(rows, rowIndex))
            {
                throw new InvalidDataException($"{where} has two vibrato fades on one note.");
            }
        }
    }

    // Refuses tremolo rows holding a value out of range.
    public static void RequireTremoloRows(string where, ImmutableArray<TremoloRow> rows)
    {
        foreach (var row in rows)
        {
            RequireSweepRate(where, TremoloName, row.Rate);
            RequireInRange(where, "a tremolo amount of", row.Amount, SnesTremolo.Range(TremoloSetting.Amount));
        }
    }

    // Refuses a vibrato or a tremolo rate out of its range.
    private static void RequireSweepRate(string where, string sweepName, int rate)
    {
        RequireInRange(where, $"a {sweepName} rate of", rate, SnesSweep.RateRange);
    }
}
