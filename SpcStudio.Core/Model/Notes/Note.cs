using System.Collections.Immutable;

namespace SpcStudio.Model;

// One note on one channel: where it starts and how long it lasts in ticks, its pitch as semitones above C4, the instrument it plays, the two halves of the q it plays under, and everything else a note
// carries of its own - its sweeps, bends, volume and pan chains, envelope and amplify rows, echo send and flags.
public readonly record struct Note(
    int StartTick,
    int LengthTicks,
    int Semitone,
    int InstrumentId,
    int Gate = SnesTiming.DefaultGate,
    int Velocity = SnesVolume.DefaultVelocity,
    int FineTune = SnesPitch.MinFineTune,
    bool IsLegato = false,
    bool IsHeld = false) : ILaneUnit<Note>
{
    public const int MinQuantization = 0x01;
    private const int QuantizationGateShift = 4;
    private const int QuantizationVelocityMask = 0x0F;

    private readonly ImmutableArray<BendRow> _bendRows = ImmutableArray<BendRow>.Empty;
    private readonly ImmutableArray<VibratoRow> _vibratoRows = ImmutableArray<VibratoRow>.Empty;
    private readonly ImmutableArray<TremoloRow> _tremoloRows = ImmutableArray<TremoloRow>.Empty;
    private readonly ImmutableArray<NotePanRegion> _pans = ImmutableArray<NotePanRegion>.Empty;
    private readonly ImmutableArray<NoteVolumeRegion> _volumes = ImmutableArray<NoteVolumeRegion>.Empty;
    private readonly ImmutableArray<EnvelopeRow> _envelopes = ImmutableArray<EnvelopeRow>.Empty;
    private readonly ImmutableArray<AmplifyRow> _amplifies = ImmutableArray<AmplifyRow>.Empty;

    // The note's pitch bend rows in order, the first taking over at the note's start, and never a default array.
    public ImmutableArray<BendRow> BendRows
    {
        get
        {
            return _bendRows.IsDefault ? ImmutableArray<BendRow>.Empty : _bendRows;
        }

        init
        {
            _bendRows = value.IsDefault ? ImmutableArray<BendRow>.Empty : value;
        }
    }

    // The note's vibrato rows in order, the first taking over at the note's start, and never a default array.
    public ImmutableArray<VibratoRow> VibratoRows
    {
        get
        {
            return _vibratoRows.IsDefault ? ImmutableArray<VibratoRow>.Empty : _vibratoRows;
        }

        init
        {
            _vibratoRows = value.IsDefault ? ImmutableArray<VibratoRow>.Empty : value;
        }
    }

    // The note's tremolo rows in order, the vibrato's shape one command over, and never a default array.
    public ImmutableArray<TremoloRow> TremoloRows
    {
        get
        {
            return _tremoloRows.IsDefault ? ImmutableArray<TremoloRow>.Empty : _tremoloRows;
        }

        init
        {
            _tremoloRows = value.IsDefault ? ImmutableArray<TremoloRow>.Empty : value;
        }
    }

    // The $DD chain the note's pitch bend rows play in the order the driver consumes it, each bend's delay counted from where the one before it ended, never holding a bend that moves no pitch.
    public ImmutableArray<PitchBend> Bends
    {
        get
        {
            return BendChains.PlayedOn(BendRows, Semitone, LengthTicks);
        }
    }

    // The p stretches the note's vibrato rows play in order, each delay counted from where the one before it ended.
    public ImmutableArray<NoteVibrato> Vibratos
    {
        get
        {
            return StretchRows.PlayedOn<VibratoRow, NoteVibrato>(VibratoRows, LengthTicks);
        }
    }

    // The $E5 stretches the note's tremolo rows play in order, each delay counted from where the one before it ended.
    public ImmutableArray<NoteTremolo> Tremolos
    {
        get
        {
            return StretchRows.PlayedOn<TremoloRow, NoteTremolo>(TremoloRows, LengthTicks);
        }
    }

    // The note's own pan chain, MML y, read only while the note stands on its own rung, and never a default array.
    public ImmutableArray<NotePanRegion> Pans
    {
        get
        {
            return _pans.IsDefault ? ImmutableArray<NotePanRegion>.Empty : _pans;
        }

        init
        {
            _pans = value.IsDefault ? ImmutableArray<NotePanRegion>.Empty : value;
        }
    }

    public LaneSource PanSource { get; init; }

    // The note's own channel volume chain, MML v, read only while the note stands on its own rung, and never a default array.
    public ImmutableArray<NoteVolumeRegion> Volumes
    {
        get
        {
            return _volumes.IsDefault ? ImmutableArray<NoteVolumeRegion>.Empty : _volumes;
        }

        init
        {
            _volumes = value.IsDefault ? ImmutableArray<NoteVolumeRegion>.Empty : value;
        }
    }

    public LaneSource VolumeSource { get; init; }

    // The note's envelope rows in order, the first the envelope it keys on under, and never a default array.
    public ImmutableArray<EnvelopeRow> Envelopes
    {
        get
        {
            return _envelopes.IsDefault ? ImmutableArray<EnvelopeRow>.Empty : _envelopes;
        }

        init
        {
            _envelopes = value.IsDefault ? ImmutableArray<EnvelopeRow>.Empty : value;
        }
    }

    // The note's $FA $03 amplify rows in order, the first the amplify it keys on under, and never a default array.
    public ImmutableArray<AmplifyRow> Amplifies
    {
        get
        {
            return _amplifies.IsDefault ? ImmutableArray<AmplifyRow>.Empty : _amplifies;
        }

        init
        {
            _amplifies = value.IsDefault ? ImmutableArray<AmplifyRow>.Empty : value;
        }
    }

    // The envelope that takes over at the note's key-off, the note sounding on under it, or null where it has no tail.
    public EnvelopeState? EnvelopeTailRow { get; init; }

    public bool IsEchoOn { get; init; }
    public LaneSource EchoSource { get; init; }
    public NoteSource GateSource { get; init; }
    public NoteSource VelocitySource { get; init; }
    public NoteSource FineTuneSource { get; init; }
    public NoteSource VibratoSource { get; init; }
    public NoteSource TremoloSource { get; init; }
    public NoteSource BendSource { get; init; }
    public NoteSource EnvelopeSource { get; init; }
    public NoteSource AmplifySource { get; init; }
    public NoteSource LegatoSource { get; init; }
    public NoteSource HoldSource { get; init; }

    // Ticks from the note's start to the end of its last bend's ramp, where a bend added to the chain would begin counting its own delay from.
    public int BendChainTicks
    {
        get
        {
            return Bends.Sum(bend => NoteSweep.SpanTicks(bend));
        }
    }

    // Whether the note bends its pitch at all.
    public bool HasBend
    {
        get
        {
            return !Bends.IsEmpty;
        }
    }

    // Whether any of the note's vibrato stretches sweeps its pitch.
    public bool HasVibrato
    {
        get
        {
            return !Vibratos.IsEmpty;
        }
    }

    // Whether any of the note's tremolo stretches ducks its volume.
    public bool HasTremolo
    {
        get
        {
            return !Tremolos.IsEmpty;
        }
    }

    // The byte an MML q would write for this note.
    public int Quantization
    {
        get
        {
            return QuantizationOf(Gate, Velocity);
        }
    }

    // The q byte a gate and a velocity are written as together.
    public static int QuantizationOf(int gate, int velocity)
    {
        return gate << QuantizationGateShift | velocity;
    }

    // The gate half of a q byte.
    public static int GateOfQuantization(int quantization)
    {
        return quantization >> QuantizationGateShift;
    }

    // The velocity half of a q byte.
    public static int VelocityOfQuantization(int quantization)
    {
        return quantization & QuantizationVelocityMask;
    }

    // The gate and the velocity once one half of the q has been set to a value, the other moved off 0 where both would be 0.
    public static (int Gate, int Velocity) QuantizationWithHalfSet(NoteDefault setHalf, int value, int gate, int velocity)
    {
        if (setHalf == NoteDefault.Gate)
        {
            return QuantizationKeeping(setHalf, value, velocity);
        }

        return QuantizationKeeping(setHalf, gate, value);
    }

    // The gate and the velocity with one half kept as it is and the other moved off 0 where both would be 0.
    public static (int Gate, int Velocity) QuantizationKeeping(NoteDefault keptHalf, int gate, int velocity)
    {
        if (keptHalf == NoteDefault.Gate)
        {
            return (gate, UneditedQuantizationHalf(gate, velocity));
        }

        return (UneditedQuantizationHalf(velocity, gate), velocity);
    }

    // This note holding the pitch bend rows that play a chain of bends on it.
    public Note WithBends(ImmutableArray<PitchBend> bends)
    {
        return this with { BendRows = StretchRows.RowsOn<BendRow, PitchBend>(bends, LengthTicks) };
    }

    // This note holding the vibrato rows that play a chain of stretches on it, their values held to their ranges.
    public Note WithVibratos(IEnumerable<NoteVibrato> vibratos)
    {
        return this with { VibratoRows = SnesVibrato.Sanitized(StretchRows.RowsOn<VibratoRow, NoteVibrato>(vibratos, LengthTicks)) };
    }

    // This note holding the tremolo rows that play a chain of stretches on it, their values held to their ranges.
    public Note WithTremolos(IEnumerable<NoteTremolo> tremolos)
    {
        return this with { TremoloRows = SnesTremolo.Sanitized(StretchRows.RowsOn<TremoloRow, NoteTremolo>(tremolos, LengthTicks)) };
    }

    // This note cut down to a new start and length as a split leaves it, its sweeps, its volume and pan chains and its envelope rows rebased onto what
    // survives, so what is heard stays where it was in the song, its bends as they were from its start, the last to start inside it keeping its slope, and its
    // tail row only where its end stays or moves later.
    public Note CutToSpan(int startTick, int lengthTicks)
    {
        int startMoveTicks = startTick - StartTick;
        int oldLengthTicks = LengthTicks;
        return this with
        {
            StartTick = startTick,
            LengthTicks = lengthTicks,
            Pans = AutoRows.CutToSpan(Pans, startMoveTicks, oldLengthTicks, lengthTicks, rows => NotePan.Lane.MoveHead(rows, startMoveTicks, oldLengthTicks)),
            Volumes = AutoRows.CutToSpan(Volumes, startMoveTicks, oldLengthTicks, lengthTicks, rows => NoteVolume.Lane.MoveHead(rows, startMoveTicks, oldLengthTicks)),
            Envelopes = AutoRows.CutToSpan(Envelopes, startMoveTicks, oldLengthTicks, lengthTicks, rows => OffsetRows.MoveHeadOfFlatRows(rows, startMoveTicks)),
            Amplifies = AutoRows.CutToSpan(Amplifies, startMoveTicks, oldLengthTicks, lengthTicks, rows => OffsetRows.MoveHeadOfFlatRows(rows, startMoveTicks)),
            VibratoRows = AutoRows.CutToSpan(VibratoRows, startMoveTicks, oldLengthTicks, lengthTicks, rows => OffsetRows.MoveHeadOfFlatRows(rows, startMoveTicks)),
            TremoloRows = AutoRows.CutToSpan(TremoloRows, startMoveTicks, oldLengthTicks, lengthTicks, rows => OffsetRows.MoveHeadOfFlatRows(rows, startMoveTicks)),
            BendRows = BendChains.CutToLength(this, lengthTicks),
            EnvelopeTailRow = startTick + lengthTicks < this.EndTick() ? null : EnvelopeTailRow,
        };
    }

    // This note stopped at an earlier end by the song's own, its bends and its sweeps playing up to there as they do on the whole note.
    public Note StoppedAfter(int lengthTicks)
    {
        var cutNote = CutToSpan(StartTick, lengthTicks);
        return this with { LengthTicks = lengthTicks, BendRows = cutNote.BendRows, VibratoRows = cutNote.VibratoRows, TremoloRows = cutNote.TremoloRows };
    }

    // The note over a different stretch, as an edit leaves it: everything it carries kept where it stands from its start, the auto row of each of its sections taking what the new length leaves it.
    public Note WithSpan(int startTick, int lengthTicks)
    {
        return this with { StartTick = startTick, LengthTicks = lengthTicks };
    }

    // The note holding every one of its sections' rows as its length plays them.
    public Note WithRowsAsPlayed()
    {
        var note = this with
        {
            Pans = AutoRows.PlayedOn(Pans, LengthTicks),
            Volumes = AutoRows.PlayedOn(Volumes, LengthTicks),
            Envelopes = AutoRows.PlayedOn(Envelopes, LengthTicks),
            Amplifies = AutoRows.PlayedOn(Amplifies, LengthTicks),
        };
        return note.WithBends(Bends).WithVibratos(Vibratos).WithTremolos(Tremolos);
    }

    // Whether two notes hold the same values, their chains compared element by element.
    public bool Equals(Note other)
    {
        return StartTick == other.StartTick
            && LengthTicks == other.LengthTicks
            && Semitone == other.Semitone
            && InstrumentId == other.InstrumentId
            && Gate == other.Gate
            && Velocity == other.Velocity
            && FineTune == other.FineTune
            && IsLegato == other.IsLegato
            && IsHeld == other.IsHeld
            && PanSource == other.PanSource
            && VolumeSource == other.VolumeSource
            && AmplifySource == other.AmplifySource
            && IsEchoOn == other.IsEchoOn
            && EchoSource == other.EchoSource
            && GateSource == other.GateSource
            && VelocitySource == other.VelocitySource
            && FineTuneSource == other.FineTuneSource
            && VibratoSource == other.VibratoSource
            && TremoloSource == other.TremoloSource
            && BendSource == other.BendSource
            && EnvelopeSource == other.EnvelopeSource
            && LegatoSource == other.LegatoSource
            && HoldSource == other.HoldSource
            && BendRows.SequenceEqual(other.BendRows)
            && VibratoRows.SequenceEqual(other.VibratoRows)
            && TremoloRows.SequenceEqual(other.TremoloRows)
            && Pans.SequenceEqual(other.Pans)
            && Volumes.SequenceEqual(other.Volumes)
            && Envelopes.SequenceEqual(other.Envelopes)
            && Amplifies.SequenceEqual(other.Amplifies)
            && EnvelopeTailRow == other.EnvelopeTailRow;
    }

    // A hash over the same values the equality compares, the chains element by element.
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(StartTick);
        hash.Add(LengthTicks);
        hash.Add(Semitone);
        hash.Add(InstrumentId);
        hash.Add(Gate);
        hash.Add(Velocity);
        hash.Add(FineTune);
        hash.Add(IsLegato);
        hash.Add(IsHeld);
        hash.Add(PanSource);
        hash.Add(VolumeSource);
        hash.Add(AmplifySource);
        hash.Add(IsEchoOn);
        hash.Add(EchoSource);
        hash.Add(GateSource);
        hash.Add(VelocitySource);
        hash.Add(FineTuneSource);
        hash.Add(VibratoSource);
        hash.Add(TremoloSource);
        hash.Add(BendSource);
        hash.Add(EnvelopeSource);
        hash.Add(LegatoSource);
        hash.Add(HoldSource);
        hash.Add(EnvelopeTailRow);
        foreach (var bendRow in BendRows)
        {
            hash.Add(bendRow);
        }

        foreach (var vibratoRow in VibratoRows)
        {
            hash.Add(vibratoRow);
        }

        foreach (var tremoloRow in TremoloRows)
        {
            hash.Add(tremoloRow);
        }

        foreach (var pan in Pans)
        {
            hash.Add(pan);
        }

        foreach (var volume in Volumes)
        {
            hash.Add(volume);
        }

        foreach (var envelope in Envelopes)
        {
            hash.Add(envelope);
        }

        foreach (var amplify in Amplifies)
        {
            hash.Add(amplify);
        }

        return hash.ToHashCode();
    }

    // The half of a q that was not edited, once it has made room for the half that was: itself, or 1 where both would otherwise be 0.
    private static int UneditedQuantizationHalf(int editedHalf, int uneditedHalf)
    {
        return editedHalf == 0 && uneditedHalf == 0 ? 1 : uneditedHalf;
    }
}
