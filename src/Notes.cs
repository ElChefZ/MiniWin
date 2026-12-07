using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace MiniWin;

public sealed class TodoItem
{
    public string Text { get; set; } = "";
    public bool Done { get; set; }
    /// <summary>Combined date and time ("2026-12-25T14:30"); empty = no date.</summary>
    public string Due { get; set; } = "";
    /// <summary>true = shows a notice on screen (with sound) when the date comes.</summary>
    public bool Alarm { get; set; }
    /// <summary>true = this date's alarm has already rung (doesn't ring again when MiniWin reopens).</summary>
    public bool Fired { get; set; }

    [System.Web.Script.Serialization.ScriptIgnore]
    public DateTime? DueTime =>
        DateTime.TryParseExact(Due, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null;

    public void SetDue(DateTime? when)
    {
        Due = when == null ? "" : when.Value.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
        Alarm = when != null; Fired = false;
    }
}

/// <summary>Quick to-dos and notes for the panel. Kept only on this PC, in %APPDATA%\MiniWin\notes.json.</summary>
public sealed class Notes
{
    public const int Max = 50, MaxLength = 2000;
    public List<TodoItem> Todos { get; set; } = new();
    public List<string> Items { get; set; } = new();

    static string FilePath => Path.Combine(Config.Dir, "notes.json");

    public static Notes Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var n = Json.Read<Notes>(File.ReadAllText(FilePath));
                if (n != null) { n.Todos ??= new(); n.Items ??= new(); return n; }
            }
        }
        catch (Exception e) { Log.Write("notes: " + e.Message); }
        return new Notes();
    }

    public void Save()
    {
        try { File.WriteAllText(FilePath, Json.Write(this, true)); }
        catch (Exception e) { Log.Write("notes: " + e.Message); }
    }

    static string Clean(string t)
    {
        t = (t ?? "").Trim();
        return t.Length > MaxLength ? t.Substring(0, MaxLength) : t;
    }

    public TodoItem? AddTodo(string text)
    {
        text = Clean(text);
        if (text.Length == 0 || Todos.Count >= Max) return null;
        var t = new TodoItem { Text = text };
        Todos.Add(t); Save();
        return t;
    }

    static TimeSpan? ParseTime(string t)
    {
        var m = Regex.Match(t.Trim(), @"^(?:às|as|at|a las)?\s*(\d{1,2})(?:\s*[:h]\s*(\d{2})?)?\s*(am|pm)?$");
        if (!m.Success) return null;
        int h = int.Parse(m.Groups[1].Value), min = m.Groups[2].Success && m.Groups[2].Value.Length > 0 ? int.Parse(m.Groups[2].Value) : 0;
        if (m.Groups[3].Value == "pm" && h < 12) h += 12;
        if (m.Groups[3].Value == "am" && h == 12) h = 0;
        return h > 23 || min > 59 ? (TimeSpan?)null : new TimeSpan(h, min, 0);
    }

    /// <summary>
    /// Understands what the person typed as a date/time: "14:30", "9h", "amanhã 9h", "25/12", "25/12 14:30", "+30m", "+2h", "+1d".
    /// Time only = today (or tomorrow if it has passed). Date only = 9 in the morning.
    /// </summary>
    public static bool ParseWhen(string? input, DateTime now, CultureInfo ci, out DateTime when)
    {
        when = default;
        string t = (input ?? "").Trim().ToLowerInvariant();
        if (t.Length == 0) return false;
        var rel = Regex.Match(t, @"^\+\s*(\d{1,4})\s*(min|m|h|d)$");
        if (rel.Success)
        {
            int n = int.Parse(rel.Groups[1].Value);
            when = rel.Groups[2].Value == "h" ? now.AddHours(n) : rel.Groups[2].Value == "d" ? now.AddDays(n) : now.AddMinutes(n);
            when = new DateTime(when.Year, when.Month, when.Day, when.Hour, when.Minute, 0);
            return true;
        }
        DateTime? day = null;
        foreach (var (word, add) in new[] { ("depois de amanhã", 2), ("amanhã", 1), ("amanha", 1), ("tomorrow", 1), ("mañana", 1), ("manana", 1), ("hoje", 0), ("today", 0), ("hoy", 0) })
            if (t.StartsWith(word, StringComparison.Ordinal)) { day = now.Date.AddDays(add); t = t.Substring(word.Length).Trim(); break; }
        TimeSpan? time = t.Length > 0 ? ParseTime(t) : null;
        if (t.Length > 0 && time == null)
        {
            if (day != null) return false;
            // "25/12", "25/12/2026", "25/12 14:30", "25/12 14h"
            if (t.Contains(":") && DateTime.TryParse(t, ci, DateTimeStyles.None, out var exact)) { when = exact; return true; }
            int sp = t.IndexOf(' ');
            if (sp > 0 && ParseTime(t.Substring(sp + 1)) is TimeSpan tail && DateTime.TryParse(t.Substring(0, sp), ci, DateTimeStyles.None, out var d1)) { when = d1.Date + tail; return true; }
            if (!DateTime.TryParse(t, ci, DateTimeStyles.None, out var full)) return false;
            when = t.Contains(":") ? full : full.Date.AddHours(9);
            return true;
        }
        if (day == null && time == null) return false;
        when = (day ?? now.Date) + (time ?? TimeSpan.FromHours(9));
        if (day == null && when <= now) when = when.AddDays(1);
        return true;
    }
    /// <summary>Replaces a note's text; empty text deletes the note.</summary>
    public void SetNote(int index, string text)
    {
        if (index < 0 || index >= Items.Count) return;
        text = Clean(text);
        if (text.Length == 0) Items.RemoveAt(index); else Items[index] = text;
        Save();
    }

    public void AddNote(string text) { text = Clean(text); if (text.Length > 0 && Items.Count < Max) { Items.Add(text); Save(); } }
}
