using System.Threading;
using System.Threading.Tasks;
using LyricsSync.Application.Models;

namespace LyricsSync.Application.Abstractions
{
    public interface ILyricsProvider
    {
        Task<LyricsDocument> FindLyricsAsync(TrackIdentity track, CancellationToken cancellationToken);
    }

    public interface ICacheBypassLyricsProvider : ILyricsProvider
    {
        Task<LyricsDocument> FindLyricsIgnoringCacheAsync(TrackIdentity track, CancellationToken cancellationToken);
    }
}
