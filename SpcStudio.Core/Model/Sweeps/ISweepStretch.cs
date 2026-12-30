namespace SpcStudio.Model;

// What a sweep map needs of one stretch of a note's sweep: where it sits, and the state it puts in the driver's bytes.
public interface ISweepStretch<TState> : INoteSweep where TState : struct, ISweepState<TState>
{
    // The whole state this puts in the driver's bytes while it runs, with a delay byte of zero.
    public TState State { get; }
}
