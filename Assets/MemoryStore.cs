using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// ---------- the shapes of what the cats remember ----------

[Serializable]
public class FollowUp
{
    public bool shouldAsk;      // worth checking back on?
    public string askAfter;     // earliest time to ask (ISO text)
    public bool asked;          // already asked?
}

[Serializable]
public class Episode
{
    public string id;
    public string timestamp;    // when it happened (ISO text)
    public string what;         // what happened
    public string how;          // how it unfolded / how the user reacted
    public string why;          // cause or motive
    public string feeling;      // how the user felt
    public List<string> people = new List<string>();
    public bool isFumble;
    public string fumbleReason; // why the AI called it a fumble (so we can check accuracy)
    public List<string> keywords = new List<string>();
    public FollowUp followUp = new FollowUp();
    public string outcome = ""; // empty until the user says how it went
}

[Serializable]
public class DayLog
{
    public string date;         // yyyy-MM-dd
    public string summary;
    public string mood;
}

[Serializable]
public class Person
{
    public string name;
    public string relation;     // who they are to the user
    public string feeling;      // how the user feels about them
    public string notes;
}

[Serializable]
public class AdviceEntry
{
    public string id;
    public string episodeId;    // which episode this advice was about
    public string timestamp;
    public string whiskersAdvice;
    public string purrAdvice;
    public string userChoice = "";  // "whiskers", "purr", "both", "neither" (empty = not judged yet)
    public string result = "";      // "judged" once the user gave a verdict
    public string userWords = "";   // what the user said happened
}

[Serializable]
public class Scoreboard
{
    public int whiskers;
    public int purr;
}

[Serializable]
public class CatXP
{
    public int whiskers;
    public int purr;
}

[Serializable]
public class CatNote
{
    public string timestamp;
    public string cat;      // "Whiskers" or "Purr"
    public string text;     // what the cat said
    public string context;  // what was going on
}

[Serializable]
public class MemoryData
{
    public List<Episode> episodes = new List<Episode>();
    public List<DayLog> days = new List<DayLog>();
    public List<Person> people = new List<Person>();
    public List<AdviceEntry> advice = new List<AdviceEntry>();
    public Scoreboard score = new Scoreboard();
    public CatXP xp = new CatXP();
    public List<CatNote> catNotes = new List<CatNote>();
}

// ---------- the store itself ----------

public class MemoryStore : MonoBehaviour
{
    public string fileName = "cat_memory.json";
    public MemoryData data = new MemoryData();

    private string FilePath => Path.Combine(Application.persistentDataPath, fileName);

    public static string Now() => DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
    public static string Today() => DateTime.Now.ToString("yyyy-MM-dd");
    static string NewId() => Guid.NewGuid().ToString("N").Substring(0, 8);

    // XP needed: level 2 at 2 XP, level 3 at 5 XP, level 4 at 9 XP
    public static int LevelFor(int xp) => xp >= 9 ? 4 : xp >= 5 ? 3 : xp >= 2 ? 2 : 1;

    void Awake()
    {
        Load();
    }

    public void Load()
    {
        if (File.Exists(FilePath))
            data = JsonUtility.FromJson<MemoryData>(File.ReadAllText(FilePath));
        if (data.catNotes == null) data.catNotes = new List<CatNote>(); // older save files
        if (data.xp == null) data.xp = new CatXP();
        Debug.Log("Memory loaded from " + FilePath + " (" + data.episodes.Count + " episodes)");
    }

    public void Save()
    {
        File.WriteAllText(FilePath, JsonUtility.ToJson(data, true));
    }

    public Episode AddEpisode(Episode e)
    {
        e.id = NewId();
        if (string.IsNullOrEmpty(e.timestamp)) e.timestamp = Now();
        data.episodes.Add(e);
        return e;
    }

    public DayLog GetOrCreateToday()
    {
        string today = Today();
        DayLog day = data.days.Find(d => d.date == today);
        if (day == null)
        {
            day = new DayLog { date = today, summary = "", mood = "" };
            data.days.Add(day);
        }
        return day;
    }

    public Person AddOrUpdatePerson(string name, string relation, string feeling, string notes)
    {
        Person p = data.people.Find(x => x.name.ToLower() == name.ToLower());
        if (p == null)
        {
            p = new Person { name = name };
            data.people.Add(p);
        }
        if (!string.IsNullOrEmpty(relation)) p.relation = relation;
        if (!string.IsNullOrEmpty(feeling)) p.feeling = feeling;
        if (!string.IsNullOrEmpty(notes)) p.notes = notes;
        return p;
    }

    public AdviceEntry AddAdvice(string episodeId, string whiskersAdvice, string purrAdvice)
    {
        var a = new AdviceEntry
        {
            id = NewId(),
            episodeId = episodeId,
            timestamp = Now(),
            whiskersAdvice = whiskersAdvice,
            purrAdvice = purrAdvice
        };
        data.advice.Add(a);
        return a;
    }

    // XP for a cat ("whiskers" or "purr"); returns true if it leveled up
    public bool AddXP(string cat, int amount)
    {
        int before = LevelFor(GetXP(cat));
        if (cat == "whiskers") data.xp.whiskers += amount; else data.xp.purr += amount;
        Save();
        return LevelFor(GetXP(cat)) > before;
    }

    public int GetXP(string cat) => cat == "whiskers" ? data.xp.whiskers : data.xp.purr;
    public int GetLevel(string cat) => LevelFor(GetXP(cat));

    // whispers between the cats, so they can say "I told you so" later
    public void AddCatNote(string cat, string text, string context)
    {
        if (string.IsNullOrEmpty(text)) return;
        data.catNotes.Add(new CatNote { timestamp = Now(), cat = cat, text = text, context = context });
        if (data.catNotes.Count > 50) data.catNotes.RemoveAt(0);
        Save();
    }
}