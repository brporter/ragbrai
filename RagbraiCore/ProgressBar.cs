using System.Diagnostics;
using System.Text;

namespace RagbraiCore;

/// <summary>
/// A single-line, redraw-in-place console progress bar with status counters.
/// Falls back to periodic line output when stdout is redirected (not a TTY).
/// </summary>
public sealed class ProgressBar : IDisposable
{
    private readonly long _total;
    private readonly bool _interactive;
    private readonly Stopwatch _elapsed = Stopwatch.StartNew();
    private readonly Stopwatch _sinceDraw = Stopwatch.StartNew();
    private int _lastLineLength;
    private bool _firstDraw = true;

    public ProgressBar(long total)
    {
        _total = Math.Max(total, 0);
        // Interactive only when we own the terminal and it isn't redirected.
        _interactive = !Console.IsOutputRedirected;
        if (_interactive)
        {
            try { Console.CursorVisible = false; } catch { /* not a real console */ }
        }
    }

    /// <summary>Redraw the bar. Throttled so we don't thrash the terminal.</summary>
    public void Report(long done, long copied, long skipped, string current)
    {
        // Throttle to ~20 fps except for the very first and final frames.
        if (!_firstDraw && done < _total && _sinceDraw.ElapsedMilliseconds < 50)
            return;
        _firstDraw = false;
        _sinceDraw.Restart();

        double frac = _total == 0 ? 1.0 : Math.Clamp((double)done / _total, 0, 1);
        int pct = (int)Math.Round(frac * 100);

        if (!_interactive)
        {
            // Non-TTY: emit an occasional plain status line.
            Console.WriteLine($"[{pct,3}%] {done}/{_total}  copied={copied} skipped={skipped}");
            return;
        }

        int width = SafeWidth();
        const int barWidth = 28;
        int filled = (int)Math.Round(frac * barWidth);
        var bar = new string('#', filled) + new string('-', barWidth - filled);

        double rate = _elapsed.Elapsed.TotalSeconds > 0 ? done / _elapsed.Elapsed.TotalSeconds : 0;
        string eta = "--:--";
        if (rate > 0 && done < _total)
            eta = FormatTime(TimeSpan.FromSeconds((_total - done) / rate));

        // Build the fixed-width status prefix, then fill remaining width with
        // the (truncated) current file name.
        var sb = new StringBuilder();
        sb.Append('[').Append(bar).Append("] ");
        sb.Append($"{pct,3}% ");
        sb.Append($"{done}/{_total} ");
        sb.Append($"| copied {copied} skipped {skipped} ");
        sb.Append($"| ETA {eta} ");

        int remaining = width - sb.Length - 1;
        if (remaining > 4 && current.Length > 0)
        {
            sb.Append("| ");
            var name = current;
            int avail = remaining - 2;
            if (name.Length > avail) name = "…" + name[^(avail - 1)..];
            sb.Append(name);
        }

        var line = sb.ToString();
        if (line.Length > width) line = line[..width];

        // Pad to erase leftovers from a previous, longer line.
        int pad = _lastLineLength - line.Length;
        Console.Write('\r');
        Console.Write(line);
        if (pad > 0) Console.Write(new string(' ', pad));
        _lastLineLength = line.Length;
    }

    /// <summary>Print a message above the progress line without corrupting it.</summary>
    public void WriteLineAbove(string message)
    {
        if (_interactive)
        {
            Console.Write('\r');
            if (_lastLineLength > 0) Console.Write(new string(' ', _lastLineLength));
            Console.Write('\r');
            _lastLineLength = 0;
            _firstDraw = true;
        }
        Console.WriteLine(message);
    }

    public TimeSpan Elapsed => _elapsed.Elapsed;

    private static int SafeWidth()
    {
        try
        {
            int w = Console.WindowWidth;
            return w > 20 ? w : 80;
        }
        catch { return 80; }
    }

    private static string FormatTime(TimeSpan t)
    {
        if (t.TotalHours >= 1) return $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}";
        return $"{t.Minutes:00}:{t.Seconds:00}";
    }

    public void Dispose()
    {
        if (_interactive)
        {
            Console.Write('\n');
            try { Console.CursorVisible = true; } catch { }
        }
    }
}
