namespace SpcStudio;

// What the Options menu sets for every transcription of an .spc.
public static class SpcTranscriptionOptions
{
    public const bool DefaultDoesRegroupDynamicVoices = true;

    // Whether the notes of a song whose driver picks its voices as it plays are regrouped by sample.
    public static bool DoesRegroupDynamicVoices { get; set; } = DefaultDoesRegroupDynamicVoices;
}
