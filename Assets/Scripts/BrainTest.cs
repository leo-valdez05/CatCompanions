using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BrainTest : MonoBehaviour
{
    public LLMClient llm;
    public Director director;
    public SpeechBubble whiskers;
    public SpeechBubble purr;
    public CatBody whiskersBody;
    public CatBody purrBody;
    public CatVoice whiskersVoice;
    public CatVoice purrVoice;
    public MemoryExtractor extractor;
    public MemoryRecall recall;
    public MemoryStore memory;

    public string userName = "Abhinay";
    public string catModel = "openai/gpt-oss-120b";
    public string judgeModel = "openai/gpt-oss-20b";
    [Range(0f, 1f)] public float askUserChance = 0.3f; // how often a quarrel ends with them asking you to judge
    public float pauseBase = 1.2f;     // seconds before the next cat talks (text only)
    public float pausePerWord = 0.15f; // extra seconds per word, so you can read

    [Header("Opening check-in")]
    public bool checkInOnStart = true;
    public float openDelay = 2f;          // seconds after Play before they speak
    public bool ignoreAskAfter = false;   // tick to test: ask about pending things even if not due yet

    [Header("Judge scene")]
    public int maxHassles = 3;            // how many times they nag you while you decide
    public Vector2 hassleGap = new Vector2(5f, 8f);
    public bool showScore = true;

    private bool busy = false;
    [HideInInspector] public float lastCatTime = -999f; // when the last cat line ends
    private bool interruptible = false;
    private string interruptLine = null;
    private List<string> history = new List<string>();

    // judge scene state
    enum JudgeState { None, AwaitingOutcome, AwaitingVerdict }
    JudgeState judgeState = JudgeState.None;
    AdviceEntry judgeAdvice;
    bool judgeDisagree;
    string judgeMem = "", judgeCtx = "";

    public bool IsBusy => busy;

    const string STYLE =
@"HOW YOU TALK:
The user's name is {user}. Use it sometimes, not every line.
Talk like a close friend texting, one or two short sentences.
Your main job is helping {user} with what they're dealing with right now. Stay on that.
Use memories only when they fit naturally. Memories are about {user}'s life, never yours or the other cat's.
Start every reply with one tone tag: [smirk] [happy] [soft] [worried] [angry] [puff] [neutral].";

    static readonly Dictionary<string, string> MoveText = new Dictionary<string, string>
    {
        { "advise", "Give {user} one concrete suggestion in your own words. Describe the approach, do not write out a full message for them to send." },
        { "ask", "Ask {user} one short question about the situation." },
        { "comfort", "Comfort {user} about the specific thing they just said. No general sympathy lines." },
        { "roast", "Tease playfully. If {user} fumbled, tease them, using a past fumble if one connects. If {user} is upset with someone else, tease that person or the situation instead." },
        { "scold_then_help", "First tell Mr. Whiskers off in a few words, then turn to {user} and say something kind or useful." },
        { "sulk_advise", "{user} just told you off. Grumble for a second, then actually help with a real suggestion. No roasting." },
        { "agree", "Agree with what the other cat just said, in your own voice." },
        { "side_with_user", "{user} just pushed back on the other cat. Back {user} up against them in a few words, then move things forward with a question or suggestion about {user}'s situation." },
        { "clap_back", "The other cat just disagreed with you or took a shot at you. Defend your take to them directly, in character." },
        { "tease_cat", "Poke fun at the other cat about what they just said, then give {user} your own take." },
        { "tangent", "In one short sentence, briefly bring up something else: preferably something still pending from OTHER THINGS YOU KNOW (ask how it went), otherwise another memory about {user}, or rarely a quick bit of your own cat life. Keep it brief so the focus stays on helping {user}." },
        { "goodbye", "{user} is leaving. Say a short goodbye in character. If something is pending, like a plan they made, say you want to hear how it went next time." },
        // opening
        { "checkin", "{user} just came back. Ask them how the THING TO CHECK ON went, in character. Be specific about what it was." },
        { "checkin_reply", "Add a short in-character reaction to the other cat's question, like a hope, a worry or a bet on how it went. Don't ask the same question again." },
        { "greet", "{user} just came back. Greet them in character. You may bring up something you remember about them." },
        { "greet_reply", "Greet {user} too, briefly, in your own way." },
        // judge scene
        { "outcome_react", "{user} just told you how the THING TO CHECK ON went. React to the outcome in character, and say whether your own advice back then was right." },
        { "ask_point", "You and the other cat gave different advice on this. Declare it's judge time: ask {user} who deserves the point, you or the other cat, and make a quick case for yourself, in character." },
        { "hassle", "{user} is taking too long to decide who gets the point. Hassle them to decide, in character, and push your own case. One short line." },
        { "won_point", "{user} just gave YOU the point over the other cat. React in character." },
        { "lost_point", "{user} just gave the point to the OTHER cat instead of you. React in character." },
        { "both_point", "{user} gave both of you a point. React in character." },
        { "no_point", "{user} decided nobody gets the point. React in character." },
        { "level_up", "You just leveled up as {user}'s advisor because your advice keeps working for them. React in character, briefly." },
        // treats
        { "treat_got", "{user} just gave YOU a treat (a fish if you are Whiskers, a flower if you are Purr). React in character." },
        { "treat_jealous", "{user} just gave the OTHER cat a treat and not you. React in character." },
        // quarrel-only moves
        { "quarrel", "You are arguing with the other cat about what they just said. Talk to them directly, not to {user}. Push your view, in character." },
        { "give_in", "You are arguing with the other cat. Give in now, grudgingly and in character, then turn back to {user}." },
        { "ask_user_judge", "You and the other cat can't agree. Turn to {user} and demand they settle it, in character." },
        // overhearing moves
        { "whisper", "{user} is talking to someone else and can't hear you. Whisper a quick aside to the other cat about what you're overhearing, in character. Talk to the other cat, not to {user}. One short sentence." },
        { "whisper_reply", "The other cat just whispered to you about {user}'s conversation. Whisper back in one short sentence, in character." },
        { "debrief", "{user} just finished talking with someone else and you overheard it. Turn to {user} and react: ask about it, tease, or comment, in character. If you or the other cat predicted something earlier, bring it up." },
        { "debrief_reply", "React to what the other cat just said to {user} about that conversation, then add your own short take." },
    };

    // ---------- entry points ----------
    public void Talk(string userLine)
    {
        if (string.IsNullOrWhiteSpace(userLine)) return;
        if (busy)
        {
            // talking during a quarrel, whisper, debrief or hassle stops it; they turn to you next
            if (interruptible) interruptLine = userLine;
            return;
        }
        Dispatch(userLine);
    }

    // sends your line to the right kind of round
    void Dispatch(string line)
    {
        string treatFor = TreatTarget(line);
        if (treatFor != null) StartCoroutine(TreatRound(line, treatFor));
        else if (judgeState == JudgeState.AwaitingOutcome) StartCoroutine(OutcomeRound(line));
        else if (judgeState == JudgeState.AwaitingVerdict) StartCoroutine(VerdictRound(line));
        else StartCoroutine(RunRound(line));
    }

    void HandleInterrupt()
    {
        if (interruptLine == null) return;
        string next = interruptLine;
        interruptLine = null;
        Dispatch(next);
    }

    // ---------- helpers ----------
    string Fill(string s) => s.Replace("{user}", userName);

    void AddHistory(string line)
    {
        history.Add(line);
        while (history.Count > 8) history.RemoveAt(0);
    }

    static string Other(string cat) => cat == "whiskers" ? "purr" : "whiskers";
    static string Label(string cat) => cat == "whiskers" ? "Whiskers" : "Purr";

    // in-character line when the API fails, so the cat never just goes blank
    static string Fallback(bool isW)
    {
        string[] w = { "Hold on, my genius brain is buffering.", "Give me a sec, even legends lag.", "Ugh, my thoughts got stuck in traffic." };
        string[] p = { "Sorry, I lost my words for a second.", "Hmm, give me a moment Abhi.", "Wait, my head went fuzzy, say that again?" };
        var arr = isW ? w : p;
        return arr[Random.Range(0, arr.Length)];
    }

    // pending things and a few random memories, so the cats can check in on other stuff
    string OtherMemories()
    {
        if (memory == null || memory.data.episodes.Count == 0) return "";
        var eps = memory.data.episodes;
        var sb = new System.Text.StringBuilder("\n\nOTHER THINGS YOU KNOW ABOUT {user} (only for when you briefly bring up something else):\n");
        foreach (var e in eps)
            if (e.followUp != null && e.followUp.shouldAsk && !e.followUp.asked && string.IsNullOrEmpty(e.outcome))
                sb.Append("- still pending: " + e.what + "\n");
        for (int i = 0; i < 3 && i < eps.Count; i++)
        {
            var e = eps[Random.Range(0, eps.Count)];
            sb.Append("- " + e.timestamp.Split('T')[0] + ": " + e.what + "\n");
        }
        return Fill(sb.ToString());
    }

    // the cats' own past whispers, so they can say "I told you so"
    string CatNotes()
    {
        if (memory == null || memory.data.catNotes == null || memory.data.catNotes.Count == 0) return "";
        var n = memory.data.catNotes;
        int from = Mathf.Max(0, n.Count - 6);
        var sb = new System.Text.StringBuilder("\n\nTHINGS YOU CATS SAID TO EACH OTHER BEFORE (bring them up when they turn out right or wrong):\n");
        for (int i = from; i < n.Count; i++)
            sb.Append("(" + n[i].timestamp.Replace("T", " ") + ") " + n[i].cat + ": " + n[i].text + "\n");
        return sb.ToString();
    }

    string ScoreText()
    {
        if (memory == null) return "";
        return "\n\nCURRENT SCORE (points {user} gave for advice that worked): Whiskers " +
               memory.data.score.whiskers + ", Purr " + memory.data.score.purr +
               ". LEVELS: Whiskers " + memory.GetLevel("whiskers") + ", Purr " + memory.GetLevel("purr");
    }

    // XP levels make advice better: specific at 2, lessons from past outcomes at 3, plan + backup at 4
    string LevelBoost(string cat)
    {
        if (memory == null) return "";
        int lv = memory.GetLevel(cat);
        var sb = new System.Text.StringBuilder("\n\nYOUR ADVISOR LEVEL WITH {user}: " + lv + " (the other cat is level " + memory.GetLevel(Other(cat)) + ")");

        if (lv >= 2)
            sb.Append("\nYou know {user} well now: when you give advice, make it specific to their history, habits and the people in their life.");

        if (lv >= 3)
        {
            var lessons = new List<string>();
            for (int i = memory.data.advice.Count - 1; i >= 0 && lessons.Count < 5; i--)
            {
                var a = memory.data.advice[i];
                if (a.result != "judged") continue;
                string mine = cat == "whiskers" ? a.whiskersAdvice : a.purrAdvice;
                if (string.IsNullOrEmpty(mine)) continue;
                bool won = a.userChoice == cat || a.userChoice == "both";
                lessons.Add("- " + (won ? "WORKED" : "DID NOT WIN") + ": " + mine +
                            (string.IsNullOrEmpty(a.userWords) ? "" : " ({user} said: " + a.userWords + ")"));
            }
            if (lessons.Count > 0)
                sb.Append("\nLESSONS FROM YOUR PAST ADVICE TO {user} (repeat what worked, avoid what didn't):\n" + string.Join("\n", lessons));
        }

        if (lv >= 4)
            sb.Append("\nWhen you give advice, give it as a short plan with a backup option in case the first part fails.");

        return Fill(sb.ToString());
    }

    // ---------- normal conversation ----------
    IEnumerator RunRound(string userLine)
    {
        busy = true;

        string mem = recall != null ? recall.BuildContext(userLine) : "(nothing yet)";
        AddHistory(userName + ": " + userLine);

        Plan plan = null;
        yield return StartCoroutine(director.Decide(string.Join("\n", history), p => plan = p));

        string first = plan.leader;
        string second = Other(first);
        string firstMove = first == "whiskers" ? plan.whiskersMove : plan.purrMove;
        string secondMove = first == "whiskers" ? plan.purrMove : plan.whiskersMove;

        string firstLine = null, secondLine = null;
        yield return StartCoroutine(Speak(first, firstMove, mem, r => firstLine = r));
        yield return StartCoroutine(Speak(second, secondMove, mem, r => secondLine = r));

        // quarrel: 2 to 3 extra lines between the cats
        if (plan.quarrel)
        {
            interruptible = true;
            int beats = Random.Range(2, 4);
            bool endWithUser = Random.value < askUserChance;
            string turn = first;

            for (int i = 0; i < beats; i++)
            {
                if (interruptLine != null) { Debug.Log("Quarrel interrupted by user"); break; }
                bool last = i == beats - 1;
                string move = last ? (endWithUser ? "ask_user_judge" : "give_in") : "quarrel";
                yield return StartCoroutine(Speak(turn, move, mem, r => { }));
                turn = Other(turn);
            }
            interruptible = false;
        }

        string wLine = first == "whiskers" ? firstLine : secondLine;
        string pLine = first == "purr" ? firstLine : secondLine;
        if (extractor != null) StartCoroutine(extractor.Extract(userLine, wLine, pLine));

        busy = false;
        HandleInterrupt();
    }

    // ---------- opening: the cats talk first when you arrive ----------
    IEnumerator Start()
    {
        yield return new WaitForSeconds(openDelay);
        if (checkInOnStart) yield return StartCoroutine(Opening());
    }

    IEnumerator Opening()
    {
        if (busy || memory == null) yield break;
        busy = true;
        interruptible = true;

        Episode due = FindDue();
        string mem = recall != null ? recall.BuildContext(due != null ? due.what : "hello") : "(nothing yet)";
        string ctx = "", move1 = "greet", move2 = "greet_reply";

        if (due != null)
        {
            ctx = Fill("\n\nTHING TO CHECK ON (" + When(due.timestamp) + "): ") + due.what +
                  (string.IsNullOrEmpty(due.how) ? "" : " (" + due.how + ")");
            move1 = "checkin";
            move2 = "checkin_reply";
            due.followUp.asked = true;
            memory.Save();
            Debug.Log("Check-in about: " + due.what);

            // set up the judge scene if they gave advice on this
            judgeAdvice = memory.data.advice.FindLast(a => a.episodeId == due.id && string.IsNullOrEmpty(a.userChoice));
            judgeDisagree = false;
            judgeMem = mem;
            judgeCtx = ctx;
            if (judgeAdvice != null && !string.IsNullOrEmpty(judgeAdvice.whiskersAdvice) && !string.IsNullOrEmpty(judgeAdvice.purrAdvice))
            {
                judgeCtx += "\nWHISKERS' ADVICE BACK THEN: " + judgeAdvice.whiskersAdvice +
                            "\nPURR'S ADVICE BACK THEN: " + judgeAdvice.purrAdvice;
                yield return StartCoroutine(Disagreed(judgeAdvice.whiskersAdvice, judgeAdvice.purrAdvice, d => judgeDisagree = d));
                ctx = judgeCtx;
            }
            judgeState = judgeAdvice != null ? JudgeState.AwaitingOutcome : JudgeState.None;
            Debug.Log("Judge setup: advice found=" + (judgeAdvice != null) + " disagreed=" + judgeDisagree);
        }

        AddHistory("(" + userName + " just arrived)");
        string first = Random.value < 0.5f ? "whiskers" : "purr";
        yield return StartCoroutine(Speak(first, move1, mem, r => { }, ctx));
        if (interruptLine == null)
            yield return StartCoroutine(Speak(Other(first), move2, mem, r => { }, ctx));

        interruptible = false;
        busy = false;
        HandleInterrupt();
    }

    // newest pending thing that's due (or any pending thing if ignoreAskAfter is ticked)
    Episode FindDue()
    {
        Episode best = null;
        var now = System.DateTime.Now;
        foreach (var e in memory.data.episodes)
        {
            if (e.followUp == null || !e.followUp.shouldAsk || e.followUp.asked || !string.IsNullOrEmpty(e.outcome)) continue;
            System.DateTime t;
            if (!ignoreAskAfter && System.DateTime.TryParse(e.followUp.askAfter, out t) && t > now) continue;
            if (best == null || string.CompareOrdinal(e.timestamp, best.timestamp) > 0) best = e;
        }
        return best;
    }

    static string When(string ts)
    {
        System.DateTime t;
        if (!System.DateTime.TryParse(ts, out t)) return "earlier";
        int days = (System.DateTime.Now.Date - t.Date).Days;
        return days <= 0 ? "earlier today" : days == 1 ? "yesterday" : days + " days ago";
    }

    // ---------- judge scene ----------
    // did the two cats actually give different advice?
    IEnumerator Disagreed(string w, string p, System.Action<bool> onDone)
    {
        string sys = "You compare two pieces of advice. Answer only YES or NO.";
        string q = "Advice A: " + w + "\nAdvice B: " + p + "\n\nDo these recommend clearly different things? Answer only YES or NO.";
        string ans = null;
        yield return StartCoroutine(llm.Ask(sys, q, r => ans = r, 0.1f, judgeModel, "low"));
        onDone(ans != null && ans.Trim().ToUpper().StartsWith("YES"));
    }

    // you told them how it went
    IEnumerator OutcomeRound(string line)
    {
        busy = true;
        AddHistory(userName + ": " + line);
        judgeCtx += Fill("\nHOW IT WENT ({user}'s words): ") + line;

        string first = Random.value < 0.5f ? "whiskers" : "purr";
        string a = null, b = null;
        yield return StartCoroutine(Speak(first, "outcome_react", judgeMem, r => a = r, judgeCtx));
        yield return StartCoroutine(Speak(Other(first), "outcome_react", judgeMem, r => b = r, judgeCtx));

        if (extractor != null)
            StartCoroutine(extractor.Extract(line, first == "whiskers" ? a : b, first == "purr" ? a : b));
        if (judgeAdvice != null) { judgeAdvice.userWords = line; memory.Save(); }

        if (judgeDisagree)
        {
            string asker = Random.value < 0.5f ? "whiskers" : "purr";
            yield return StartCoroutine(Speak(asker, "ask_point", judgeMem, r => { }, judgeCtx));
            judgeState = JudgeState.AwaitingVerdict;
            busy = false;
            StartCoroutine(Hassle(Other(asker)));
        }
        else
        {
            judgeState = JudgeState.None;
            busy = false;
        }
        HandleInterrupt();
    }

    // nag you while you decide
    IEnumerator Hassle(string firstCat)
    {
        string turn = firstCat;
        int beats = 0;
        while (judgeState == JudgeState.AwaitingVerdict && beats < maxHassles)
        {
            float wait = Random.Range(hassleGap.x, hassleGap.y);
            float from = Mathf.Max(Time.time, lastCatTime);
            while (Time.time < from + wait)
            {
                if (judgeState != JudgeState.AwaitingVerdict) yield break;
                yield return null;
            }
            if (busy) { yield return null; continue; }
            if (judgeState != JudgeState.AwaitingVerdict) yield break;

            busy = true;
            interruptible = true;
            yield return StartCoroutine(Speak(turn, "hassle", judgeMem, r => { }, judgeCtx));
            interruptible = false;
            busy = false;
            beats++;
            turn = Other(turn);
            HandleInterrupt();
        }
    }

    // you picked who gets the point
    IEnumerator VerdictRound(string line)
    {
        busy = true;
        judgeState = JudgeState.None;
        AddHistory(userName + ": " + line);

        string v = null;
        yield return StartCoroutine(ClassifyVerdict(line, r => v = r));

        var s = memory.data.score;
        string wMove = "no_point", pMove = "no_point", first = "whiskers";
        bool wLevel = false, pLevel = false;
        if (v == "WHISKERS")
        {
            s.whiskers++; wLevel = memory.AddXP("whiskers", 2);
            wMove = "won_point"; pMove = "lost_point"; first = "whiskers";
        }
        else if (v == "PURR")
        {
            s.purr++; pLevel = memory.AddXP("purr", 2);
            wMove = "lost_point"; pMove = "won_point"; first = "purr";
        }
        else if (v == "BOTH")
        {
            s.whiskers++; s.purr++;
            wLevel = memory.AddXP("whiskers", 1); pLevel = memory.AddXP("purr", 1);
            wMove = pMove = "both_point";
        }

        if (judgeAdvice != null) { judgeAdvice.userChoice = v.ToLower(); judgeAdvice.result = "judged"; }
        memory.Save();
        Debug.Log("VERDICT: " + v + " | SCORE Whiskers " + s.whiskers + " : " + s.purr + " Purr | XP W" +
                  memory.GetXP("whiskers") + " P" + memory.GetXP("purr"));

        string ctx = judgeCtx + ScoreText();
        yield return StartCoroutine(Speak(first, first == "whiskers" ? wMove : pMove, judgeMem, r => { }, ctx));
        yield return StartCoroutine(Speak(Other(first), first == "whiskers" ? pMove : wMove, judgeMem, r => { }, ctx));

        // level-ups get their own little moment
        if (wLevel) yield return StartCoroutine(Speak("whiskers", "level_up", judgeMem, r => { }, ScoreText()));
        if (pLevel) yield return StartCoroutine(Speak("purr", "level_up", judgeMem, r => { }, ScoreText()));

        busy = false;
        HandleInterrupt();
    }

    // works out who you picked: names first, small model if unclear
    IEnumerator ClassifyVerdict(string line, System.Action<string> onDone)
    {
        string low = line.ToLower();
        bool w = low.Contains("whisker");
        bool p = low.Contains("purr") || low.Contains("pur ");
        if (w && !p) { onDone("WHISKERS"); yield break; }
        if (p && !w) { onDone("PURR"); yield break; }

        string sys = "You read a verdict. Answer only WHISKERS, PURR, BOTH or NEITHER.";
        string q = "The user was asked whether Whiskers or Purr deserves a point. They said: \"" + line +
                   "\"\nWho did they give the point to? Answer only WHISKERS, PURR, BOTH or NEITHER.";
        string ans = null;
        yield return StartCoroutine(llm.Ask(sys, q, r => ans = r, 0.1f, judgeModel, "low"));
        string a = ans == null ? "NEITHER" : ans.Trim().ToUpper();
        onDone(a.StartsWith("WHISKERS") ? "WHISKERS" : a.StartsWith("PURR") ? "PURR" : a.StartsWith("BOTH") ? "BOTH" : "NEITHER");
    }

    // ---------- treats ----------
    // "treat for whiskers", "give purr a flower", "here's a fish" → which cat, or null if not a treat
    static string TreatTarget(string line)
    {
        string low = line.ToLower();
        bool treatWord = low.Contains("treat") || low.Contains("fish") || low.Contains("flower");
        if (!treatWord) return null;
        bool w = low.Contains("whisker") || low.Contains("fish");
        bool p = low.Contains("purr") || low.Contains("flower");
        if (w && !p) return "whiskers";
        if (p && !w) return "purr";
        return null; // unclear, treat it as normal talk
    }

    IEnumerator TreatRound(string line, string cat)
    {
        busy = true;
        AddHistory(userName + ": " + line);
        bool leveled = memory != null && memory.AddXP(cat, 1);
        Debug.Log("TREAT for " + Label(cat) + (memory != null ? " | XP now " + memory.GetXP(cat) : ""));

        string mem = recall != null ? recall.BuildContext(line) : "(nothing yet)";
        string ctx = ScoreText();
        yield return StartCoroutine(Speak(cat, "treat_got", mem, r => { }, ctx));
        yield return StartCoroutine(Speak(Other(cat), "treat_jealous", mem, r => { }, ctx));
        if (leveled) yield return StartCoroutine(Speak(cat, "level_up", mem, r => { }, ScoreText()));

        busy = false;
        HandleInterrupt();
    }

    // ---------- overhearing ----------
    public IEnumerator Whisper(string overheardText)
    {
        if (busy) yield break;
        busy = true;
        interruptible = true;

        string mem = recall != null ? recall.BuildContext(overheardText) : "(nothing yet)";
        string ctx = Fill("\n\nWHAT {user} IS SAYING TO SOMEONE ELSE RIGHT NOW (you are overhearing):\n") + overheardText;
        string first = Random.value < 0.6f ? "whiskers" : "purr"; // Whiskers starts gossip more often

        string a = null, b = null;
        yield return StartCoroutine(Speak(first, "whisper", mem, r => a = r, ctx));
        if (interruptLine == null)
            yield return StartCoroutine(Speak(Other(first), "whisper_reply", mem, r => b = r, ctx));

        if (memory != null)
        {
            string about = "overhearing: " + overheardText.Replace("\n", " / ");
            memory.AddCatNote(Label(first), a, about);
            memory.AddCatNote(Label(Other(first)), b, about);
        }

        interruptible = false;
        busy = false;
        HandleInterrupt();
    }

    public IEnumerator Debrief(string transcript)
    {
        if (busy) yield break;
        busy = true;
        interruptible = true;

        string mem = recall != null ? recall.BuildContext(transcript) : "(nothing yet)";
        string ctx = Fill("\n\nTHE CONVERSATION {user} JUST HAD WITH SOMEONE ELSE (you overheard it):\n") + transcript;
        AddHistory("(" + userName + " just finished talking with someone else)");
        string first = Random.value < 0.5f ? "whiskers" : "purr";

        string a = null, b = null;
        yield return StartCoroutine(Speak(first, "debrief", mem, r => a = r, ctx));
        if (interruptLine == null)
            yield return StartCoroutine(Speak(Other(first), "debrief_reply", mem, r => b = r, ctx));

        string w = first == "whiskers" ? a : b;
        string p = first == "purr" ? a : b;
        if (extractor != null)
            StartCoroutine(extractor.Extract(Fill("[Overheard: a conversation {user} had with someone else]\n") + transcript, w, p));

        interruptible = false;
        busy = false;
        HandleInterrupt();
    }

    // ---------- one cat line ----------
    static void SplitTone(string raw, out string tone, out string line)
    {
        tone = "neutral";
        line = raw.Trim();
        if (line.StartsWith("["))
        {
            int close = line.IndexOf(']');
            if (close > 0) { tone = line.Substring(1, close - 1).ToLower(); line = line.Substring(close + 1).Trim(); }
        }
    }

    IEnumerator Judge(string cat, string line, string why, string mem, System.Action<bool> onDone)
    {
        string sys = "You check lines written by a playful cat companion. Answer only YES or NO.";
        string ans = null;
        yield return StartCoroutine(llm.Ask(sys, Rules.JudgeQuestion(cat, line, why, mem), r => ans = r, 0.1f, judgeModel, "low"));
        onDone(string.IsNullOrEmpty(ans) || ans.Trim().ToUpper().StartsWith("YES"));
    }

    IEnumerator Speak(string cat, string move, string mem, System.Action<string> onDone, string extra = "")
    {
        bool isW = cat == "whiskers";
        string name = isW ? "Mr. Whiskers" : "Miss Purr";
        if (!MoveText.ContainsKey(move)) move = "advise";

        string system = Fill((isW ? Personas.WHISKERS : Personas.PURR) + "\n\n" +
                             Rules.For(cat) + "\n\n" + STYLE +
                             "\n\nWHAT YOU REMEMBER ABOUT {user}:\n") + mem + OtherMemories() + CatNotes() + LevelBoost(cat);

        string mine = "";
        if (Rules.Recent(cat).Count > 0)
            mine += "\n\nYour own last lines (do not repeat these):\n" + string.Join("\n", Rules.Recent(cat));
        if (Rules.Recent(Other(cat)).Count > 0)
            mine += "\n\nThe other cat already said (don't repeat their points):\n" + string.Join("\n", Rules.Recent(Other(cat)));

        string prompt = "Conversation so far:\n" + string.Join("\n", history) + extra + mine +
                        "\n\nYOUR MOVE NOW: " + Fill(MoveText[move]) +
                        "\nReply as " + name + ".";

        string raw = null;
        yield return StartCoroutine(llm.Ask(system, prompt, r => raw = r, -1f, catModel, "low"));
        if (string.IsNullOrEmpty(raw)) raw = "[neutral] " + Fallback(isW);

        string tone, line;
        SplitTone(raw, out tone, out line);
        line = Rules.Clean(line);

        string why;
        if (Rules.Tripwire(cat, line, out why))
        {
            bool reallyBad = true;
            yield return StartCoroutine(Judge(cat, line, why, mem, b => reallyBad = b));

            if (reallyBad)
            {
                Debug.Log("RULE: " + name + " draft rejected because " + why + ": " + line);
                string retry = prompt + "\n\nYour draft was: " + line +
                               "\nThat draft is not allowed because " + why +
                               ". Write a different reply that keeps your personality.";
                string raw2 = null;
                yield return StartCoroutine(llm.Ask(system, retry, r => raw2 = r, -1f, catModel, "low"));
                if (!string.IsNullOrEmpty(raw2))
                {
                    SplitTone(raw2, out tone, out line);
                    line = Rules.Clean(line);
                }
            }
            else Debug.Log("RULE: tripwire on " + name + " but judge said fine: " + line);
        }

        // voice: fetch the audio first so bubble, body and sound start together
        var voice = isW ? whiskersVoice : purrVoice;
        AudioClip clip = null;
        if (voice != null) yield return StartCoroutine(voice.Fetch(line, c => clip = c));

        float readTime = pauseBase + line.Split(' ').Length * pausePerWord;
        float talkTime = clip != null ? clip.length / voice.Pitch : readTime;
        bool quiet = move.StartsWith("whisper");

        (isW ? whiskers : purr).Say(line, Mathf.Max(15f, talkTime + 3f));
        var body = isW ? whiskersBody : purrBody;
        if (body != null) body.Express(tone, talkTime);
        if (clip != null) voice.Play(clip, quiet ? 0.5f : 1f);
        lastCatTime = Time.time + talkTime;

        Rules.Remember(cat, line);
        AddHistory(name + ": " + line);
        Debug.Log((isW ? "Whiskers" : "Purr") + " [" + tone + " / " + move + "]: " + line);
        onDone(line);
        yield return new WaitForSeconds(talkTime + 0.4f);
    }

    // ---------- scoreboard on screen (becomes a chalkboard in VR later) ----------
    void OnGUI()
    {
        if (!showScore || memory == null) return;
        var st = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.UpperRight };
        string score = "Whiskers " + memory.data.score.whiskers + " : " + memory.data.score.purr + " Purr";
        string levels = "Lv" + memory.GetLevel("whiskers") + " (" + memory.GetXP("whiskers") + " xp)   " +
                        "Lv" + memory.GetLevel("purr") + " (" + memory.GetXP("purr") + " xp)";
        GUI.Label(new Rect(Screen.width - 520, 20, 500, 40), score, st);
        GUI.Label(new Rect(Screen.width - 520, 50, 500, 40), levels, st);
    }
}