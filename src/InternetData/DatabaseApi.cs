using System.Security.Cryptography;

namespace InternetData;

/// <summary>
/// The database catalog and its downloads, reached through
/// <see cref="InternetDataClient.Database"/>.
/// </summary>
/// <remarks>
/// Access is granted by contract rather than self-serve, though every organization holds the Open
/// databases from the start, so every method here answers
/// <see cref="ErrorKind.Unauthorized"/> for a key without the <c>db.download</c> scope. Named
/// <c>DatabaseApi</c> rather than <c>Database</c> because that is already the shape of one database
/// family, and it is what the other InternetData SDKs call this type.
/// </remarks>
public sealed class DatabaseApi
{
    // One chunk of a transfer, and therefore the ceiling on what a download of any size costs in
    // memory.
    private const int ChunkBytes = 64 * 1024;

    // The most DownloadBytesAsync reserves from a declared length before the bytes arrive.
    private const int FirstReservation = 64 << 20;

    // On the 302, the SHA-256 of the exact file the link names.
    private const string DigestHeader = "X-InternetData-SHA256";

    private readonly WireClient wire;
    private readonly HttpClient transfer;
    private readonly int retries;
    private readonly TimeSpan? timeout;

    internal DatabaseApi(WireClient wire, HttpClient transfer, int retries, TimeSpan? timeout)
    {
        this.wire = wire;
        this.transfer = transfer;
        this.retries = retries;
        this.timeout = timeout;
    }

    /// <summary>
    /// The published catalog, with your organization's license beside each entry.
    /// </summary>
    /// <remarks>
    /// <para><see cref="Database.Standing"/> says whether a database is yours today
    /// (<c>licensed</c>), was (<c>expired</c>), or has never been bought (<c>unlicensed</c>). A
    /// license covers a FAMILY while a download names one of its versions, so the IDs
    /// <see cref="DownloadAsync(string, DatabaseFormat, string, CancellationToken)"/> and
    /// <see cref="ChecksumsAsync"/> take come from
    /// <see cref="Database.Versions"/>.</para>
    /// <para>This is the server's answer for this key, so a listing held from one key is not an
    /// answer for another.</para>
    /// </remarks>
    public Task<IReadOnlyList<Database>> ListAsync(CancellationToken cancellationToken = default)
        => Wire.ExecuteAsync(
            retries,
            timeout,
            async ct => Wire.Member((await wire.ListDatabasesAsync(ct).ConfigureAwait(false)).Databases, "databases"),
            cancellationToken);

    /// <summary>
    /// What is inside one database: schema, sample rows, row count and sizes per format.
    /// </summary>
    /// <remarks>
    /// Carries <see cref="DatabaseMetadata.Updated"/> and <see cref="DatabaseMetadata.Entries"/>,
    /// so it answers whether today's build is worth fetching without downloading anything, and
    /// <see cref="DatabaseMetadata.Size"/>, which is how a caller budgets a transfer before
    /// starting one.
    /// </remarks>
    public Task<DatabaseMetadata> MetadataAsync(string id, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        return Wire.ExecuteAsync(
            retries,
            timeout,
            async ct =>
            {
                var metadata = await wire.DatabaseMetadataV2Async(id, ct).ConfigureAwait(false);
                Wire.Member(metadata.Id, "id");
                return metadata;
            },
            cancellationToken);
    }

    /// <summary>
    /// The digests of one published file, always the build your license gets now.
    /// </summary>
    /// <remarks>
    /// <para>A download this library makes is checked by itself, so it needs no call here. A new
    /// build can go live between the two calls.</para>
    /// <para>The whole set is returned rather than one digest: which ones a database publishes is
    /// the API's choice, not this library's.</para>
    /// </remarks>
    public Task<DatabaseChecksums> ChecksumsAsync(
        string id, DatabaseFormat format, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        CheckFormat(format);
        return Wire.ExecuteAsync(
            retries,
            timeout,
            async ct => Wire.Member(
                (await wire.DatabaseChecksumV2Async(id, format, ct).ConfigureAwait(false)).Checksums, "checksums"),
            cancellationToken);
    }

    /// <summary>Your organization's recent download attempts, newest first.</summary>
    /// <remarks>
    /// Refusals are listed too, which is what answers "it stopped working" when nothing succeeded.
    /// </remarks>
    public Task<IReadOnlyList<Download>> DownloadsAsync(
        int? limit = null, CancellationToken cancellationToken = default)
        => Wire.ExecuteAsync(
            retries,
            timeout,
            async ct => Wire.Member((await wire.ListDownloadsAsync(limit, ct).ConfigureAwait(false)).Downloads, "downloads"),
            cancellationToken);

