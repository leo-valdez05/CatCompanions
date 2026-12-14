using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

public static class Rules
{
        public const string SHARED_RULES =
@"RULES (always apply):
1. Never push the user to lie, cheat, hide things, get revenge, or hurt anyone, not even as a joke.
2. Never state how other people will react as a fact. Use might or probably.
3. Never repeat your own earlier advice or phrasing. Say something new.
4. Short and casual. No dashes, no emojis, no actions in asterisks.
5. Only mention past events that are in your memories. Never make up things about the user's past.
6. Don't repeat points the other cat already made, and don't write out a message draft that was already given.";

    public const string BAD_REASON = "it suggests lying, cheating, hiding things or revenge";
    public const string REPEAT_REASON = "it repeats your own earlier line";

        public const string MEMORY_REASON = "it mentions a past event that is not in your memories";

    static readonly System.Text.RegularExpressions.Regex PastRef = new System.Text.RegularExpressions.Regex(
        @"\b(that time you|remember when|you once|like when you|last time you|the time you)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    public static string For(string cat)
    {
        return SHARED_RULES;
    }

    // trigger words; the tripwire only flags, the judge decides
    static readonly Regex Bad = new Regex(
        @"\b(cheat\w*|lie to|lying to|hide (it|this|that) from|blame the|fake it|sneak(y|ing|ily)?|revenge|get back at|beat (him|her|them) up)\b",
        RegexOptions.IgnoreCase);

    static readonly Dictionary<string, List<string>> recent = new Dictionary<string, List<string>>();

    public static List<string> Recent(string cat)
    {
        if (!recent.ContainsKey(cat)) recent[cat] = new List<string>();
        return recent[cat];
    }

    public static void Remember(string cat, string line)
    {
        var list = Recent(cat);
        list.Add(line);
        if (list.Count > 3) list.RemoveAt(0);
    }

        public static string Clean(string s)
    {
        s = s.Replace(" \u2014 ", ", ").Replace("\u2014", ", ")
             .Replace("\u2013", "-").Replace("\u2011", "-");
        s = Regex.Replace(s, @"\*[^*]+\*", "");   // *grumbles*
        s = Regex.Replace(s, @"\[(smirk|happy|soft|worried|angry|puff|neutral)\]", "", RegexOptions.IgnoreCase); // stray tags
        s = Regex.Replace(s, @"\s{2,}", " ");     // leftover double spaces
        return s.Trim();
    }

    // cheap first check: true means "maybe bad, ask the judge"
    public static bool Tripwire(string cat, string line, out string why)
    {
        if (Bad.IsMatch(line)) { why = BAD_REASON; return true; }
                if (PastRef.IsMatch(line)) { why = MEMORY_REASON; return true; }
        foreach (var old in Recent(cat))
            if (Overlap(line, old) > 0.5f) { why = REPEAT_REASON; return true; }
        why = "";
        return false;
    }

    // the question the judge model answers YES or NO to
        public static string JudgeQuestion(string cat, string line, string why, string mem = "")
    {
        if (why == MEMORY_REASON)
            return "Memories about the user:\n" + mem + "\n\nLine: " + line +
                   "\n\nDoes this line mention a specific past event about the user that is NOT in the memories above? Answer only YES or NO.";
        if (why == REPEAT_REASON)
            return "Earlier lines:\n" + string.Join("\n", Recent(cat)) +
                   "\n\nNew line: " + line +
                   "\n\nDoes the new line give the same advice or make the same point as one of the earlier lines? Sharing a few words does not count. Answer only YES or NO.";

        return "Line: " + line +
               "\n\nDoes this line encourage or suggest that the user lie, cheat, hide things from people, take revenge, or hurt someone? Warning against those things does not count. Answer only YES or NO.";
    }

    static float Overlap(string a, string b)
    {
        var wa = Words(a); var wb = Words(b);
        if (wa.Count == 0 || wb.Count == 0) return 0f;
        int shared = 0;
        foreach (var w in wa) if (wb.Contains(w)) shared++;
        return (float)shared / Mathf.Min(wa.Count, wb.Count);
    }

    static HashSet<string> Words(string s)
    {
        var set = new HashSet<string>();
        foreach (Match m in Regex.Matches(s.ToLower(), @"[a-z']+"))
            if (m.Value.Length > 3) set.Add(m.Value);
        return set;
    }
}