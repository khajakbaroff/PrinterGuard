using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using PrinterGuard.Models;

namespace PrinterGuard.Services
{
    public class UpdateAndPromoService
    {
        public const string CurrentVersion = "2.0.0";
        public const string DefaultPromoGistRawUrl = "https://gist.githubusercontent.com/khajakbaroff/1405207e0af8fd50c795dcb0e64c54a5/raw/printerguard-promo.json";
        public const string ReleasesLatestApiUrl = "https://api.github.com/repos/khajakbaroff/PrinterGuard/releases/latest";
        public const string ReleasesPageUrl = "https://github.com/khajakbaroff/PrinterGuard/releases";

        private readonly StorageService _storage;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();

        public UpdateAndPromoService(StorageService storage)
        {
            _storage = storage;
        }

        public async Task<PromoBannerData> FetchPromoAsync()
        {
            var cached = _storage.LoadCachedPromo();
            string url = !string.IsNullOrWhiteSpace(_storage.Settings.RemotePromoUrl)
                ? _storage.Settings.RemotePromoUrl.Trim()
                : DefaultPromoGistRawUrl;

            try
            {
                using (var client = CreateHttpClient(5))
                {
                    // Cache-busting query ensures latest Gist edits appear promptly
                    string reqUrl = url + (url.Contains("?") ? "&" : "?") + "t=" + DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    string raw = await client.GetStringAsync(reqUrl).ConfigureAwait(false);
                    var parsed = _json.Deserialize<PromoBannerData>(raw);
                    if (parsed != null && !string.IsNullOrWhiteSpace(parsed.Title))
                    {
                        _storage.SaveCachedPromo(parsed);
                        return parsed;
                    }
                }
            }
            catch
            {
                // Network offline or unreachable -> use cached / built-in fallback silently
            }

            return cached;
        }

        public async Task<UpdateCheckResult> CheckForUpdatesAsync()
        {
            var res = new UpdateCheckResult { CurrentVersion = CurrentVersion };
            try
            {
                using (var client = CreateHttpClient(8))
                {
                    string raw = await client.GetStringAsync(ReleasesLatestApiUrl).ConfigureAwait(false);
                    var dict = _json.Deserialize<Dictionary<string, object>>(raw);
                    if (dict == null || !dict.ContainsKey("tag_name"))
                    {
                        res.Message = "Yangilanish ma'lumotini o'qib bo'lmadi.";
                        return res;
                    }

                    string tag = Convert.ToString(dict["tag_name"]) ?? "";
                    string htmlUrl = dict.ContainsKey("html_url") ? Convert.ToString(dict["html_url"]) : ReleasesPageUrl;

                    Version latestVer = ParseVersion(tag);
                    Version currentVer = ParseVersion(CurrentVersion);

                    res.Success = true;
                    res.LatestVersion = tag.TrimStart('v', 'V');
                    res.ReleaseUrl = IsSafeWebUrl(htmlUrl) ? htmlUrl : ReleasesPageUrl;
                    res.UpdateAvailable = latestVer > currentVer;
                    res.Message = res.UpdateAvailable
                        ? string.Format("Yangi versiya mavjud: v{0} (Sizda: v{1}).", res.LatestVersion, CurrentVersion)
                        : string.Format("Sizda eng so'nggi versiya (v{0}) o'rnatilgan.", CurrentVersion);
                    return res;
                }
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.Message = "Yangilanishni tekshirib bo'lmadi (internet yoki GitHub aloqasi yo'q): " + ex.Message;
                return res;
            }
        }

        public static bool IsSafeWebUrl(string url)
        {
            Uri uri;
            return !string.IsNullOrWhiteSpace(url)
                && Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri)
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }

        public static void OpenSafeUrl(string url)
        {
            if (IsSafeWebUrl(url))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = url.Trim(),
                    UseShellExecute = true
                });
            }
        }

        private static HttpClient CreateHttpClient(int timeoutSeconds)
        {
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(timeoutSeconds) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("PrinterGuard/" + CurrentVersion);
            return client;
        }

        private static Version ParseVersion(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return new Version(0, 0, 0);
            var m = Regex.Match(raw, @"(\d+)\.(\d+)(?:\.(\d+))?");
            if (!m.Success) return new Version(0, 0, 0);
            int major = int.Parse(m.Groups[1].Value);
            int minor = int.Parse(m.Groups[2].Value);
            int build = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
            return new Version(major, minor, build);
        }
    }
}
