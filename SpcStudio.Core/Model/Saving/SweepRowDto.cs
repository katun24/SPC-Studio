namespace SpcStudio.Model;

// What a vibrato and a tremolo row both hold in a saved file: the tick it takes over at, whether it is off, and how fast it moves.
internal abstract class SweepRowDto
{
    public int Offset { get; set; }
    public bool IsOff { get; set; }
    public int Rate { get; set; }
}
