using SpcStudio.Model;

namespace SpcStudio.Audio;

// Everything one audition keys on with: what the mixer sounds once for a press and again at every repeat of the note panel's loop, and what it sounds as from when it is let go of after a number of
// ticks, or none where it is keyed off there.
public sealed record AuditionNote(VoiceKeyOn KeyOn, bool IsEchoOn = false, VibratoState Vibrato = default, TremoloState Tremolo = default, AuditionLanes? Lanes = null,
                                  Func<int, AuditionNote?>? ReleasedAfter = null)
{
    // The audition of a note of a song as another builds it, sounding its tail when it is let go of where it has one, or null where the note cannot be played.
    public static AuditionNote? WithTailOnRelease(Song song, Note note, Func<Note, AuditionNote?> auditionOf)
    {
        var played = auditionOf(note);
        return played is not null && TailNotes.HasTail(note) ? played with { ReleasedAfter = ReleasedNote } : played;

        // The audition of the note let go of after a number of ticks.
        AuditionNote? ReleasedNote(int heldTicks)
        {
            var released = auditionOf(TailNotes.ReleasedAfter(song, note, heldTicks));
            return released is null ? null : released with { KeyOn = released.KeyOn with { Bends = TailNotes.BendsReleasedAfter(note, heldTicks) } };
        }
    }
}
