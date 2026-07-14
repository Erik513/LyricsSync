using System;

namespace LyricsSync.Application.Models
{
    public sealed class LyricsLine
    {
        public int Index { get; set; }

        public TimeSpan Start { get; set; }

        public string Text { get; set; }

        public LyricsLine()
        {
            Text = string.Empty;
        }
    }
}
