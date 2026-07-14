using System;
using System.IO;
using System.Text;
using LyricsSync.VirtualDJ;
using Xunit;

namespace LyricsSync.Tests
{
    public sealed class VirtualDjAdapterTests
    {
        [Fact]
        public void BridgeReader_PrefersPositionRatioForLoopAndSeekAccuracy()
        {
            var directory = CreateTempDirectory();
            try
            {
                var statePath = Path.Combine(directory, "state.json");
                File.WriteAllText(
                    statePath,
                    CreateStateJson(CurrentUnixMilliseconds(), 0.5, 1000, 200),
                    Encoding.UTF8);

                var snapshot = new VirtualDjBridgeStateReader(statePath).TryReadSnapshot();

                Assert.NotNull(snapshot);
                Assert.Single(snapshot.Decks);
                Assert.Equal(TimeSpan.FromSeconds(100), snapshot.Decks[0].Position);
                Assert.True(snapshot.Decks[0].IsPlaying);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void BridgeReader_RejectsStaleStateFile()
        {
            var directory = CreateTempDirectory();
            try
            {
                var statePath = Path.Combine(directory, "state.json");
                File.WriteAllText(
                    statePath,
                    CreateStateJson(CurrentUnixMilliseconds() - 10000, 0.5, 1000, 200),
                    Encoding.UTF8);

                Assert.Null(new VirtualDjBridgeStateReader(statePath).TryReadSnapshot());
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void DeckCountResolver_ReadsFourDeckSettingFromXml()
        {
            var directory = CreateTempDirectory();
            try
            {
                File.WriteAllText(
                    Path.Combine(directory, "settings.xml"),
                    "<settings><VDJScriptGlobalVariables>$4decks=1</VDJScriptGlobalVariables></settings>",
                    Encoding.UTF8);

                Assert.Equal(4, new VirtualDjDeckCountResolver().Resolve(directory));
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static string CreateStateJson(
            long generatedAt,
            double positionRatio,
            double positionMs,
            double durationSeconds)
        {
            return "{" +
                   "\"version\":1," +
                   "\"generatedAtUnixMs\":" + generatedAt + "," +
                   "\"activeDeck\":1," +
                   "\"defaultDeck\":1," +
                   "\"deckCount\":1," +
                   "\"decks\":[{" +
                   "\"deck\":1," +
                   "\"artist\":\"Artist\"," +
                   "\"title\":\"Song\"," +
                   "\"album\":\"Album\"," +
                   "\"filepath\":\"\"," +
                   "\"positionMs\":" + positionMs.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," +
                   "\"positionRatio\":" + positionRatio.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," +
                   "\"durationSeconds\":" + durationSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," +
                   "\"volume\":1," +
                   "\"isPlaying\":true," +
                   "\"isLooping\":false}]}";
        }

        private static long CurrentUnixMilliseconds()
        {
            var epoch = new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero);
            return (long)(DateTimeOffset.UtcNow - epoch).TotalMilliseconds;
        }

        private static string CreateTempDirectory()
        {
            var path = Path.Combine(Path.GetTempPath(), "LyricsSync.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }
    }
}
