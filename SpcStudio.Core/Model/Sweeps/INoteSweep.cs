namespace SpcStudio.Model;

// What a chain of sweeps or bends a note plays needs of the thing on it: how long it waits after the one in front ends, and how long it lasts.
public interface INoteSweep
{
    public int DelayTicks { get; }
    public int LengthTicks { get; }
}
