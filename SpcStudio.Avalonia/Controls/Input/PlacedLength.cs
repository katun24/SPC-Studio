using SpcStudio.Model;

namespace SpcStudio.Controls;

// The one default length the roll and every lane of units share: what a fresh note or unit is placed at, set by whichever of them last sized or picked one.
public static class PlacedLength
{
    public static int Ticks { get; set; } = NoteLength.Default.Ticks;
}
