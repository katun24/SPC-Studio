using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace SpcStudio.Web;

// SMWCentral's public API, asked one request at a time as its rate limit allows: the music section's listing, a search of its songs, one file's details and a file's download, to a file or into memory.
public sealed class SmwcApi
{
    private const string ApiAddress = "https://www.smwcentral.net/ajax.php";
    private const string ListingPageQuery = "?a=getsectionlist&s=" + SmwcFile.MusicSection + "&n=";
    private const string SongTypeFilter = "&f%5Btype%5D%5B%5D=" + SmwcFile.SongType;
    private const string NameFilter = "&f%5Bname%5D=";
    private const string OrderQuery = "&o=";
    private const string DirectionQuery = "&d=";
    private const string NameOrder = "name";
    private const string DateOrder = "date";
    private const string DurationOrder = "duration";
    private const string AscendingOrder = "asc";
    private const string DescendingOrder = "desc";
    private const string FileDetailsQuery = "?a=getfile&v=2&id=";
    private const string RemainingHeader = "X-RateLimit-Remaining";
    private const string NoneRemaining = "0";
    private const int PauseWhenNoneRemainingMilliseconds = 1000;
    private const int RetryWithoutRetryAfterSeconds = 10;

    private static readonly JsonSerializerOptions ApiJson = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private readonly HttpClient _client;
    private bool _isNoneRemaining;

    // An API client asking over a connection of the caller's, which names what is asking.
    public SmwcApi(HttpClient client)
    {
        _client = client;
    }

    // One page of the music section's listing of accepted files, the newest first.
    public SmwcListingPage ListingPage(int page)
    {
        return Listing(ApiAddress + ListingPageQuery + page, CancellationToken.None);
    }

    // One page of the music section's songs whose names hold a text, in an order.
    public SmwcListingPage SongSearchPage(string nameText, SmwcSongOrder order, int page, CancellationToken cancel)
    {
        return Listing(ApiAddress + ListingPageQuery + page + SongTypeFilter + NameFilter + Uri.EscapeDataString(nameText) + OrderQueryOf(order), cancel);
    }

    // The song under a number, or null where SMWCentral has no file with that number or the file is not a song.
    public SmwcFile? SongDetails(int id, CancellationToken cancel)
    {
        return FileDetails(id, cancel) is { IsSong: true } song ? song : null;
    }

    // One file's details, or null where SMWCentral has no file with that number.
    public SmwcFile? FileDetails(int id, CancellationToken cancel)
    {
        try
        {
            using var response = Send(ApiAddress + FileDetailsQuery + id, cancel);
            return JsonSerializer.Deserialize<SmwcFile>(response.Content.ReadAsStream(cancel), ApiJson);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    // Downloads a file to a path, over whatever is there.
    public void Download(string url, string path, CancellationToken cancel)
    {
        using var response = Send(url, cancel);
        HttpDownload.WriteToFile(response, path, null, cancel);
    }

    // Downloads a file into memory.
    public byte[] DownloadBytes(string url, CancellationToken cancel)
    {
        using var response = Send(url, cancel);
        using var body = response.Content.ReadAsStream(cancel);
        using var bytes = new MemoryStream();
        body.CopyTo(bytes);
        return bytes.ToArray();
    }

    // The part of a listing's address that orders it.
    private static string OrderQueryOf(SmwcSongOrder order)
    {
        string field = order.Field switch
        {
            SmwcSortField.Name => NameOrder,
            SmwcSortField.Date => DateOrder,
            SmwcSortField.Duration => DurationOrder,
            _ => throw new ArgumentOutOfRangeException(nameof(order)),
        };
        string direction = order.Direction == ListSortDirection.Descending ? DescendingOrder : AscendingOrder;
        return OrderQuery + field + DirectionQuery + direction;
    }

    // One page of a listing asked for at a URL.
    private SmwcListingPage Listing(string url, CancellationToken cancel)
    {
        using var response = Send(url, cancel);
        return JsonSerializer.Deserialize<SmwcListingPage>(response.Content.ReadAsStream(cancel), ApiJson)
            ?? throw new InvalidDataException($"SMWCentral answered {url} with nothing.");
    }

    // Asks for a URL, first pausing where the last answer left no request to spare and asking again as long as one is refused for too many,
    // refusing any other failure.
    private HttpResponseMessage Send(string url, CancellationToken cancel)
    {
        while (true)
        {
            if (_isNoneRemaining)
            {
                Pause(TimeSpan.FromMilliseconds(PauseWhenNoneRemainingMilliseconds), cancel);
            }

            var response = _client.Send(new HttpRequestMessage(HttpMethod.Get, url), HttpCompletionOption.ResponseHeadersRead, cancel);
            _isNoneRemaining = response.Headers.TryGetValues(RemainingHeader, out var remaining) && remaining.FirstOrDefault() == NoneRemaining;

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(RetryWithoutRetryAfterSeconds);
                response.Dispose();
                Pause(wait, cancel);
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                var status = response.StatusCode;
                response.Dispose();
                throw new HttpRequestException($"SMWCentral answered {(int)status} {status} to {url}.", null, status);
            }

            return response;
        }
    }

    // Waits for a time, or until the wait is cancelled, which it throws.
    private static void Pause(TimeSpan wait, CancellationToken cancel)
    {
        cancel.WaitHandle.WaitOne(wait);
        cancel.ThrowIfCancellationRequested();
    }
}