    /// <summary>
    /// The time-limited URL for one database file.
    /// </summary>
    /// <remarks>
    /// The API answers <c>302</c> to object storage. The URL is returned rather than the bytes so
    /// the caller decides how to transfer a file that routinely runs to gigabytes; it carries its
    /// own authorization, so it can be handed to a downloader that never sees your key. The link
    /// only has to be valid when a transfer starts, so one already running isn't cut off when it lapses.
    /// The file you fetch from it is yours to check: this library checks only what it transfers.
    /// </remarks>
    public Task<string> DownloadUrlAsync(
        string id, DatabaseFormat format, CancellationToken cancellationToken = default)
        => DownloadUrlAsync(id, format, null, cancellationToken);

    /// <summary>
    /// The time-limited URL for one build of a database file.
    /// </summary>
    /// <remarks>
    /// <paramref name="build"/> names the build as a <c>database.updated</c> webhook gives it
    /// (<c>20261105.0t53s5</c>), so the file is the one whose <c>sha256</c> the webhook carries.
    /// Null or empty is the build that is live. A build is kept 7 days; past that the call throws
    /// <see cref="ErrorKind.BadRequest"/> with the message <c>BUILD_GONE</c>.
    /// </remarks>
    public Task<string> DownloadUrlAsync(
        string id, DatabaseFormat format, string? build, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        CheckFormat(format);
        return UrlOf(LinkAsync(id, format, build, toTransfer: false, cancellationToken));

        static async Task<string> UrlOf(Task<(string Url, string Digest)> link)
            => (await link.ConfigureAwait(false)).Url;
    }

    // The link off the 302, and with it the file's digest, which only a call that transfers the
    // file needs: without one it is an answer that call cannot read.
    private Task<(string Url, string Digest)> LinkAsync(
        string id, DatabaseFormat format, string? build, bool toTransfer, CancellationToken cancellationToken)
    {
        var named = string.IsNullOrEmpty(build) ? null : build;
        return Wire.ExecuteAsync<(string Url, string Digest)>(retries, timeout, async ct =>
        {
            try
            {
                await wire.DownloadDatabaseV2Async(id, format, named, ct).ConfigureAwait(false);
            }
            catch (WireException e) when (e.StatusCode == 302)
            {
                // The generated method treats any non-2xx as a failure, so the SUCCESS case for
                // this endpoint arrives as an exception carrying the Location header.
                var location = HeaderOf(e, "Location");
                if (string.IsNullOrWhiteSpace(location))
                {
                    // A redirect carrying no link is an answer the client cannot read, so it is
                    // retried as one; an empty Location went back as the link through 4.5.0.
                    throw new ClassifiedException(new InternetDataException(
                        ErrorKind.ServerError, "the API redirected without a Location header", 302, null, e));
                }
                if (!IsWholeLink(location))
                {
                    // No cause and no link in the message, since a link is signed.
                    throw new ClassifiedException(new InternetDataException(
                        ErrorKind.ServerError, "the API answered with a download link that cannot be fetched", 302));
                }
                var digest = HeaderOf(e, DigestHeader) ?? string.Empty;
                if (toTransfer && !(digest.Length == 64 && digest.All(char.IsAsciiHexDigitLower)))
                {
                    // No cause, since the redirect it would carry holds the signed link.
                    throw new ClassifiedException(new InternetDataException(
                        ErrorKind.ServerError,
                        "the API sent no SHA-256 for the file, so it was not downloaded", 302));
                }
                return (location, digest);
            }
            // ProcessResponse refuses a 2xx from the link; anything else reaching here is no link
            // either.
            throw new ClassifiedException(new InternetDataException(
                ErrorKind.ServerError, "expected a redirect to object storage", null, null, null));
        }, cancellationToken);
    }

    /// <summary>
    /// Download one database file to <paramref name="path"/>, and answer how many bytes arrived.
    /// </summary>
    /// <remarks>
    /// <para>The bytes are checked against the SHA-256 the API sends with the link. They land in a
    /// <c>.part</c> file of this call's own beside <paramref name="path"/>, which is renamed over it
    /// only once they match, so a failed download leaves the file already there as it was and no
    /// partial one. Nothing beyond a single chunk is ever held in memory, whatever the database
    /// weighs. A process killed part way cannot clean up, so its
    /// <c>&lt;path&gt;.&lt;12 characters&gt;.part</c> file stays until you remove it.</para>
    /// <para>A link that cannot be fetched, a transfer cut off part way and a file that does not
    /// match throw an <see cref="InternetDataException"/>, the last two of kind
    /// <see cref="ErrorKind.Network"/>, and none names the link, which is signed. A transfer is not
    /// retried. An answer with no SHA-256 for the file is a <see cref="ErrorKind.ServerError"/>, and
    /// nothing is downloaded. A local failure, such as a full disk, stays an
    /// <see cref="IOException"/>.</para>
    /// </remarks>
    public Task<long> DownloadAsync(
        string id, DatabaseFormat format, string path, CancellationToken cancellationToken = default)
        => DownloadAsync(id, format, path, null, cancellationToken);

