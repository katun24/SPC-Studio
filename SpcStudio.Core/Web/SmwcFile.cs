using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using SpcStudio.Import;

namespace SpcStudio.Web;

// One file on SMWCentral as its API writes it, with the fields of its own its author filled in, both as written and as the site shows them.
public sealed record SmwcFile(int Id, string Section, string Name, long Time, List<SmwcAuthor> Authors, string DownloadUrl, JsonElement RawFields, long? ModeratedAt = null,
    JsonElement Fields = default)
{
    public const string MusicSection = "smwmusic";
    public const string SongType = "song";
    public const int LargestInsertSize = SpcReader.AramSize - 1;
    private const string TypeField = "type";
    private const string InsertSizeField = "size";
    private const string DurationField = "duration";
    private const string SamplesField = "samples";

    public static readonly string[] ShownSampleAmounts = ["None", "Light", "Many"];

    // A duration as the site writes it: minutes of one or two digits, a colon and two digits of seconds.
    private static readonly Regex UsualDuration = new(@"^\d{1,2}:[0-5]\d$");

    // Whether the file is a song rather than a soundtrack, a sound effect or anything outside the music section.
    public bool IsSong
    {
        get
        {
            return Section == MusicSection && RawField(TypeField) == SongType;
        }
    }

    // How many bytes of the ROM the song takes, or null where its author wrote none or wrote no hex number that fits in the sound memory.
    public int? InsertSizeBytes
    {
        get
        {
            if (!int.TryParse(RawField(InsertSizeField)?.Trim(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int bytes) || bytes > LargestInsertSize)
            {
                return null;
            }

            return bytes;
        }
    }

    // How long the song lasts as m:ss or mm:ss, or null where its author wrote none or wrote it in another form.
    public string? Duration
    {
        get
        {
            string? duration = RawField(DurationField)?.Trim();
            return duration is not null && UsualDuration.IsMatch(duration) ? duration : null;
        }
    }

    // How many custom samples the song uses as the site shows it, or null where its author said nothing.
    public string? ShownSamples
    {
        get
        {
            return TextFieldOf(Fields, SamplesField);
        }
    }

    // One of the fields the author filled in, as written, or null where the file has no such field.
    public string? RawField(string name)
    {
        return TextFieldOf(RawFields, name);
    }

    // One text field of a set of fields, or null where the set has no such field.
    private static string? TextFieldOf(JsonElement fields, string name)
    {
        if (fields.ValueKind != JsonValueKind.Object || !fields.TryGetProperty(name, out var field) || field.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return field.GetString();
    }
}

// One author of a file.
public sealed record SmwcAuthor(string? Name);

// One page of SMWCentral's listing of the music section: the files on it, how many pages there are and how many files on all of them.
public sealed record SmwcListingPage(int LastPage, List<SmwcFile> Data, int Total);
