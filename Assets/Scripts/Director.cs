using System;
using System.Collections;
using UnityEngine;

[Serializable]
public class Plan
{
    public string leader;
    public string whiskersMove;
    public string purrMove;
    public bool serious;
    public bool pushback;
    public bool clash;        // their takes collide, or one jabbed the other
    public string sidedWith;  // "whiskers", "purr" or "" if the user backed one cat
    public bool question;     // user asked a direct question
    public bool goodbye;      // user is leaving
    public bool quarrel;      // decided in code, not by the AI
}

public class Director : MonoBehaviour
{
    public LLMClient llm;
    public string model = "openai/gpt-oss-20b";
    [Range(0f, 1f)] public float tangentChance = 0.2f; // how often one cat briefly brings up something else

    private int calmRounds = 0;
    private bool lastRoundQuarrel = false;
    private string lastW = "", lastP = "";

    static readonly string[] Moves = {
        "advise", "ask", "comfort", "roast", "scold_then_help", "sulk_advise", "agree",
        "side_with_user", "clap_back", "tease_cat", "tangent", "goodbye" };

    const string SYSTEM = @"You plan the next round of a conversation between a user and two floating cats:
whiskers is bold, sarcastic and roasts the user. purr is kind and caring. They are rivals who bicker.
Read the conversation and decide:
leader: which cat speaks first (whiskers or purr).
whiskersMove and purrMove, each one of: advise, ask, comfort, roast, scold_then_help, sulk_advise, agree, side_with_user, clap_back, tease_cat.
  side_with_user = back the user up against the other cat. clap_back = defend yourself to the other cat. tease_cat = poke the other cat.
serious: true if the user is talking about something genuinely serious, sad or scary.
pushback: true if the user is telling Whiskers off or asking him to stop and actually help.
clash: true if the two cats would clearly disagree about this, or one just jabbed the other.
sidedWith: whiskers or purr if the user just agreed with or backed one cat over the other, otherwise empty.
question: true if the user asked the cats a direct question.
goodbye: true if the user is ending the conversation or saying bye.
When clash is true, give them contrasting moves. Mix it up.
Judge pushback, sidedWith, question and goodbye from the user's LATEST line only, not older lines.
Output ONLY JSON like {""leader"":""whiskers"",""whiskersMove"":""roast"",""purrMove"":""comfort"",""serious"":false,""pushback"":false,""clash"":false,""sidedWith"":"""",""question"":false,""goodbye"":false}";

    public IEnumerator Decide(string conversation, Action<Plan> onDone)
    {
        string raw = null;
        yield return StartCoroutine(llm.Ask(SYSTEM, conversation, r => raw = r, 0.3f, model, "low"));

        Plan p = Parse(raw);
        Enforce(p);
        Debug.Log("Director: " + p.leader + " first | whiskers=" + p.whiskersMove + " purr=" + p.purrMove +
                  " serious=" + p.serious + " pushback=" + p.pushback + " clash=" + p.clash +
                  " sided=" + p.sidedWith + " question=" + p.question + " goodbye=" + p.goodbye + " QUARREL=" + p.quarrel);
        onDone(p);
    }

    Plan Parse(string raw)
    {
        var fallback = new Plan { leader = "whiskers", whiskersMove = "advise", purrMove = "comfort", sidedWith = "" };
        if (string.IsNullOrEmpty(raw)) return fallback;
        int s = raw.IndexOf('{'), e = raw.LastIndexOf('}');
        if (s < 0 || e <= s) return fallback;
        try { return JsonUtility.FromJson<Plan>(raw.Substring(s, e - s + 1)) ?? fallback; }
        catch { return fallback; }
    }

    // your rules, enforced in code so the AI can't ignore them
    void Enforce(Plan p)
    {
        if (p.leader != "purr") p.leader = "whiskers";
        if (Array.IndexOf(Moves, p.whiskersMove) < 0) p.whiskersMove = "advise";
        if (Array.IndexOf(Moves, p.purrMove) < 0) p.purrMove = "comfort";
        if (p.sidedWith != "whiskers" && p.sidedWith != "purr") p.sidedWith = "";

        // no cat repeats its move from last round
        if (p.whiskersMove == lastW) p.whiskersMove = p.whiskersMove == "advise" ? "ask" : "advise";
        if (p.purrMove == lastP) p.purrMove = p.purrMove == "advise" ? "ask" : "advise";

        // user asked a question: both actually answer it
        if (p.question)
        {
            if (p.whiskersMove == "roast" || p.whiskersMove == "comfort" || p.whiskersMove == "tease_cat") p.whiskersMove = "advise";
            if (p.purrMove == "comfort" || p.purrMove == "tease_cat") p.purrMove = "advise";
        }

        // user told Whiskers off: he sulks first, Purr backs the user after him
        if (p.pushback)
        {
            p.whiskersMove = "sulk_advise";
            p.purrMove = "side_with_user";
            p.leader = "whiskers";
            calmRounds = 1;
        }
        else if (calmRounds > 0) { if (p.whiskersMove == "roast") p.whiskersMove = "advise"; calmRounds--; }

        // serious stuff: no roasting, no teasing
        if (p.serious)
        {
            if (p.whiskersMove == "roast" || p.whiskersMove == "tease_cat") p.whiskersMove = "comfort";
            if (p.purrMove == "tease_cat") p.purrMove = "comfort";
        }

        // Whiskers never scolds, Purr never roasts or sulks
        if (p.whiskersMove == "scold_then_help") p.whiskersMove = "advise";
        if (p.purrMove == "roast" || p.purrMove == "sulk_advise") p.purrMove = "comfort";

        // Purr only scolds if Whiskers roasted right before her
        bool whiskersRoastsFirst = p.leader == "whiskers" && p.whiskersMove == "roast";
        if (p.purrMove == "scold_then_help" && !whiskersRoastsFirst) p.purrMove = "advise";

        // the first speaker has no cat line to react to yet
        string firstMove = p.leader == "whiskers" ? p.whiskersMove : p.purrMove;
        if (firstMove == "agree" || firstMove == "clap_back" || firstMove == "tangent")
        {
            if (p.leader == "whiskers") p.whiskersMove = "advise"; else p.purrMove = "advise";
        }

        // sometimes the second cat briefly brings up something else (only when nothing urgent)
        if (!p.serious && !p.question && !p.pushback && !p.goodbye && UnityEngine.Random.value < tangentChance)
        {
            if (p.leader == "whiskers") p.purrMove = "tangent"; else p.whiskersMove = "tangent";
        }

        // user is leaving: both say bye
        if (p.goodbye) { p.whiskersMove = "goodbye"; p.purrMove = "goodbye"; }

        // quarrel: only when they collide or the user picked a side, never when serious, never twice in a row
        p.quarrel = (p.clash || p.sidedWith != "") && !p.serious && !lastRoundQuarrel && !p.goodbye;
        lastRoundQuarrel = p.quarrel;

        lastW = p.whiskersMove;
        lastP = p.purrMove;
    }
}