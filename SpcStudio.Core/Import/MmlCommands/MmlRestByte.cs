namespace SpcStudio.Import;

// One byte of a channel's rests, a rest or a tie with no note in front of it: the tick it starts at, and the q its cuts are timed by.
public readonly record struct MmlRestByte(int Tick, int Quantization);
