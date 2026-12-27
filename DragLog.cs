using System;
using System.Globalization;
using System.IO;
using Godot;

namespace BankGrid;

/// <summary>
/// A trace of what the free grid does while items are dragged, to find faults with: written to drag-debug.log in the
/// mod's folder, only when settings.json has "DebugLog": true. Started again with every game start, and it stops by
/// itself when it is large.
/// </summary>
static class DragLog
{
    const long MaxChars = 8_000_000;
    static StreamWriter? s_out;
    static string? s_lastState;
    static long s_written;
    static ulong s_start;

    public static bool On => s_out != null;

    public static void Start(string file, Action<string> log)
    {
        try
        {
            s_out = new StreamWriter(file, false);
            s_start = Time.GetTicksMsec();
            Write("Bank Grid drag log, started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            log("Writing the drag debug log to " + file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            s_out = null;
            log("The drag debug log could not be started: " + e.Message);
        }
    }

    /// <summary>A line, with the time since the start and the frame number.</summary>
    public static void Line(FormattableString text) { if (s_out != null) Write(text.ToString(CultureInfo.InvariantCulture)); }

    static void Write(string text)
    {
        if (s_out == null) return;
        string line = string.Create(CultureInfo.InvariantCulture, $"{(Time.GetTicksMsec() - s_start) / 1000.0,9:F3} f{Engine.GetProcessFrames(),-7} {text}");
        try
        {
            s_out.WriteLine(line);
            s_written += line.Length + 2;
            if (s_written < MaxChars) return;
            s_out.WriteLine("(the log is full: stopped)");
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException) { }
        Stop();
    }

    /// <summary>The state of the grid: a line only when it differs from the last one.</summary>
    public static void State(FormattableString state)
    {
        if (s_out == null) return;
        string text = state.ToString(CultureInfo.InvariantCulture);
        if (text == s_lastState) return;
        s_lastState = text;
        Write(text);
    }

    public static void Flush()
    {
        try { s_out?.Flush(); }
        catch (Exception e) when (e is IOException or ObjectDisposedException) { Stop(); }
    }

    static void Stop()
    {
        try { s_out?.Dispose(); } catch (Exception e) when (e is IOException or ObjectDisposedException) { }
        s_out = null;
    }
}
