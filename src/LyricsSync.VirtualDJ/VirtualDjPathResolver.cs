using System;
using System.Collections.Generic;
using System.IO;

namespace LyricsSync.VirtualDJ
{
    public static class VirtualDjPathResolver
    {
        public static string FindDefaultVirtualDjRoot()
        {
            foreach (var path in GetCandidateRoots())
            {
                if (Directory.Exists(Path.Combine(path, "History")))
                {
                    return path;
                }
            }

            return string.Empty;
        }

        private static IEnumerable<string> GetCandidateRoots()
        {
            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

            yield return Path.Combine(localAppData, "VirtualDJ");
            yield return Path.Combine(documents, "VirtualDJ");
            yield return Path.Combine(userProfile, "OneDrive", "Documents", "VirtualDJ");
        }
    }
}
