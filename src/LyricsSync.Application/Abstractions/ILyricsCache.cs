using System.Threading;
using System.Threading.Tasks;
using LyricsSync.Application.Models;

namespace LyricsSync.Application.Abstractions
{
    public interface ILyricsCache
    {
        Task<LyricsDocument> GetAsync(TrackIdentity track, CancellationToken cancellationToken);

        Task SaveAsync(LyricsDocument document, CancellationToken cancellationToken);
    }
}