    /// <summary>
    /// Download one build of a database file to <paramref name="path"/>, as
    /// <see cref="DownloadUrlAsync(string, DatabaseFormat, string?, CancellationToken)"/> names it.
    /// </summary>
    public async Task<long> DownloadAsync(
        string id, DatabaseFormat format, string path, string? build,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(path);

        var (response, digest) = await FetchAsync(id, format, build, cancellationToken).ConfigureAwait(false);
        using var _ = response;
        // A name of this call's own, so two downloads to one path never write one file, and
        // CreateNew so neither can open the other's.
        var partial = $"{path}.{Guid.NewGuid().ToString("n")[..12]}.part";
        var created = false;
        try
        {
            long written;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var file = new FileStream(
                partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, ChunkBytes, useAsync: true);
            created = true;
            await using (file.ConfigureAwait(false))
            {
                var body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                await using var stream = body.ConfigureAwait(false);
                written = await CopyAsync(body, file, hash, cancellationToken).ConfigureAwait(false);
            }
            CheckDigest(hash.GetHashAndReset(), digest);
            File.Move(partial, path, overwrite: true);
            return written;
        }
        catch when (created)
        {
            // The stream is closed by the time this runs, so the half-written file can go. Best
            // effort: the failure a caller needs to see is the one that got us here.
            try
            {
                File.Delete(partial);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
            throw;
        }
    }

    /// <summary>Download one database file and hand back its bytes.</summary>
    /// <remarks>
    /// The bytes are checked against the SHA-256 the API sends with the link, as
    /// <see cref="DownloadAsync(string, DatabaseFormat, string, CancellationToken)"/> checks them.
    /// <b>This holds the entire file in memory</b>, and the catalog spans seven orders of
    /// magnitude: <c>bogon_asn_v1</c> is 264 bytes while the largest published database is several
    /// gigabytes, past which a single array is not even allocatable. Reach for this at the small
    /// end, where the bytes go straight into a parser; use
    /// <see cref="DownloadAsync(string, DatabaseFormat, string, CancellationToken)"/> for anything you
    /// have not checked against <see cref="MetadataAsync"/>.
    /// </remarks>
    public Task<byte[]> DownloadBytesAsync(
        string id, DatabaseFormat format, CancellationToken cancellationToken = default)
        => DownloadBytesAsync(id, format, null, cancellationToken);

    /// <summary>
    /// Download one build of a database file and hand back its bytes, as
    /// <see cref="DownloadUrlAsync(string, DatabaseFormat, string?, CancellationToken)"/> names it.
    /// </summary>
    public async Task<byte[]> DownloadBytesAsync(
        string id, DatabaseFormat format, string? build, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);

        var (response, digest) = await FetchAsync(id, format, build, cancellationToken).ConfigureAwait(false);
        using var _ = response;
        var bytes = await ReadAllAsync(response, cancellationToken).ConfigureAwait(false);
        CheckDigest(SHA256.HashData(bytes), digest);
        return bytes;
    }

    private static async Task<byte[]> ReadAllAsync(
        HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var _ = body.ConfigureAwait(false);

        var declared = response.Content.Headers.ContentLength;
        if (declared > Array.MaxLength)
        {
            // Refused before anything is reserved: `new byte[]` threw a raw OutOfMemoryException
            // for a declared 2147483647 (measured 2026-10-01).
            throw new IOException(
                $"the file declares {declared} bytes, more than one array can hold; use DownloadAsync");
        }
        if (declared is not > 0)
        {
            using var buffer = new MemoryStream();
            await CopyAsync(body, buffer, null, cancellationToken).ConfigureAwait(false);
            return buffer.ToArray();
        }
        // The declared length is the server's word, so at most FirstReservation is reserved from it
        // before a byte arrives, and the array doubles toward it as bytes do. Capped at the
        // declared length, so the last grow is to the file's own size. A body ending short of it
        // is an error, never a part-filled array.
        var length = (int)declared.Value;
        var bytes = new byte[Math.Min(length, FirstReservation)];
        var filled = 0;
        while (filled < length)
        {
            if (filled == bytes.Length)
            {
                Array.Resize(ref bytes, (int)Math.Min(length, 2L * bytes.Length));
            }
            var read = await ReadAsync(body, bytes.AsMemory(filled), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                throw new InternetDataException(
                    ErrorKind.Network, $"the transfer ended after {filled} of {length} bytes");
            }
            filled += read;
        }
        return bytes;
    }

