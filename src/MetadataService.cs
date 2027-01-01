using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace YTDLPPortable
{
    public class NormalizedTrackMeta
    {
        public int DiscNumber { get; set; }
        public int TrackNumber { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
    }

    public class NormalizedAlbumMeta
    {
        public string Source { get; set; }
        public string AlbumTitle { get; set; }
        public string AlbumArtist { get; set; }
        public string Year { get; set; }
        public string Genre { get; set; }
        public string CoverUrl { get; set; }
        public int TotalDiscs { get; set; }
        public List<NormalizedTrackMeta> Tracks { get; set; }

        public NormalizedAlbumMeta()
        {
            TotalDiscs = 1;
            Tracks = new List<NormalizedTrackMeta>();
        }
    }

    public class MetadataService
    {
        private static readonly HttpClient Http = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch { }

            HttpClient client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(8);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mixtape/1.0 (https://github.com/javiclement/Mixtape)");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            return client;
        }

        public async Task<string> NormalizeAlbumTagsAsync(
            AlbumInfo album,
            string albumFolder,
            string ffmpegDir,
            Action<string> logLine,
            CancellationToken ct)
        {
            if (album == null || string.IsNullOrWhiteSpace(albumFolder) || !Directory.Exists(albumFolder))
            {
                return albumFolder;
            }

            string ffmpegExe = ResolveFfmpegExe(ffmpegDir);
            if (string.IsNullOrEmpty(ffmpegExe))
            {
                if (logLine != null) logLine("[tags] AVISO: No se encontró ffmpeg.exe; se omite la normalización de etiquetas.");
                return albumFolder;
            }

            string[] mp3Files = Directory.GetFiles(albumFolder, "*.mp3", SearchOption.TopDirectoryOnly);
            if (mp3Files.Length == 0)
            {
                if (logLine != null) logLine("[tags] No se encontraron archivos MP3 en la carpeta del álbum.");
                return albumFolder;
            }

            Array.Sort(mp3Files, CompareMp3FilesByTrackNumber);

            if (logLine != null)
            {
                logLine(string.Format("[tags] Consultando base de datos musical para: {0} - {1} ({2} pistas)...",
                    album.Artist, album.Title, mp3Files.Length));
            }

            NormalizedAlbumMeta meta = await LookupBestMetadataAsync(album, mp3Files.Length, logLine, ct);

            // Ensure cover.jpg exists in albumFolder
            string coverPath = Path.Combine(albumFolder, "cover.jpg");
            if (!File.Exists(coverPath) && !string.IsNullOrWhiteSpace(meta.CoverUrl))
            {
                await TryDownloadCoverAsync(meta.CoverUrl, coverPath, ffmpegExe, ct);
            }
            if (!File.Exists(coverPath) && !string.IsNullOrWhiteSpace(album.CoverUrl))
            {
                await TryDownloadCoverAsync(album.CoverUrl, coverPath, ffmpegExe, ct);
            }
            bool hasCover = File.Exists(coverPath) && new FileInfo(coverPath).Length > 0;

            int totalTracks = mp3Files.Length;
            int totalDiscs = Math.Max(1, meta.TotalDiscs);

            if (logLine != null)
            {
                logLine(string.Format(
                    "[tags] Etiquetas aplicadas ({0}): Álbum=\"{1}\", Artista=\"{2}\", Año=\"{3}\", Género=\"{4}\", Carátula={5}",
                    meta.Source,
                    meta.AlbumTitle,
                    meta.AlbumArtist,
                    string.IsNullOrWhiteSpace(meta.Year) ? "N/D" : meta.Year,
                    string.IsNullOrWhiteSpace(meta.Genre) ? "N/D" : meta.Genre,
                    hasCover ? "Sí" : "No"));
            }

            for (int i = 0; i < mp3Files.Length; i++)
            {
                ct.ThrowIfCancellationRequested();
                string filePath = mp3Files[i];
                int fallbackNum = i + 1;

                NormalizedTrackMeta matchedTrack = MatchTrackForFile(filePath, fallbackNum, album, meta);
                int trackNum = matchedTrack.TrackNumber > 0 ? matchedTrack.TrackNumber : fallbackNum;
                int discNum = matchedTrack.DiscNumber > 0 ? matchedTrack.DiscNumber : 1;
                string trackArtist = Regex.Replace(matchedTrack.Artist ?? string.Empty, @"\s*-\s*Topic$", "", RegexOptions.IgnoreCase).Trim();
                trackArtist = NormalizeAllCapsName(trackArtist);
                if (string.IsNullOrWhiteSpace(trackArtist)) trackArtist = NormalizeAllCapsName(meta.AlbumArtist);
                string albumArtist = NormalizeAllCapsName(Regex.Replace(meta.AlbumArtist ?? string.Empty, @"\s*-\s*Topic$", "", RegexOptions.IgnoreCase).Trim());

                int discTrackTotal = totalTracks;
                if (totalDiscs > 1 && meta.Tracks.Count > 0)
                {
                    int countInDisc = 0;
                    for (int k = 0; k < meta.Tracks.Count; k++)
                    {
                        if (meta.Tracks[k].DiscNumber == discNum) countInDisc++;
                    }
                    if (countInDisc > 0) discTrackTotal = countInDisc;
                }

                string trackVal = string.Format("{0}/{1}", trackNum, discTrackTotal);
                string discVal = string.Format("{0}/{1}", discNum, totalDiscs);

                await ApplyCleanId3TagsAsync(
                    ffmpegExe,
                    filePath,
                    hasCover ? coverPath : null,
                    matchedTrack.Title,
                    trackArtist,
                    meta.AlbumTitle,
                    albumArtist,
                    trackVal,
                    discVal,
                    meta.Year,
                    meta.Genre,
                    ct);

                // Normalize track filename (remove fullwidth ':', '?', etc.)
                string cleanFileTitle = CleanPathComponent(matchedTrack.Title);
                if (!string.IsNullOrWhiteSpace(cleanFileTitle))
                {
                    string expectedName = string.Format("{0:D2} - {1}.mp3", trackNum, cleanFileTitle);
                    string expectedPath = Path.Combine(albumFolder, expectedName);
                    if (!string.Equals(filePath, expectedPath, StringComparison.Ordinal))
                    {
                        try
                        {
                            if (string.Equals(filePath, expectedPath, StringComparison.OrdinalIgnoreCase))
                            {
                                string tmpRen = filePath + ".ren";
                                File.Move(filePath, tmpRen);
                                File.Move(tmpRen, expectedPath);
                            }
                            else if (!File.Exists(expectedPath))
                            {
                                File.Move(filePath, expectedPath);
                            }
                        }
                        catch { }
                    }
                }
            }

            if (logLine != null)
            {
                logLine(string.Format("[tags] {0} pistas normalizadas (ID3v2.3 limpio, sin comentarios, listas para Navidrome).", mp3Files.Length));
            }

            // Normalize folder name (fixes ALL-CAPS artist names like RAPHAEL -> Raphael and (NA) -> (Year))
            albumFolder = RenameAlbumFolderCleanly(albumFolder, meta, logLine);

            return albumFolder;
        }

        private static string RenameAlbumFolderCleanly(string albumFolder, NormalizedAlbumMeta meta, Action<string> logLine)
        {
            try
            {
                string parentDir = Path.GetDirectoryName(albumFolder);
                if (string.IsNullOrWhiteSpace(parentDir)) return albumFolder;

                string artist = NormalizeAllCapsName(meta.AlbumArtist);
                if (string.IsNullOrWhiteSpace(artist)) artist = "Desconocido";
                string title = string.IsNullOrWhiteSpace(meta.AlbumTitle) ? "Álbum desconocido" : meta.AlbumTitle.Trim();

                string cleanBase = CleanPathComponent(artist) + " - " + CleanPathComponent(title);
                if (!string.IsNullOrWhiteSpace(meta.Year))
                {
                    cleanBase += " (" + meta.Year + ")";
                }

                string targetFolder = Path.Combine(parentDir, cleanBase);
                string currentFull = Path.GetFullPath(albumFolder).TrimEnd('\\', '/');
                string targetFull = Path.GetFullPath(targetFolder).TrimEnd('\\', '/');

                if (string.Equals(currentFull, targetFull, StringComparison.Ordinal))
                {
                    return albumFolder;
                }

                // Case-only rename on Windows requires a temporary intermediate name
                if (string.Equals(currentFull, targetFull, StringComparison.OrdinalIgnoreCase))
                {
                    string tempFolder = currentFull + ".renaming_" + Guid.NewGuid().ToString("N").Substring(0, 6);
                    Directory.Move(currentFull, tempFolder);
                    Directory.Move(tempFolder, targetFull);
                    if (logLine != null)
                    {
                        logLine("[tags] Carpeta normalizada: " + Path.GetFileName(targetFull));
                    }
                    return targetFull;
                }

                if (!Directory.Exists(targetFull))
                {
                    Directory.Move(currentFull, targetFull);
                    if (logLine != null)
                    {
                        logLine("[tags] Carpeta renombrada: " + Path.GetFileName(targetFull));
                    }
                    return targetFull;
                }
            }
            catch (Exception ex)
            {
                if (logLine != null) logLine("[tags] Aviso al renombrar carpeta: " + ex.Message);
            }
            return albumFolder;
        }

        public static string NormalizeAllCapsName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;
            string trimmed = name.Trim();
            if (trimmed.Length > 4 && trimmed == trimmed.ToUpperInvariant() && trimmed != trimmed.ToLowerInvariant())
            {
                return CultureInfo.CurrentCulture.TextInfo.ToTitleCase(trimmed.ToLowerInvariant());
            }
            return trimmed;
        }

        public static string CleanPathComponent(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            string s = text.Trim();

            // Replace colons (ASCII & fullwidth) with " - " so "Mi Vida: Grandes Éxitos" -> "Mi Vida - Grandes Éxitos"
            s = s.Replace(":", " - ").Replace("\uFF1A", " - ");

            // Strip or replace fullwidth yt-dlp substitutions & invalid Windows filename characters
            s = s.Replace("\uFF1F", "").Replace("?", "").Replace("\u00BF", ""); // ？ ? ¿
            s = s.Replace("\uFF0A", "").Replace("*", "");                       // ＊ *
            s = s.Replace("\uFF02", "").Replace("\"", "");                      // ＂ "
            s = s.Replace("\uFF1C", "").Replace("<", "");                       // ＜ <
            s = s.Replace("\uFF1E", "").Replace(">", "");                       // ＞ >
            s = s.Replace("\uFF5C", "-").Replace("|", "-");                     // ｜ |
            s = s.Replace("\uFF0F", "-").Replace("/", "-").Replace("\u29F8", "-"); // ／ / ⧸
            s = s.Replace("\uFF3C", "-").Replace("\\", "-");                    // ＼ \

            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool isInvalid = false;
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (c == invalid[j]) { isInvalid = true; break; }
                }
                if (!isInvalid) sb.Append(c);
            }

            string cleaned = Regex.Replace(sb.ToString(), @"\s{2,}", " ");
            cleaned = Regex.Replace(cleaned, @"\s*-\s*-\s*", " - ");
            return cleaned.Trim().TrimEnd('.');
        }

        private async Task<NormalizedAlbumMeta> LookupBestMetadataAsync(
            AlbumInfo album,
            int fileCount,
            Action<string> logLine,
            CancellationToken ct)
        {
            string cleanArtist = CleanQueryTerm(album.Artist);
            string cleanAlbum = CleanQueryTerm(album.Title);
            int expectedTracks = Math.Max(fileCount, album.Tracks != null ? album.Tracks.Count : 0);

            NormalizedAlbumMeta mbResult = null;
            try
            {
                if (logLine != null) logLine("[tags] Buscando en MusicBrainz...");
                mbResult = await QueryMusicBrainzAsync(cleanArtist, cleanAlbum, expectedTracks, ct);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                if (logLine != null) logLine("[tags] MusicBrainz no disponible: " + ex.Message);
            }

            NormalizedAlbumMeta itunesResult = null;
            bool needItunes = (mbResult == null) || string.IsNullOrWhiteSpace(mbResult.Genre) || string.IsNullOrWhiteSpace(mbResult.Year);
            if (needItunes)
            {
                try
                {
                    if (logLine != null) logLine("[tags] Buscando en iTunes...");
                    itunesResult = await QueryItunesAsync(cleanArtist, cleanAlbum, expectedTracks, mbResult == null, ct);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    if (logLine != null) logLine("[tags] iTunes Search no disponible: " + ex.Message);
                }
            }

            if (mbResult != null)
            {
                if (string.IsNullOrWhiteSpace(mbResult.Genre) && itunesResult != null && !string.IsNullOrWhiteSpace(itunesResult.Genre))
                {
                    mbResult.Genre = itunesResult.Genre;
                    mbResult.Source = "MusicBrainz + iTunes";
                }
                if (string.IsNullOrWhiteSpace(mbResult.Genre))
                {
                    mbResult.Genre = await QueryItunesGenreFallbackAsync(cleanArtist, cleanAlbum, album, ct);
                    if (!string.IsNullOrWhiteSpace(mbResult.Genre)) mbResult.Source = "MusicBrainz + iTunes";
                }
                if (string.IsNullOrWhiteSpace(mbResult.Year) && itunesResult != null && !string.IsNullOrWhiteSpace(itunesResult.Year))
                {
                    mbResult.Year = itunesResult.Year;
                }
                if (string.IsNullOrWhiteSpace(mbResult.CoverUrl) && itunesResult != null && !string.IsNullOrWhiteSpace(itunesResult.CoverUrl))
                {
                    mbResult.CoverUrl = itunesResult.CoverUrl;
                }
                return mbResult;
            }

            if (itunesResult != null)
            {
                if (string.IsNullOrWhiteSpace(itunesResult.Genre))
                {
                    itunesResult.Genre = await QueryItunesGenreFallbackAsync(cleanArtist, cleanAlbum, album, ct);
                }
                return itunesResult;
            }

            // Fallback: clean local metadata from YouTube Music + iTunes genre lookup
            NormalizedAlbumMeta fallback = new NormalizedAlbumMeta();
            fallback.Source = "YouTube Music (limpieza local)";
            fallback.AlbumTitle = string.IsNullOrWhiteSpace(album.Title) ? "Álbum desconocido" : album.Title.Trim();
            fallback.AlbumArtist = NormalizeAllCapsName(string.IsNullOrWhiteSpace(album.Artist) ? "Desconocido" : album.Artist.Trim());
            fallback.Year = ExtractFourDigitYear(album.Year);
            fallback.Genre = await QueryItunesGenreFallbackAsync(cleanArtist, cleanAlbum, album, ct);
            if (!string.IsNullOrWhiteSpace(fallback.Genre))
            {
                fallback.Source = "YouTube Music + iTunes (género)";
            }
            fallback.CoverUrl = album.CoverUrl;

            if (album.Tracks != null)
            {
                for (int i = 0; i < album.Tracks.Count; i++)
                {
                    TrackItem t = album.Tracks[i];
                    fallback.Tracks.Add(new NormalizedTrackMeta
                    {
                        DiscNumber = 1,
                        TrackNumber = t.Number > 0 ? t.Number : (i + 1),
                        Title = CleanTrackTitle(t.Title),
                        Artist = string.IsNullOrWhiteSpace(t.Artist) ? fallback.AlbumArtist : t.Artist.Trim()
                    });
                }
            }
            return fallback;
        }

        private async Task<NormalizedAlbumMeta> QueryMusicBrainzAsync(
            string artist,
            string album,
            int expectedTracks,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(album)) return null;

            string query;
            if (!string.IsNullOrWhiteSpace(artist) && !string.Equals(artist, "Desconocido", StringComparison.OrdinalIgnoreCase))
            {
                query = string.Format("release:\"{0}\" AND artist:\"{1}\"", EscapeLucene(album), EscapeLucene(artist));
            }
            else
            {
                query = string.Format("release:\"{0}\"", EscapeLucene(album));
            }

            string url = "https://musicbrainz.org/ws/2/release/?query=" + Uri.EscapeDataString(query) + "&fmt=json&limit=8";
            string json = await GetStringSafeAsync(url, ct);
            if (string.IsNullOrWhiteSpace(json)) return null;

            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;
            Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
            object[] releases = GetArray(root, "releases");
            if (releases == null || releases.Length == 0) return null;

            string bestMbid = null;
            int bestScore = int.MinValue;

            for (int i = 0; i < releases.Length; i++)
            {
                Dictionary<string, object> rel = releases[i] as Dictionary<string, object>;
                if (rel == null) continue;

                string mbid = GetString(rel, "id");
                if (string.IsNullOrWhiteSpace(mbid)) continue;

                string relTitle = GetString(rel, "title") ?? string.Empty;
                string relArtist = ExtractMbArtistCredit(rel);
                int trackCount = (int)GetLong(rel, "track-count");
                string status = GetString(rel, "status") ?? string.Empty;
                int mbScore = (int)GetLong(rel, "score");

                int score = mbScore / 2;
                if (string.Equals(status, "Official", StringComparison.OrdinalIgnoreCase)) score += 15;
                if (expectedTracks > 0 && trackCount > 0)
                {
                    if (trackCount == expectedTracks) score += 50;
                    else if (Math.Abs(trackCount - expectedTracks) <= 2) score += 15;
                    else score -= 30;
                }

                if (StringsLooselyMatch(album, relTitle)) score += 30;
                if (!string.IsNullOrWhiteSpace(artist) && StringsLooselyMatch(artist, relArtist)) score += 25;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestMbid = mbid;
                }
            }

            if (string.IsNullOrWhiteSpace(bestMbid) || bestScore < 45)
            {
                return null;
            }

            // Respect MusicBrainz 1 req/sec rate limit
            await Task.Delay(1100, ct);

            string detailUrl = string.Format(
                "https://musicbrainz.org/ws/2/release/{0}?inc=recordings+artist-credits+genres+tags+release-groups&fmt=json",
                Uri.EscapeDataString(bestMbid));
            string detailJson = await GetStringSafeAsync(detailUrl, ct);
            if (string.IsNullOrWhiteSpace(detailJson)) return null;

            Dictionary<string, object> detail = ser.Deserialize<Dictionary<string, object>>(detailJson);
            if (detail == null) return null;

            NormalizedAlbumMeta meta = new NormalizedAlbumMeta();
            meta.Source = "MusicBrainz";
            meta.AlbumTitle = GetString(detail, "title") ?? album;
            meta.AlbumArtist = ExtractMbArtistCredit(detail);
            if (string.IsNullOrWhiteSpace(meta.AlbumArtist)) meta.AlbumArtist = artist;

            Dictionary<string, object> rg = GetDict(detail, "release-group");
            meta.Year = ExtractFourDigitYear(
                GetString(detail, "date"),
                rg != null ? GetString(rg, "first-release-date") : null);

            meta.Genre = ExtractMbGenre(detail, rg);
            meta.CoverUrl = string.Format("https://coverartarchive.org/release/{0}/front-500", bestMbid);

            object[] media = GetArray(detail, "media");
            if (media != null && media.Length > 0)
            {
                meta.TotalDiscs = media.Length;
                for (int m = 0; m < media.Length; m++)
                {
                    Dictionary<string, object> medium = media[m] as Dictionary<string, object>;
                    if (medium == null) continue;
                    int discPos = (int)GetLong(medium, "position");
                    if (discPos <= 0) discPos = m + 1;

                    object[] tracks = GetArray(medium, "tracks");
                    if (tracks == null) continue;

                    for (int t = 0; t < tracks.Length; t++)
                    {
                        Dictionary<string, object> tr = tracks[t] as Dictionary<string, object>;
                        if (tr == null) continue;

                        int pos = (int)GetLong(tr, "position");
                        if (pos <= 0) pos = t + 1;

                        Dictionary<string, object> rec = GetDict(tr, "recording");
                        string title = GetString(tr, "title");
                        if (string.IsNullOrWhiteSpace(title) && rec != null)
                        {
                            title = GetString(rec, "title");
                        }

                        string trackArtist = ExtractMbArtistCredit(tr);
                        if (string.IsNullOrWhiteSpace(trackArtist) && rec != null)
                        {
                            trackArtist = ExtractMbArtistCredit(rec);
                        }
                        if (string.IsNullOrWhiteSpace(trackArtist))
                        {
                            trackArtist = meta.AlbumArtist;
                        }

                        meta.Tracks.Add(new NormalizedTrackMeta
                        {
                            DiscNumber = discPos,
                            TrackNumber = pos,
                            Title = string.IsNullOrWhiteSpace(title) ? ("Pista " + pos) : title.Trim(),
                            Artist = trackArtist.Trim()
                        });
                    }
                }
            }

            return meta;
        }

        private async Task<NormalizedAlbumMeta> QueryItunesAsync(
            string artist,
            string album,
            int expectedTracks,
            bool fetchTracks,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(album)) return null;

            string term = string.IsNullOrWhiteSpace(artist) || string.Equals(artist, "Desconocido", StringComparison.OrdinalIgnoreCase)
                ? album
                : (artist + " " + album);

            string searchUrl = "https://itunes.apple.com/search?term=" + Uri.EscapeDataString(term) + "&entity=album&limit=8";
            string json = await GetStringSafeAsync(searchUrl, ct);
            if (string.IsNullOrWhiteSpace(json)) return null;

            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;
            Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
            object[] results = GetArray(root, "results");
            if (results == null || results.Length == 0) return null;

            Dictionary<string, object> best = null;
            int bestScore = int.MinValue;

            for (int i = 0; i < results.Length; i++)
            {
                Dictionary<string, object> item = results[i] as Dictionary<string, object>;
                if (item == null) continue;

                string colName = GetString(item, "collectionName") ?? string.Empty;
                string artName = GetString(item, "artistName") ?? string.Empty;
                int trackCount = (int)GetLong(item, "trackCount");

                int score = 0;
                if (StringsLooselyMatch(album, colName)) score += 40;
                if (!string.IsNullOrWhiteSpace(artist) && StringsLooselyMatch(artist, artName)) score += 35;
                if (expectedTracks > 0 && trackCount > 0)
                {
                    if (trackCount == expectedTracks) score += 35;
                    else if (Math.Abs(trackCount - expectedTracks) <= 2) score += 10;
                    else score -= 20;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    best = item;
                }
            }

            if (best == null || bestScore < 35) return null;

            NormalizedAlbumMeta meta = new NormalizedAlbumMeta();
            meta.Source = "iTunes";
            meta.AlbumTitle = GetString(best, "collectionName") ?? album;
            meta.AlbumArtist = GetString(best, "artistName") ?? artist;
            meta.Year = ExtractFourDigitYear(GetString(best, "releaseDate"));
            meta.Genre = GetString(best, "primaryGenreName") ?? string.Empty;

            string artUrl = GetString(best, "artworkUrl100");
            if (!string.IsNullOrWhiteSpace(artUrl))
            {
                meta.CoverUrl = artUrl.Replace("100x100bb", "1000x1000bb");
            }

            if (fetchTracks)
            {
                long collectionId = GetLong(best, "collectionId");
                if (collectionId > 0)
                {
                    string lookupUrl = string.Format("https://itunes.apple.com/lookup?id={0}&entity=song&limit=200", collectionId);
                    string lookupJson = await GetStringSafeAsync(lookupUrl, ct);
                    if (!string.IsNullOrWhiteSpace(lookupJson))
                    {
                        Dictionary<string, object> lRoot = ser.Deserialize<Dictionary<string, object>>(lookupJson);
                        object[] lResults = GetArray(lRoot, "results");
                        int maxDisc = 1;
                        if (lResults != null)
                        {
                            for (int i = 0; i < lResults.Length; i++)
                            {
                                Dictionary<string, object> tr = lResults[i] as Dictionary<string, object>;
                                if (tr == null) continue;
                                if (!string.Equals(GetString(tr, "wrapperType"), "track", StringComparison.OrdinalIgnoreCase)) continue;

                                int discNum = (int)GetLong(tr, "discNumber");
                                if (discNum <= 0) discNum = 1;
                                if (discNum > maxDisc) maxDisc = discNum;

                                int trackNum = (int)GetLong(tr, "trackNumber");
                                string tTitle = GetString(tr, "trackName");
                                string tArtist = GetString(tr, "artistName");
                                if (string.IsNullOrWhiteSpace(tArtist)) tArtist = meta.AlbumArtist;

                                meta.Tracks.Add(new NormalizedTrackMeta
                                {
                                    DiscNumber = discNum,
                                    TrackNumber = trackNum > 0 ? trackNum : (meta.Tracks.Count + 1),
                                    Title = string.IsNullOrWhiteSpace(tTitle) ? ("Pista " + (meta.Tracks.Count + 1)) : tTitle.Trim(),
                                    Artist = tArtist.Trim()
                                });
                            }
                        }
                        meta.TotalDiscs = maxDisc;
                    }
                }
            }

            return meta;
        }

        private async Task<string> QueryItunesGenreFallbackAsync(
            string artist,
            string albumTitle,
            AlbumInfo album,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(artist) || string.Equals(artist, "Desconocido", StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }

            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = int.MaxValue;

                // 1. Try iTunes song search (artist + album or first track) -> picks most frequent matching genre
                string trackHint = (album != null && album.Tracks != null && album.Tracks.Count > 0 && !string.IsNullOrWhiteSpace(album.Tracks[0].Title))
                    ? CleanTrackTitle(album.Tracks[0].Title)
                    : albumTitle;

                string[] songTerms = new[]
                {
                    artist + " " + albumTitle,
                    artist + " " + trackHint
                };

                for (int q = 0; q < songTerms.Length; q++)
                {
                    if (string.IsNullOrWhiteSpace(songTerms[q])) continue;
                    string songUrl = "https://itunes.apple.com/search?term=" + Uri.EscapeDataString(songTerms[q]) + "&entity=song&limit=10";
                    string songJson = await GetStringSafeAsync(songUrl, ct);
                    if (string.IsNullOrWhiteSpace(songJson)) continue;

                    Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(songJson);
                    object[] results = GetArray(root, "results");
                    if (results == null || results.Length == 0) continue;

                    Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < results.Length; i++)
                    {
                        Dictionary<string, object> item = results[i] as Dictionary<string, object>;
                        if (item == null) continue;
                        string rArtist = GetString(item, "artistName");
                        string genre = GetString(item, "primaryGenreName");
                        if (!string.IsNullOrWhiteSpace(genre) && StringsLooselyMatch(artist, rArtist))
                        {
                            int cur;
                            counts.TryGetValue(genre, out cur);
                            counts[genre] = cur + 1;
                        }
                    }

                    string bestGenre = null;
                    int bestCount = 0;
                    foreach (KeyValuePair<string, int> kv in counts)
                    {
                        if (kv.Value > bestCount)
                        {
                            bestCount = kv.Value;
                            bestGenre = kv.Key;
                        }
                    }
                    if (!string.IsNullOrWhiteSpace(bestGenre))
                    {
                        return bestGenre;
                    }
                }

                // 2. Fallback to iTunes artist search
                string artistUrl = "https://itunes.apple.com/search?term=" + Uri.EscapeDataString(artist) + "&entity=musicArtist&limit=5";
                string artistJson = await GetStringSafeAsync(artistUrl, ct);
                if (!string.IsNullOrWhiteSpace(artistJson))
                {
                    Dictionary<string, object> aRoot = ser.Deserialize<Dictionary<string, object>>(artistJson);
                    object[] aResults = GetArray(aRoot, "results");
                    if (aResults != null)
                    {
                        for (int i = 0; i < aResults.Length; i++)
                        {
                            Dictionary<string, object> item = aResults[i] as Dictionary<string, object>;
                            if (item == null) continue;
                            string rArtist = GetString(item, "artistName");
                            string genre = GetString(item, "primaryGenreName");
                            if (!string.IsNullOrWhiteSpace(genre) && StringsLooselyMatch(artist, rArtist))
                            {
                                return genre;
                            }
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                if (ct.IsCancellationRequested) throw;
            }
            catch { }

            return string.Empty;
        }

        private static NormalizedTrackMeta MatchTrackForFile(
            string filePath,
            int index1Based,
            AlbumInfo album,
            NormalizedAlbumMeta meta)
        {
            string fileNameNoExt = Path.GetFileNameWithoutExtension(filePath) ?? string.Empty;
            int parsedNum = ExtractLeadingTrackNumber(fileNameNoExt);
            int targetNum = parsedNum > 0 ? parsedNum : index1Based;

            // 1. Exact position match when track counts align
            if (meta.Tracks != null && meta.Tracks.Count > 0)
            {
                if (targetNum >= 1 && targetNum <= meta.Tracks.Count && meta.TotalDiscs == 1)
                {
                    // Also check if another track has matching TrackNumber
                    for (int i = 0; i < meta.Tracks.Count; i++)
                    {
                        if (meta.Tracks[i].TrackNumber == targetNum)
                        {
                            return meta.Tracks[i];
                        }
                    }
                    return meta.Tracks[targetNum - 1];
                }

                // Multi-disc or mismatched count: index sequentially if counts match
                if (index1Based >= 1 && index1Based <= meta.Tracks.Count)
                {
                    return meta.Tracks[index1Based - 1];
                }

                // Fuzzy title match
                string strippedFileTitle = StripLeadingTrackNumber(fileNameNoExt);
                for (int i = 0; i < meta.Tracks.Count; i++)
                {
                    if (StringsLooselyMatch(strippedFileTitle, meta.Tracks[i].Title))
                    {
                        return meta.Tracks[i];
                    }
                }
            }

            // 2. Fallback to AlbumInfo TrackItem
            string fallbackTitle = CleanTrackTitle(StripLeadingTrackNumber(fileNameNoExt));
            string fallbackArtist = meta.AlbumArtist;
            if (album != null && album.Tracks != null && index1Based >= 1 && index1Based <= album.Tracks.Count)
            {
                TrackItem ti = album.Tracks[index1Based - 1];
                if (!string.IsNullOrWhiteSpace(ti.Title)) fallbackTitle = CleanTrackTitle(ti.Title);
                if (!string.IsNullOrWhiteSpace(ti.Artist)) fallbackArtist = ti.Artist.Trim();
            }

            return new NormalizedTrackMeta
            {
                DiscNumber = 1,
                TrackNumber = targetNum,
                Title = fallbackTitle,
                Artist = string.IsNullOrWhiteSpace(fallbackArtist) ? meta.AlbumArtist : fallbackArtist
            };
        }

        private static async Task ApplyCleanId3TagsAsync(
            string ffmpegExe,
            string mp3Path,
            string coverPath,
            string title,
            string artist,
            string album,
            string albumArtist,
            string track,
            string disc,
            string year,
            string genre,
            CancellationToken ct)
        {
            string dir = Path.GetDirectoryName(mp3Path);
            string tmpPath = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp.mp3");

            StringBuilder args = new StringBuilder();
            args.Append("-y -v error ");
            args.AppendFormat("-i \"{0}\" ", EscapeCmdArg(mp3Path));

            if (!string.IsNullOrEmpty(coverPath) && File.Exists(coverPath))
            {
                args.AppendFormat("-i \"{0}\" ", EscapeCmdArg(coverPath));
                args.Append("-map 0:a -map 1:v -c:a copy -c:v mjpeg ");
                args.Append("-metadata:s:v title=\"Album cover\" -disposition:v attached_pic ");
            }
            else
            {
                args.Append("-map 0:a -c:a copy ");
            }

            // Strip ALL existing tags, comments, URLs, descriptions, etc. and write clean ID3v2.3
            args.Append("-id3v2_version 3 -map_metadata -1 ");
            args.AppendFormat("-metadata title=\"{0}\" ", EscapeCmdArg(title));
            args.AppendFormat("-metadata artist=\"{0}\" ", EscapeCmdArg(artist));
            args.AppendFormat("-metadata album=\"{0}\" ", EscapeCmdArg(album));
            args.AppendFormat("-metadata album_artist=\"{0}\" ", EscapeCmdArg(albumArtist));
            args.AppendFormat("-metadata track=\"{0}\" ", EscapeCmdArg(track));
            args.AppendFormat("-metadata disc=\"{0}\" ", EscapeCmdArg(disc));

            if (!string.IsNullOrWhiteSpace(year))
            {
                args.AppendFormat("-metadata date=\"{0}\" ", EscapeCmdArg(year));
            }
            if (!string.IsNullOrWhiteSpace(genre))
            {
                args.AppendFormat("-metadata genre=\"{0}\" ", EscapeCmdArg(genre));
            }

            args.AppendFormat("\"{0}\"", EscapeCmdArg(tmpPath));

            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = ffmpegExe,
                Arguments = args.ToString(),
                UseShellExecute = false,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardErrorEncoding = Encoding.UTF8
            };

            try
            {
                using (Process proc = new Process { StartInfo = psi })
                {
                    if (!proc.Start())
                    {
                        throw new InvalidOperationException("No se pudo iniciar ffmpeg.exe para etiquetar.");
                    }

                    CancellationTokenRegistration reg = ct.Register(delegate
                    {
                        try { if (!proc.HasExited) proc.Kill(); } catch { }
                    });

                    Task<string> errTask = proc.StandardError.ReadToEndAsync();
                    await Task.Run(delegate { proc.WaitForExit(); });
                    string err = await errTask;
                    reg.Dispose();

                    ct.ThrowIfCancellationRequested();

                    if (proc.ExitCode == 0 && File.Exists(tmpPath) && new FileInfo(tmpPath).Length > 0)
                    {
                        File.Delete(mp3Path);
                        File.Move(tmpPath, mp3Path);
                    }
                    else
                    {
                        throw new InvalidOperationException("ffmpeg falló al etiquetar: " + err);
                    }
                }
            }
            finally
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
            }
        }

        private static async Task TryDownloadCoverAsync(string coverUrl, string destCoverPath, string ffmpegExe, CancellationToken ct)
        {
            string rawPath = destCoverPath + ".raw";
            try
            {
                using (HttpResponseMessage resp = await Http.GetAsync(coverUrl, ct))
                {
                    if (!resp.IsSuccessStatusCode) return;
                    byte[] data = await resp.Content.ReadAsByteArrayAsync();
                    if (data == null || data.Length == 0) return;
                    File.WriteAllBytes(rawPath, data);
                }

                // Crop/convert to square JPG via ffmpeg
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = ffmpegExe,
                    Arguments = string.Format("-y -v error -i \"{0}\" -vf \"crop='min(iw,ih)':'min(iw,ih)'\" -q:v 2 \"{1}\"",
                        EscapeCmdArg(rawPath), EscapeCmdArg(destCoverPath)),
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (Process proc = Process.Start(psi))
                {
                    if (proc != null)
                    {
                        await Task.Run(delegate { proc.WaitForExit(); });
                    }
                }
            }
            catch { }
            finally
            {
                try { if (File.Exists(rawPath)) File.Delete(rawPath); } catch { }
            }
        }

        private static async Task<string> GetStringSafeAsync(string url, CancellationToken ct)
        {
            try
            {
                using (HttpResponseMessage resp = await Http.GetAsync(url, ct))
                {
                    if (!resp.IsSuccessStatusCode) return null;
                    return await resp.Content.ReadAsStringAsync();
                }
            }
            catch (OperationCanceledException)
            {
                if (ct.IsCancellationRequested) throw;
                return null;
            }
        }

        private static string ResolveFfmpegExe(string ffmpegDir)
        {
            if (!string.IsNullOrWhiteSpace(ffmpegDir))
            {
                string candidate = Path.Combine(ffmpegDir, "ffmpeg.exe");
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }

        private static string ExtractMbArtistCredit(Dictionary<string, object> obj)
        {
            object[] credits = GetArray(obj, "artist-credit");
            if (credits == null || credits.Length == 0) return string.Empty;

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < credits.Length; i++)
            {
                Dictionary<string, object> c = credits[i] as Dictionary<string, object>;
                if (c == null) continue;
                string name = GetString(c, "name");
                if (string.IsNullOrWhiteSpace(name))
                {
                    Dictionary<string, object> artist = GetDict(c, "artist");
                    if (artist != null) name = GetString(artist, "name");
                }
                if (!string.IsNullOrWhiteSpace(name)) sb.Append(name);
                string joinPhrase = GetString(c, "joinphrase");
                if (!string.IsNullOrEmpty(joinPhrase)) sb.Append(joinPhrase);
            }
            return sb.ToString().Trim();
        }

        private static string ExtractMbGenre(Dictionary<string, object> release, Dictionary<string, object> releaseGroup)
        {
            string g = PickTopGenreOrTag(GetArray(release, "genres"));
            if (!string.IsNullOrWhiteSpace(g)) return FormatGenre(g);

            if (releaseGroup != null)
            {
                g = PickTopGenreOrTag(GetArray(releaseGroup, "genres"));
                if (!string.IsNullOrWhiteSpace(g)) return FormatGenre(g);
            }

            g = PickTopGenreOrTag(GetArray(release, "tags"));
            if (!string.IsNullOrWhiteSpace(g)) return FormatGenre(g);

            if (releaseGroup != null)
            {
                g = PickTopGenreOrTag(GetArray(releaseGroup, "tags"));
                if (!string.IsNullOrWhiteSpace(g)) return FormatGenre(g);
            }

            return string.Empty;
        }

        private static string PickTopGenreOrTag(object[] items)
        {
            if (items == null || items.Length == 0) return null;
            string bestName = null;
            long bestCount = long.MinValue;
            for (int i = 0; i < items.Length; i++)
            {
                Dictionary<string, object> item = items[i] as Dictionary<string, object>;
                if (item == null) continue;
                string name = GetString(item, "name");
                if (string.IsNullOrWhiteSpace(name)) continue;
                long count = GetLong(item, "count");
                if (count > bestCount)
                {
                    bestCount = count;
                    bestName = name;
                }
            }
            return bestName;
        }

        private static string FormatGenre(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            TextInfo ti = CultureInfo.InvariantCulture.TextInfo;
            return ti.ToTitleCase(raw.Trim().ToLowerInvariant());
        }

        private static string CleanQueryTerm(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            string s = text.Trim();
            s = Regex.Replace(s, @"\s*[\(\[]\s*(?:deluxe|expanded|remaster(?:ed)?|explicit|edition|version|bonus|anniversary)[^\)\]]*[\)\]]", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\s*-\s*Topic$", "", RegexOptions.IgnoreCase);
            return s.Trim();
        }

        private static string CleanTrackTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return "Pista sin título";
            string s = title.Trim();
            s = Regex.Replace(s, @"\s*[\(\[]\s*(?:official\s*(?:video|audio|music\s*video|lyric\s*video)|lyrics?|audio|hd|4k)[^\)\]]*[\)\]]", "", RegexOptions.IgnoreCase);
            return s.Trim();
        }

        private static int ExtractLeadingTrackNumber(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return 0;
            Match m = Regex.Match(fileName, @"^(\d{1,3})\s*[-._\s]");
            int n;
            if (m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
            {
                return n;
            }
            return 0;
        }

        private static string StripLeadingTrackNumber(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return string.Empty;
            return Regex.Replace(fileName, @"^\d{1,3}\s*[-._\s]+\s*", "").Trim();
        }

        private static int CompareMp3FilesByTrackNumber(string a, string b)
        {
            int na = ExtractLeadingTrackNumber(Path.GetFileNameWithoutExtension(a));
            int nb = ExtractLeadingTrackNumber(Path.GetFileNameWithoutExtension(b));
            if (na > 0 && nb > 0 && na != nb) return na.CompareTo(nb);
            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private static string ExtractFourDigitYear(params string[] candidates)
        {
            if (candidates == null) return string.Empty;
            for (int i = 0; i < candidates.Length; i++)
            {
                string c = candidates[i];
                if (string.IsNullOrWhiteSpace(c)) continue;
                Match m = Regex.Match(c, @"\b(19\d{2}|20\d{2})\b");
                if (m.Success) return m.Groups[1].Value;
            }
            return string.Empty;
        }

        private static bool StringsLooselyMatch(string a, string b)
        {
            string na = NormalizeForCompare(a);
            string nb = NormalizeForCompare(b);
            if (string.IsNullOrEmpty(na) || string.IsNullOrEmpty(nb)) return false;
            return na == nb || na.Contains(nb) || nb.Contains(na);
        }

        private static string NormalizeForCompare(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return string.Empty;
            string formD = s.Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < formD.Length; i++)
            {
                UnicodeCategory uc = CharUnicodeInfo.GetUnicodeCategory(formD[i]);
                if (uc != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(formD[i]))
                {
                    sb.Append(char.ToLowerInvariant(formD[i]));
                }
            }
            return sb.ToString();
        }

        private static string EscapeLucene(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static string EscapeCmdArg(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("\r", " ").Replace("\n", " ").Replace("\"", "\\\"");
        }

        private static string GetString(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                return Convert.ToString(val, CultureInfo.InvariantCulture);
            }
            return null;
        }

        private static long GetLong(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                long r;
                if (long.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), out r)) return r;
            }
            return 0;
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val))
            {
                return val as Dictionary<string, object>;
            }
            return null;
        }

        private static object[] GetArray(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val))
            {
                object[] arr = val as object[];
                if (arr != null) return arr;
                System.Collections.ArrayList list = val as System.Collections.ArrayList;
                if (list != null) return list.ToArray();
            }
            return null;
        }
    }
}
