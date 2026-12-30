using SpcStudio.Audio;

namespace SpcStudio.Controls;

// The points the Sample Editor's and the Audio Editor's Copy and Cut last took, which either window's Paste and Paste Mixed put in.
public static class WaveformClipboard
{
    public static CopiedPoints? Copied { get; set; }

    // Whether any points have been copied to paste.
    public static bool HasPoints
    {
        get
        {
            return Copied is { PointCount: > 0 };
        }
    }
}