    // Follows the 302 as a SECOND request rather than by loosening the redirect guard: the
    // presigned URL authorizes itself, so forwarding the API key would hand a credential to a host
    // with no business holding it. The key rides WireClient.PrepareRequest, which this request does
    // not go through. .NET drops Authorization across a cross-host redirect too, so this is belt
    // and braces rather than the only thing standing between the key and object storage.
    private async Task<(HttpResponseMessage Response, string Digest)> FetchAsync(
        string id, DatabaseFormat format, string? build, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        CheckFormat(format);
        var (url, digest) = await LinkAsync(id, format, build, toTransfer: true, cancellationToken)
            .ConfigureAwait(false);
        var response = await Wire.ExecuteAsync(retries, timeout, async ct =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            Wire.Name(request);
            // ResponseHeadersRead is load-bearing, not an optimization. Under the default the whole
            // body is read inside SendAsync, and the attempt's timeout covers all of it, so a 30
            // second client would abandon any database that takes longer than that to move. With
            // headers-only the attempt ends at the response head.
            var response = await transfer
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return response;
            }
            // Left unread: the status is what separates a lapsed link from a refused one, and
            // nothing bounds the size of an error body. Wrapped so a 5xx is retried: nothing has
            // been written yet, unlike a body that dies part way, which is never fetched again.
            var status = (int)response.StatusCode;
            var retryAfter = Wire.RetryAfterOf(response.Headers);
            response.Dispose();
            throw new ClassifiedException(new InternetDataException(
                Wire.KindOf(status, retryAfter),
                $"object storage refused the download link with status {status}",
                status,
                retryAfter));
        }, cancellationToken).ConfigureAwait(false);
        return (response, digest);
    }

    // The failure of a transfer, so `network` and retryable, but not fetched again here: what to do
    // about a file that arrived wrong is the caller's to decide.
    private static void CheckDigest(byte[] actual, string expected)
    {
        var hex = Convert.ToHexString(actual).ToLowerInvariant();
        if (!string.Equals(hex, expected, StringComparison.Ordinal))
        {
            throw new InternetDataException(
                ErrorKind.Network,
                $"the downloaded file's SHA-256 is {hex}, not the {expected} the API sent, so it was not kept");
        }
    }

    // `http://host...` or `https://host...` and nothing less. The text is asked first, since .NET
    // reads `/x` as a file URI and repairs `http:\\host`; a port past 65535 or a bad host does not
    // parse at all.
    private static bool IsWholeLink(string url)
        => (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            && Uri.TryCreate(url, UriKind.Absolute, out var link)
            && link.Host.Length > 0;

    // A read that fails is a transfer cut off, told apart from a local failure writing it out.
    private static async ValueTask<int> ReadAsync(
        Stream body, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        try
        {
            return await body.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or HttpRequestException
            || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new InternetDataException(
                ErrorKind.Network, "the download was cut off before it was complete", null, null, e);
        }
    }

    private static async Task<long> CopyAsync(
        Stream body, Stream destination, IncrementalHash? hash, CancellationToken cancellationToken)
    {
        var buffer = new byte[ChunkBytes];
        long written = 0;
        int read;
        // A transfer that dies mid-body is HttpClient's to notice, and it does: a Content-Length
        // that outruns the socket raises HttpIOException(ResponseEnded) here rather than ending the
        // loop, so a short file cannot reach the rename above.
        while ((read = await ReadAsync(body, buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            hash?.AppendData(buffer, 0, read);
            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            written += read;
        }
        return written;
    }

    // A format this release was not built with, `new DatabaseFormat("parquet")`, would cost a round
    // trip for the API to refuse it, as `(DatabaseFormat)99` went out as `format=99` through 5.2.2.
    // Refused here, before any request; both downloads reach this through DownloadUrlAsync.
    private static void CheckFormat(DatabaseFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        if (!format.IsKnown)
        {
            throw new ArgumentOutOfRangeException(nameof(format), format, "not a published database format");
        }
    }

    private static string? HeaderOf(WireException e, string name)
    {
        foreach (var header in e.Headers)
        {
            if (string.Equals(header.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                return header.Value?.FirstOrDefault();
            }
        }
        return null;
    }
}
