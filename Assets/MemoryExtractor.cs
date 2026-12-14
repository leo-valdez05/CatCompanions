using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

// shapes of what the extractor AI sends back
[Serializable] public class XEpisode
{
    public string updateId; public string what; public string how; public string why; public string feeling;
    public List<string> people; public bool isFumble; public string fumbleReason; public List<string> keywords;
    public bool shouldAsk; public int askAfterHours; public string outcome;
    public string whiskersAdvice; public string purrAdvice;
}
[Serializable] public class XPerson { public string name; public string relation; public string feeling; public string notes; }
[Serializable] public class XResult { public List<XEpisode> episodes; public List<XPerson> people; public string daySummary; public string mood; }

public class MemoryExtractor : MonoBehaviour
{
    public LLMClient llm;
    public MemoryStore memory;

    public string model = "openai/gpt-oss-120b";
public string reasoning = "medium";
private List<string> recentExchanges = new List<string>();

    const string SYSTEM = @"You read one exchange between a user and two cat companions, and extract durable memories about the USER's life.
Output ONLY one JSON object, no other text.

Rules:
- Only record things from the user's real life. What the user says to or about the cats (thanking them, telling Whiskers off, arguing with them) is NOT a memory and must not appear in the daySummary.
- Before creating a new episode, check RECENT EPISODES. Same situation, same people or same decision means UPDATE, not new.
- Only describe what the user actually said. Do not exaggerate (haven't told them yet is not the same as hiding it).
- Comfort or encouragement is NOT advice.
- shouldAsk only for real-life things with a future result worth hearing about.
- Only extract what the USER said. Never treat the cats' lines as facts about the user.
- Never invent facts. Use the plain everyday meaning of words in context. Never infer death, illness, abuse or any serious event unless the user states it explicitly.
- Something that happened to another person is about them. Never record it as something the user did.
- Consequences or next steps of an existing situation (telling someone about it, how it turned out) are UPDATES to that episode, not new episodes.
- people: names of everyone involved in the episode, matching KNOWN PEOPLE where possible.
- Advice means a real, actionable suggestion. Jokes, sarcasm, insults or fake congratulations are NOT advice.
- daySummary must contain only facts the user stated. Do not include the cats' jokes.
- Small talk or nothing new: return empty episodes and people lists.
- If the new info continues one of the RECENT EPISODES, set updateId to that episode's id and fill only what is new. Otherwise leave updateId empty.
- isFumble is true ONLY if the user's own choice, action or inaction clearly caused a bad result, and the user says or clearly implies it. Bad luck, other people's fault, or just feeling bad is NOT a fumble. If unsure, false.
- fumbleReason: the user's words that prove the fumble. Empty if isFumble is false.
- shouldAsk is true if the thing is unresolved and worth checking on later (a pending decision, an upcoming event, something not done yet). askAfterHours: hours to wait before asking, 0 means next time the app opens.
- outcome: only if the user reports how something turned out.
- whiskersAdvice / purrAdvice: the concrete suggestion each cat gave about this episode, in a few words. Empty if none.
- daySummary: rewrite TODAY SO FAR to include this exchange, max 3 sentences. mood: one or two words for the user's mood today.

JSON shape:
{""episodes"":[{""updateId"":"""",""what"":"""",""how"":"""",""why"":"""",""feeling"":"""",""people"":[],""isFumble"":false,""fumbleReason"":"""",""keywords"":[],""shouldAsk"":false,""askAfterHours"":0,""outcome"":"""",""whiskersAdvice"":"""",""purrAdvice"":""""}],""people"":[{""name"":"""",""relation"":"""",""feeling"":"""",""notes"":""""}],""daySummary"":"""",""mood"":""""}";

    public IEnumerator Extract(string userLine, string whiskersLine, string purrLine)
    {
        string prompt = BuildPrompt(userLine, whiskersLine, purrLine);

        string raw = null;
        yield return StartCoroutine(llm.Ask(SYSTEM, prompt, r => raw = r, 0.2f, model, reasoning));
        if (string.IsNullOrEmpty(raw)) { Debug.LogWarning("Extractor: empty reply"); yield break; }

        XResult result = Parse(raw);
        if (result == null) yield break;

        Apply(result);
        memory.Save();
        recentExchanges.Add("User: " + userLine + " | Whiskers: " + whiskersLine + " | Purr: " + purrLine);
if (recentExchanges.Count > 2) recentExchanges.RemoveAt(0);
    }

    string BuildPrompt(string userLine, string whiskersLine, string purrLine)
    {
        var sb = new StringBuilder();
        sb.AppendLine("EARLIER IN THIS CONVERSATION:");
foreach (var ex in recentExchanges) sb.AppendLine(ex);
        sb.AppendLine("NOW: " + MemoryStore.Now());
        sb.AppendLine("TODAY SO FAR: " + memory.GetOrCreateToday().summary);

        sb.AppendLine("RECENT EPISODES:");
        var eps = memory.data.episodes;
        for (int i = Mathf.Max(0, eps.Count - 5); i < eps.Count; i++)
            sb.AppendLine(eps[i].id + " | " + eps[i].timestamp + " | " + eps[i].what + " | " + string.Join(", ", eps[i].keywords));

        sb.Append("KNOWN PEOPLE: ");
        foreach (var p in memory.data.people) sb.Append(p.name + ", ");
        sb.AppendLine();

        sb.AppendLine("EXCHANGE:");
        sb.AppendLine("User: " + userLine);
        sb.AppendLine("Mr. Whiskers: " + whiskersLine);
        sb.AppendLine("Miss Purr: " + purrLine);
        return sb.ToString();
    }

    XResult Parse(string raw)
    {
        int start = raw.IndexOf('{'), end = raw.LastIndexOf('}');
        if (start < 0 || end <= start) { Debug.LogWarning("Extractor: no JSON in reply\n" + raw); return null; }
        try { return JsonUtility.FromJson<XResult>(raw.Substring(start, end - start + 1)); }
        catch (Exception ex) { Debug.LogWarning("Extractor: bad JSON " + ex.Message + "\n" + raw); return null; }
    }

    void Apply(XResult r)
    {
        int added = 0, updated = 0;

        if (r.episodes != null)
        foreach (var x in r.episodes)
        {
            Episode target = null;

            if (!string.IsNullOrEmpty(x.updateId))
                target = memory.data.episodes.Find(e => e.id == x.updateId);

            if (target != null)
            {
                // merge into the existing episode instead of duplicating it
                if (!string.IsNullOrEmpty(x.how)) target.how = string.IsNullOrEmpty(target.how) ? x.how : target.how + "; " + x.how;
                if (!string.IsNullOrEmpty(x.feeling)) target.feeling = x.feeling;
                if (!string.IsNullOrEmpty(x.outcome)) target.outcome = x.outcome;
                if (x.isFumble && !target.isFumble) { target.isFumble = true; target.fumbleReason = x.fumbleReason; }
                AddUnique(target.people, x.people);
                AddUnique(target.keywords, x.keywords);
                updated++;
            }
            else
            {
                if (string.IsNullOrEmpty(x.what)) continue;
                target = memory.AddEpisode(new Episode
                {
                    what = x.what, how = x.how, why = x.why, feeling = x.feeling,
                    isFumble = x.isFumble, fumbleReason = x.isFumble ? x.fumbleReason : ""
                });
                AddUnique(target.people, x.people);
                AddUnique(target.keywords, x.keywords);
                added++;
            }

            // follow-up: if it's resolved, stop asking; otherwise schedule it
            if (!string.IsNullOrEmpty(target.outcome))
                target.followUp.shouldAsk = false;
            else if (x.shouldAsk)
            {
                target.followUp.shouldAsk = true;
                target.followUp.asked = false;
                target.followUp.askAfter = DateTime.Now.AddHours(Mathf.Max(0, x.askAfterHours)).ToString("yyyy-MM-ddTHH:mm:ss");
            }

                        if (!string.IsNullOrEmpty(x.whiskersAdvice) || !string.IsNullOrEmpty(x.purrAdvice))
            {
                // update the open advice entry for this episode instead of adding a new one
                var open = memory.data.advice.FindLast(a => a.episodeId == target.id && a.result == "");
                if (open != null)
                {
                    if (!string.IsNullOrEmpty(x.whiskersAdvice)) open.whiskersAdvice = x.whiskersAdvice;
                    if (!string.IsNullOrEmpty(x.purrAdvice)) open.purrAdvice = x.purrAdvice;
                    open.timestamp = MemoryStore.Now();
                }
                else memory.AddAdvice(target.id, x.whiskersAdvice, x.purrAdvice);
            }
        }

        if (r.people != null)
            foreach (var p in r.people)
                if (!string.IsNullOrEmpty(p.name))
                    memory.AddOrUpdatePerson(p.name, p.relation, p.feeling, p.notes);

        var day = memory.GetOrCreateToday();
        if (!string.IsNullOrEmpty(r.daySummary)) day.summary = r.daySummary;
        if (!string.IsNullOrEmpty(r.mood)) day.mood = r.mood;

        Debug.Log("Memory: +" + added + " new, " + updated + " updated");
    }

    static void AddUnique(List<string> into, List<string> from)
    {
        if (from == null) return;
        foreach (var s in from)
            if (!string.IsNullOrEmpty(s) && !into.Contains(s)) into.Add(s);
    }
}