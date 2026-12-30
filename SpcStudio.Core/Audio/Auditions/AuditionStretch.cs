using SpcStudio.Model;

namespace SpcStudio.Audio;

// The notes the note panel plays as they sound with their tails, the song they are read out of, and how many ticks after its start the last one's tail takes over where the stretch is played once.
public sealed record AuditionStretch(Song Song, IReadOnlyList<Note> Notes, int? LastTailTick);
