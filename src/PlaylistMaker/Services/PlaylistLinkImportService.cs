using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PlaylistMaker.Services
{
    /// <summary>Where a pasted link points.</summary>
    public enum PlaylistLinkProvider
    {
        Unknown,
        YouTube,
        SoundCloud,
        Spotify,
    }

    /// <summary>The track names a link yielded, plus what the site let us see.</summary>
    public sealed class PlaylistLinkImportResult
    {
        public PlaylistLinkProvider Provider { get; set; }

        public string PlaylistName { get; set; } = string.Empty;

        public List<string> TrackNames { get; set; } = new List<string>();

        /// <summary>Anything the user should know about the download - a truncation, a fallback, a cap.</summary>
        public string Note { get; set; } = string.Empty;
    }

    /// <summary>Raised with a message that can be shown to the user as it is.</summary>
    public sealed class PlaylistLinkImportException : Exception
    {
        public PlaylistLinkImportException(string message)
            : base(message)
        {
        }
    }

    /// <summary>
    /// Reads the track names of a public or unlisted playlist without any API keys: YouTube through the
    /// playlist page's own initial data, SoundCloud through the resolver the web player uses, Spotify
    /// through the public embed page. Nothing is downloaded except the names - the files are matched
    /// locally afterwards by the normal text import.
    /// </summary>
    public static class PlaylistLinkImportService
    {
        private const string UserAgent =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36";

        private const int SoundCloudBatchSize = 50;

        public static PlaylistLinkProvider Detect(string url)
        {
            string value = (url ?? string.Empty).Trim();
            if (value.Length == 0)
            {
                return PlaylistLinkProvider.Unknown;
            }

            if (value.StartsWith("spotify:", StringComparison.OrdinalIgnoreCase))
            {
                return PlaylistLinkProvider.Spotify;
            }

            if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? uri))
            {
                return PlaylistLinkProvider.Unknown;
            }

            string host = uri.Host.ToLowerInvariant();
            if (host == "youtu.be" || host.EndsWith("youtube.com", StringComparison.Ordinal) || host.EndsWith("youtube-nocookie.com", StringComparison.Ordinal))
            {
                return PlaylistLinkProvider.YouTube;
            }

            if (host.EndsWith("soundcloud.com", StringComparison.Ordinal) || host.EndsWith("snd.sc", StringComparison.Ordinal))
            {
                return PlaylistLinkProvider.SoundCloud;
            }

            if (host.EndsWith("spotify.com", StringComparison.Ordinal) || host.EndsWith("spotify.link", StringComparison.Ordinal))
            {
                return PlaylistLinkProvider.Spotify;
            }

            return PlaylistLinkProvider.Unknown;
        }

        public static string Describe(PlaylistLinkProvider provider)
        {
            switch (provider)
            {
                case PlaylistLinkProvider.YouTube:
                    return "YouTube";
                case PlaylistLinkProvider.SoundCloud:
                    return "SoundCloud";
                case PlaylistLinkProvider.Spotify:
                    return "Spotify";
                default:
                    return "unknown";
            }
        }

        /// <summary>
        /// Downloads the track names behind <paramref name="url"/>. Throws
        /// <see cref="PlaylistLinkImportException"/> with a message meant for the user when the site answers
        /// with something other than a playlist.
        /// </summary>
        public static async Task<PlaylistLinkImportResult> FetchAsync(string url, CancellationToken cancellationToken)
        {
            string trimmed = (url ?? string.Empty).Trim();
            PlaylistLinkProvider provider = Detect(trimmed);
            if (provider == PlaylistLinkProvider.Unknown)
            {
                throw new PlaylistLinkImportException(
                    "That is not a YouTube, SoundCloud or Spotify link. Paste the full address of a playlist, "
                    + "for example https://open.spotify.com/playlist/...");
            }

            using HttpClient client = CreateClient();
            switch (provider)
            {
                case PlaylistLinkProvider.YouTube:
                    return await FetchYouTubeAsync(client, trimmed, cancellationToken).ConfigureAwait(false);
                case PlaylistLinkProvider.SoundCloud:
                    return await FetchSoundCloudAsync(client, trimmed, cancellationToken).ConfigureAwait(false);
                default:
                    return await FetchSpotifyAsync(client, trimmed, cancellationToken).ConfigureAwait(false);
            }
        }

        // ── YouTube

        private static async Task<PlaylistLinkImportResult> FetchYouTubeAsync(HttpClient client, string url, CancellationToken cancellationToken)
        {
            PlaylistLinkImportResult result = new PlaylistLinkImportResult { Provider = PlaylistLinkProvider.YouTube };
            Uri uri = new Uri(url);
            string listId = GetQueryValue(uri, "list");

            if (listId.Length == 0)
            {
                string videoUrl = url;
                string oEmbedAddress = "https://www.youtube.com/oembed?format=json&url=" + Uri.EscapeDataString(videoUrl);
                string oEmbedPayload = await GetStringAsync(
                    client,
                    oEmbedAddress,
                    cancellationToken,
                    "YouTube did not answer for that video. Check the link.").ConfigureAwait(false);

                using JsonDocument oEmbed = JsonDocument.Parse(oEmbedPayload);
                string videoTitle = ReadString(oEmbed.RootElement, "title");
                if (videoTitle.Length > 0)
                {
                    result.TrackNames.Add(videoTitle);
                }

                result.PlaylistName = videoTitle;
                result.Note = "That link points at a single video, not a playlist.";
                return result;
            }

            string pageAddress = "https://www.youtube.com/playlist?list=" + Uri.EscapeDataString(listId) + "&hl=en";
            string html = await GetStringAsync(
                client,
                pageAddress,
                cancellationToken,
                "YouTube did not answer for that playlist. A private playlist cannot be read - set it to "
                + "\"unlisted\" and try again.").ConfigureAwait(false);

            result.PlaylistName = ExtractMetaContent(html, "og:title");
            if (result.PlaylistName.Length == 0)
            {
                result.PlaylistName = listId;
            }

            result.TrackNames = ExtractYouTubeTitles(html);
            if (result.TrackNames.Count == 0)
            {
                // the page layout changes every few months; the feed is older but much more stable
                string feedAddress = "https://www.youtube.com/feeds/videos.xml?playlist_id=" + Uri.EscapeDataString(listId);
                string feed = await GetStringAsync(
                    client,
                    feedAddress,
                    cancellationToken,
                    "YouTube returned no video titles for that playlist.").ConfigureAwait(false);

                result.TrackNames = ExtractYouTubeFeedTitles(feed);
                result.Note = "Read the playlist feed instead of the page, so only the newest videos are listed.";
            }

            if (result.TrackNames.Count == 0)
            {
                throw new PlaylistLinkImportException(
                    "That YouTube playlist has no readable videos. It is probably private or empty.");
            }

            // the playlist page renders 100 rows and loads the rest on scroll
            if (result.Note.Length == 0 && result.TrackNames.Count >= 100
                && html.Contains("continuationCommand", StringComparison.Ordinal))
            {
                result.Note = "YouTube served the first " + result.TrackNames.Count.ToString(CultureInfo.InvariantCulture)
                    + " videos of a longer playlist; the rest would need several more pages.";
            }

            return result;
        }

        private static List<string> ExtractYouTubeTitles(string html)
        {
            List<string> titles = new List<string>();
            string? initialData = ExtractJsonAfter(html, "ytInitialData = ");
            if (initialData == null)
            {
                return titles;
            }

            using JsonDocument document = JsonDocument.Parse(initialData);
            CollectYouTubeTitles(document.RootElement, titles);
            return titles;
        }

        private static void CollectYouTubeTitles(JsonElement element, List<string> titles)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                // the current playlist rows are lockups; the older shape is playlistVideoRenderer
                if (element.TryGetProperty("lockupViewModel", out JsonElement lockup))
                {
                    string title = ReadNestedTitle(lockup);
                    if (title.Length > 0)
                    {
                        titles.Add(title);
                    }

                    return;
                }

                if (element.TryGetProperty("playlistVideoRenderer", out JsonElement renderer))
                {
                    if (renderer.TryGetProperty("title", out JsonElement titleElement))
                    {
                        string title = ReadRuns(titleElement);
                        if (title.Length > 0)
                        {
                            titles.Add(title);
                        }
                    }

                    return;
                }

                foreach (JsonProperty property in element.EnumerateObject())
                {
                    CollectYouTubeTitles(property.Value, titles);
                }

                return;
            }

            if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement child in element.EnumerateArray())
                {
                    CollectYouTubeTitles(child, titles);
                }
            }
        }

        private static string ReadNestedTitle(JsonElement lockup)
        {
            if (!lockup.TryGetProperty("metadata", out JsonElement metadata))
            {
                return string.Empty;
            }

            if (!metadata.TryGetProperty("lockupMetadataViewModel", out JsonElement model))
            {
                return string.Empty;
            }

            return ReadString(model, "title", "content");
        }

        private static List<string> ExtractYouTubeFeedTitles(string xml)
        {
            List<string> titles = new List<string>();
            MatchCollection matches = Regex.Matches(
                xml,
                @"<media:title>(?<title>.*?)</media:title>",
                RegexOptions.Singleline);
            foreach (Match match in matches)
            {
                string title = DecodeEntities(match.Groups["title"].Value).Trim();
                if (title.Length > 0)
                {
                    titles.Add(title);
                }
            }

            return titles;
        }

        // ── SoundCloud

        private static async Task<PlaylistLinkImportResult> FetchSoundCloudAsync(HttpClient client, string url, CancellationToken cancellationToken)
        {
            PlaylistLinkImportResult result = new PlaylistLinkImportResult { Provider = PlaylistLinkProvider.SoundCloud };

            string html = await GetStringAsync(
                client,
                url,
                cancellationToken,
                "SoundCloud did not answer for that link. A private set cannot be read - use its public page.").ConfigureAwait(false);

            string clientId = ExtractSoundCloudClientId(html);
            if (clientId.Length == 0)
            {
                throw new PlaylistLinkImportException(
                    "SoundCloud did not hand out an API client for that page. Open the link once in a browser, "
                    + "then paste it here again.");
            }

            string resolveAddress = "https://api-v2.soundcloud.com/resolve?url=" + Uri.EscapeDataString(url)
                + "&client_id=" + Uri.EscapeDataString(clientId) + "&app_locale=en";
            string payload = await GetStringAsync(
                client,
                resolveAddress,
                cancellationToken,
                "SoundCloud could not resolve that link. If it points at a private or geo-blocked set, only "
                + "the tracks it lets you play are readable.").ConfigureAwait(false);

            using JsonDocument document = JsonDocument.Parse(payload);
            JsonElement root = document.RootElement;
            string kind = ReadString(root, "kind");
            result.PlaylistName = ReadString(root, "title");

            List<long> unresolvedIds = new List<long>();
            if (root.TryGetProperty("tracks", out JsonElement tracks) && tracks.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement track in tracks.EnumerateArray())
                {
                    string title = ReadString(track, "title");
                    if (title.Length > 0)
                    {
                        result.TrackNames.Add(title);
                        continue;
                    }

                    // long sets carry the first handful of tracks in full and the rest as bare ids
                    if (track.TryGetProperty("id", out JsonElement idElement) && idElement.TryGetInt64(out long trackId))
                    {
                        unresolvedIds.Add(trackId);
                    }
                }
            }
            else if (kind == "track")
            {
                if (result.PlaylistName.Length > 0)
                {
                    result.TrackNames.Add(result.PlaylistName);
                }

                result.Note = "That link points at a single track, not a set.";
                return result;
            }

            if (unresolvedIds.Count > 0)
            {
                await ResolveSoundCloudTracksAsync(client, clientId, unresolvedIds, result.TrackNames, cancellationToken)
                    .ConfigureAwait(false);
            }

            if (result.TrackNames.Count == 0)
            {
                throw new PlaylistLinkImportException("That SoundCloud set holds no readable tracks.");
            }

            return result;
        }

        private static async Task ResolveSoundCloudTracksAsync(
            HttpClient client,
            string clientId,
            List<long> trackIds,
            List<string> titles,
            CancellationToken cancellationToken)
        {
            Dictionary<long, string> resolved = new Dictionary<long, string>();
            for (int offset = 0; offset < trackIds.Count; offset += SoundCloudBatchSize)
            {
                cancellationToken.ThrowIfCancellationRequested();

                int count = Math.Min(SoundCloudBatchSize, trackIds.Count - offset);
                StringBuilder ids = new StringBuilder();
                for (int index = 0; index < count; index++)
                {
                    if (index > 0)
                    {
                        ids.Append(',');
                    }

                    ids.Append(trackIds[offset + index].ToString(CultureInfo.InvariantCulture));
                }

                string address = "https://api-v2.soundcloud.com/tracks?ids=" + ids
                    + "&client_id=" + Uri.EscapeDataString(clientId) + "&app_locale=en";
                string payload = await GetStringAsync(
                    client,
                    address,
                    cancellationToken,
                    "SoundCloud stopped answering while the set was being read.").ConfigureAwait(false);

                using JsonDocument document = JsonDocument.Parse(payload);
                if (document.RootElement.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (JsonElement track in document.RootElement.EnumerateArray())
                {
                    if (!track.TryGetProperty("id", out JsonElement idElement) || !idElement.TryGetInt64(out long trackId))
                    {
                        continue;
                    }

                    string title = ReadString(track, "title");
                    if (title.Length > 0)
                    {
                        resolved[trackId] = title;
                    }
                }
            }

            // keep the order of the set, not the order the batch came back in
            foreach (long trackId in trackIds)
            {
                if (resolved.TryGetValue(trackId, out string? title))
                {
                    titles.Add(title);
                }
            }
        }

        private static string ExtractSoundCloudClientId(string html)
        {
            Match hydration = Regex.Match(
                html,
                "\"apiClient\"\\s*,\\s*\"data\"\\s*:\\s*\\{[^{}]*?\"id\"\\s*:\\s*\"(?<id>[0-9A-Za-z]{32})\"",
                RegexOptions.Singleline);
            if (hydration.Success)
            {
                return hydration.Groups["id"].Value;
            }

            Match legacy = Regex.Match(html, "client_id\\s*[=:]\\s*\"(?<id>[0-9A-Za-z]{32})\"");
            return legacy.Success ? legacy.Groups["id"].Value : string.Empty;
        }

        // ── Spotify

        private static async Task<PlaylistLinkImportResult> FetchSpotifyAsync(HttpClient client, string url, CancellationToken cancellationToken)
        {
            PlaylistLinkImportResult result = new PlaylistLinkImportResult { Provider = PlaylistLinkProvider.Spotify };

            Match target = Regex.Match(
                url,
                @"spotify\.com/(?:intl-[a-z-]+/)?(?<kind>playlist|album|track)/(?<id>[0-9A-Za-z]+)",
                RegexOptions.IgnoreCase);

            if (!target.Success)
            {
                // short links (spotify.link/...) only reveal the real address after a redirect
                Uri? resolved = await ResolveFinalAddressAsync(client, url, cancellationToken).ConfigureAwait(false);
                if (resolved != null)
                {
                    target = Regex.Match(
                        resolved.ToString(),
                        @"spotify\.com/(?:intl-[a-z-]+/)?(?<kind>playlist|album|track)/(?<id>[0-9A-Za-z]+)",
                        RegexOptions.IgnoreCase);
                }
            }

            if (!target.Success)
            {
                throw new PlaylistLinkImportException(
                    "That Spotify link does not point at a playlist, album or track. Copy the link from "
                    + "\"Share > Copy link\" in Spotify.");
            }

            string kind = target.Groups["kind"].Value.ToLowerInvariant();
            string spotifyId = target.Groups["id"].Value;
            string embedAddress = "https://open.spotify.com/embed/" + kind + "/" + spotifyId;
            string html = await GetStringAsync(
                client,
                embedAddress,
                cancellationToken,
                "Spotify did not answer for that link. Only public playlists and albums can be read.").ConfigureAwait(false);

            string? nextData = ExtractJsonAfter(html, "__NEXT_DATA__\">");
            if (nextData == null)
            {
                throw new PlaylistLinkImportException(
                    "Spotify returned a page without track names. It may be region-locked or age-gated.");
            }

            using JsonDocument document = JsonDocument.Parse(nextData);
            if (!TryReachEntity(document.RootElement, out JsonElement entity))
            {
                throw new PlaylistLinkImportException("Spotify did not send a playlist in that page.");
            }

            string name = ReadString(entity, "name");
            if (name.Length == 0)
            {
                name = ReadString(entity, "title");
            }

            result.PlaylistName = NormaliseSpaces(name);

            if (entity.TryGetProperty("trackList", out JsonElement trackList) && trackList.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement track in trackList.EnumerateArray())
                {
                    string title = NormaliseSpaces(ReadString(track, "title"));
                    string artist = NormaliseSpaces(ReadString(track, "subtitle"));
                    if (title.Length == 0)
                    {
                        continue;
                    }

                    // files are usually named "Artist - Title", which is also the shape the matcher prefers
                    result.TrackNames.Add(artist.Length > 0 ? artist + " - " + title : title);
                }
            }

            if (result.TrackNames.Count == 0)
            {
                throw new PlaylistLinkImportException("That Spotify " + kind + " holds no readable tracks.");
            }

            if (kind != "track" && result.TrackNames.Count == 50)
            {
                result.Note = "Spotify's public embed stops at 50 tracks; longer playlists lose their tail here.";
            }

            return result;
        }

        private static bool TryReachEntity(JsonElement root, out JsonElement entity)
        {
            entity = default;
            if (!root.TryGetProperty("props", out JsonElement props)
                || !props.TryGetProperty("pageProps", out JsonElement pageProps)
                || !pageProps.TryGetProperty("state", out JsonElement state)
                || !state.TryGetProperty("data", out JsonElement data)
                || !data.TryGetProperty("entity", out JsonElement found))
            {
                return false;
            }

            entity = found;
            return true;
        }

        // ── Shared plumbing

        private static HttpClient CreateClient()
        {
            HttpClient client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");
            client.DefaultRequestHeaders.TryAddWithoutValidation(
                "Accept",
                "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
            return client;
        }

        private static async Task<string> GetStringAsync(
            HttpClient client,
            string address,
            CancellationToken cancellationToken,
            string failureMessage)
        {
            try
            {
                return await client.GetStringAsync(address, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException exception)
            {
                throw new PlaylistLinkImportException(failureMessage + " (" + exception.Message + ")");
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new PlaylistLinkImportException(failureMessage + " (the site did not answer in time)");
            }
        }

        private static async Task<Uri?> ResolveFinalAddressAsync(HttpClient client, string url, CancellationToken cancellationToken)
        {
            try
            {
                using HttpResponseMessage response = await client
                    .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);
                return response.RequestMessage?.RequestUri;
            }
            catch (HttpRequestException)
            {
                return null;
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return null;
            }
        }

        private static string GetQueryValue(Uri uri, string key)
        {
            string query = uri.Query;
            if (query.Length <= 1)
            {
                return string.Empty;
            }

            string[] pairs = query.TrimStart('?').Split('&');
            foreach (string pair in pairs)
            {
                int separator = pair.IndexOf('=');
                if (separator <= 0)
                {
                    continue;
                }

                string name = Uri.UnescapeDataString(pair.Substring(0, separator));
                if (!string.Equals(name, key, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                return Uri.UnescapeDataString(pair.Substring(separator + 1));
            }

            return string.Empty;
        }

        private static string ExtractMetaContent(string html, string property)
        {
            Match match = Regex.Match(
                html,
                "<meta[^>]+(?:property|name)=\"" + Regex.Escape(property) + "\"[^>]+content=\"(?<value>[^\"]*)\"",
                RegexOptions.IgnoreCase);
            if (!match.Success)
            {
                match = Regex.Match(
                    html,
                    "<meta[^>]+content=\"(?<value>[^\"]*)\"[^>]+(?:property|name)=\"" + Regex.Escape(property) + "\"",
                    RegexOptions.IgnoreCase);
            }

            return match.Success ? DecodeEntities(match.Groups["value"].Value).Trim() : string.Empty;
        }

        /// <summary>
        /// Reads the JSON object that starts right after <paramref name="marker"/> - the pages embed it as a
        /// script variable or a script element, and the object is far too big for a regular expression.
        /// </summary>
        private static string? ExtractJsonAfter(string html, string marker)
        {
            int markerIndex = html.IndexOf(marker, StringComparison.Ordinal);
            if (markerIndex < 0)
            {
                return null;
            }

            int start = html.IndexOf('{', markerIndex + marker.Length);
            if (start < 0)
            {
                return null;
            }

            int end = FindMatchingBrace(html, start);
            if (end < 0)
            {
                return null;
            }

            return html.Substring(start, end - start + 1);
        }

        private static int FindMatchingBrace(string text, int start)
        {
            int depth = 0;
            bool inString = false;
            bool escaping = false;

            for (int index = start; index < text.Length; index++)
            {
                char current = text[index];
                if (inString)
                {
                    if (escaping)
                    {
                        escaping = false;
                    }
                    else if (current == '\\')
                    {
                        escaping = true;
                    }
                    else if (current == '"')
                    {
                        inString = false;
                    }

                    continue;
                }

                if (current == '"')
                {
                    inString = true;
                    continue;
                }

                if (current == '{')
                {
                    depth++;
                    continue;
                }

                if (current != '}')
                {
                    continue;
                }

                depth--;
                if (depth == 0)
                {
                    return index;
                }
            }

            return -1;
        }

        private static string ReadString(JsonElement element, string name)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out JsonElement value))
            {
                return string.Empty;
            }

            return value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
        }

        private static string ReadString(JsonElement element, string name, string nestedName)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out JsonElement value))
            {
                return string.Empty;
            }

            return ReadString(value, nestedName);
        }

        private static string ReadRuns(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty("runs", out JsonElement runs))
            {
                return ReadString(element, "simpleText");
            }

            if (runs.ValueKind != JsonValueKind.Array)
            {
                return string.Empty;
            }

            StringBuilder text = new StringBuilder();
            foreach (JsonElement run in runs.EnumerateArray())
            {
                text.Append(ReadString(run, "text"));
            }

            return text.ToString();
        }

        private static string NormaliseSpaces(string value)
        {
            return value.Replace('\u00A0', ' ').Trim();
        }

        private static string DecodeEntities(string value)
        {
            return value
                .Replace("&amp;", "&")
                .Replace("&quot;", "\"")
                .Replace("&#39;", "'")
                .Replace("&apos;", "'")
                .Replace("&lt;", "<")
                .Replace("&gt;", ">");
        }
    }
}
