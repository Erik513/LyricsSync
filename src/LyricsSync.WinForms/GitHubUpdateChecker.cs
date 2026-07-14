using System;
using System.Configuration;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading.Tasks;

namespace LyricsSync.WinForms
{
    internal static class GitHubUpdateChecker
    {
        private const string EnabledKey = "LyricsSync.UpdateCheck.Enabled";
        private const string RepositoryKey = "LyricsSync.UpdateCheck.GitHubRepository";

        public static bool IsConfigured
        {
            get
            {
                return IsEnabled() && !string.IsNullOrWhiteSpace(GetRepository());
            }
        }

        public static Task<UpdateCheckResult> CheckAsync()
        {
            return Task.Run(() =>
            {
                if (!IsConfigured)
                {
                    return UpdateCheckResult.NotConfigured();
                }

                var repository = GetRepository();
                var currentVersion = GetCurrentVersion();
                var release = ReadLatestRelease(repository);
                if (release == null || string.IsNullOrWhiteSpace(release.TagName))
                {
                    return UpdateCheckResult.NoUpdate();
                }

                Version latestVersion;
                if (!TryParseVersion(release.TagName, out latestVersion))
                {
                    return UpdateCheckResult.NoUpdate();
                }

                return latestVersion > currentVersion
                    ? UpdateCheckResult.UpdateAvailable(latestVersion, release.HtmlUrl)
                    : UpdateCheckResult.NoUpdate();
            });
        }

        public static void OpenRelease(UpdateCheckResult result)
        {
            if (result == null || string.IsNullOrWhiteSpace(result.ReleaseUrl))
            {
                return;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = result.ReleaseUrl,
                UseShellExecute = true
            });
        }

        private static bool IsEnabled()
        {
            var value = ConfigurationManager.AppSettings[EnabledKey];
            bool enabled;
            return string.IsNullOrWhiteSpace(value) || !bool.TryParse(value, out enabled) || enabled;
        }

        private static string GetRepository()
        {
            return (ConfigurationManager.AppSettings[RepositoryKey] ?? string.Empty).Trim();
        }

        private static Version GetCurrentVersion()
        {
            var version = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0, 0);
            return new Version(
                Math.Max(0, version.Major),
                Math.Max(0, version.Minor),
                Math.Max(0, version.Build),
                Math.Max(0, version.Revision));
        }

        private static GitHubReleaseDto ReadLatestRelease(string repository)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

            var request = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + repository + "/releases/latest");
            request.Method = "GET";
            request.Accept = "application/vnd.github+json";
            request.UserAgent = "LyricsSync/" + GetCurrentVersion();
            request.Timeout = 5000;

            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            {
                if (stream == null)
                {
                    return null;
                }

                var serializer = new DataContractJsonSerializer(typeof(GitHubReleaseDto));
                return serializer.ReadObject(stream) as GitHubReleaseDto;
            }
        }

        private static bool TryParseVersion(string tagName, out Version version)
        {
            var normalized = (tagName ?? string.Empty).Trim();
            if (normalized.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            {
                normalized = normalized.Substring(1);
            }

            var suffixStart = normalized.IndexOfAny(new[] { '-', '+' });
            if (suffixStart >= 0)
            {
                normalized = normalized.Substring(0, suffixStart);
            }

            return Version.TryParse(normalized, out version);
        }

        [DataContract]
        private sealed class GitHubReleaseDto
        {
            [DataMember(Name = "tag_name")]
            public string TagName { get; set; }

            [DataMember(Name = "html_url")]
            public string HtmlUrl { get; set; }
        }
    }

    internal sealed class UpdateCheckResult
    {
        private UpdateCheckResult()
        {
        }

        public bool IsUpdateAvailable { get; private set; }

        public Version LatestVersion { get; private set; }

        public string ReleaseUrl { get; private set; }

        public static UpdateCheckResult NotConfigured()
        {
            return new UpdateCheckResult();
        }

        public static UpdateCheckResult NoUpdate()
        {
            return new UpdateCheckResult();
        }

        public static UpdateCheckResult UpdateAvailable(Version latestVersion, string releaseUrl)
        {
            return new UpdateCheckResult
            {
                IsUpdateAvailable = true,
                LatestVersion = latestVersion,
                ReleaseUrl = releaseUrl
            };
        }
    }
}
