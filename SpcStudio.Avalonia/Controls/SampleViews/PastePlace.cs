using SpcStudio.Audio;

namespace SpcStudio.Controls;

// Where a paste goes in a waveform: the channels it goes onto, the first point it goes in at and how many points it replaces there.
public readonly record struct PastePlace(ChannelRange Channels, int FirstPoint, int ReplacedPointCount);
