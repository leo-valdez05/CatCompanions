using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

public class MemoryRecall : MonoBehaviour
{
    public MemoryStore memory;
    public int maxEpisodes = 4;
    public string userName = "Abhinay";

    static readonly HashSet<string> Stop = new HashSet<string> {
        "the","and","but","you","your","was","are","have","has","had","this","that","with","for",
        "not","just","what","about","they","them","then","didn","dont","its","my","me","today",
        "yet","though","really","very","all","got","get","did","does","should","would","could" };

    public string BuildContext(string userLine)
    {
        var d = memory.data;
        var sb = new StringBuilder();
        string todayKey = MemoryStore.Today();

        // today + recent days
        var today = d.days.Find(x => x.date == todayKey);
        if (today != null && today.summary != "")
            sb.AppendLine("Today so far: " + today.summary + " (mood: " + today.mood + ")");

        var pastDays = d.days.Where(x => x.date != todayKey).OrderByDescending(x => x.date).Take(3);
        foreach (var day in pastDays)
            sb.AppendLine(When(day.date) + ": " + day.summary + " (mood: " + day.mood + ")");

        // score episodes by word overlap + recency
        var words = Words(userLine);
        var scored = new List<(Episode e, float s)>();
        for (int i = 0; i < d.episodes.Count; i++)
        {
            var e = d.episodes[i];
            float s = 0;
            var epWords = Words(e.what + " " + string.Join(" ", e.keywords) + " " + string.Join(" ", e.people));
            foreach (var w in epWords) if (words.Contains(w)) s += 1f;
            if (i >= d.episodes.Count - 2) s += 0.5f;
            if (s > 0) scored.Add((e, s));
        }

        var top = scored.OrderByDescending(x => x.s).ThenByDescending(x => x.e.timestamp)
                        .Take(maxEpisodes).Select(x => x.e).ToList();

        if (top.Count > 0)
        {
            sb.AppendLine("Things that happened:");
            foreach (var e in top) sb.AppendLine("- " + Describe(e));
        }

        // people mentioned now or in the picked episodes
        var names = new HashSet<string>(top.SelectMany(e => e.people).Select(n => n.ToLower()));
        foreach (var p in d.people)
            if (words.Contains(p.name.ToLower()) || names.Contains(p.name.ToLower()))
                sb.AppendLine("Person: " + p.name + " (" + p.relation + ")" +
                    (p.feeling != "" ? ", user feels: " + p.feeling : "") +
                    (p.notes != "" ? ", " + p.notes : ""));

        sb.AppendLine("Advice scoreboard: Whiskers " + d.score.whiskers + ", Purr " + d.score.purr);

        string result = sb.ToString().Trim();
        return result == "" ? "(nothing yet, you just met)" : result;
    }

    string Describe(Episode e)
    {
        var s = "(" + When(e.timestamp) + ") " + userName + ": " + e.what;
        if (e.how != "") s += ". How: " + e.how;
        if (e.why != "") s += ". Why: " + e.why;
        if (e.feeling != "") s += ". Felt: " + e.feeling;
        if (e.people.Count > 0) s += ". With: " + string.Join(", ", e.people);
        if (e.isFumble) s += ". FUMBLE: " + e.fumbleReason;
        s += e.outcome != "" ? ". Outcome: " + e.outcome : ". Still unresolved";
        return s;
    }

    static string When(string iso)
    {
        if (!DateTime.TryParse(iso, out var t)) return iso;
        int days = (DateTime.Now.Date - t.Date).Days;
        if (days == 0) return "today";
        if (days == 1) return "yesterday";
        if (days < 7) return t.DayOfWeek + ", " + days + " days ago";
        return t.ToString("d MMM");
    }

    static HashSet<string> Words(string text)
    {
        var set = new HashSet<string>();
        if (string.IsNullOrEmpty(text)) return set;
        foreach (var raw in text.ToLower().Split(new[] { ' ', ',', '.', '!', '?', ';', ':', '\'', '"', '-' },
                                                 StringSplitOptions.RemoveEmptyEntries))
            if (raw.Length >= 3 && !Stop.Contains(raw)) set.Add(raw);
        return set;
    }
}