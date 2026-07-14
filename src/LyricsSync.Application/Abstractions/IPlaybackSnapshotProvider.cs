using System.Threading;
using System.Threading.Tasks;
using LyricsSync.Application.Models;

namespace LyricsSync.Application.Abstractions
{
    public interface IPlaybackSnapshotProvider
    {
        Task<PlaybackSnapshot> GetSnapshotAsync(CancellationToken cancellationToken);
    }
}
