using System.Collections.Generic;
using UnityEngine;

// watches overheard speech and decides when the cats whisper or debrief
public class Ambient : MonoBehaviour
{
    public BrainTest brain;

    [Header("Whispers")]
    public float whisperCooldown = 25f;            // seconds between whispers
    [Range(0f, 1f)] public float whisperChance = 0.5f;
    public int linesBeforeWhisper = 2;

    [Header("Debrief")]
    public float debriefAfter = 20f;               // quiet seconds that end a conversation
    public int minLinesForDebrief = 3;

    readonly List<string> convo = new List<string>();
    float lastHeard = -999f, lastWhisper = -999f;
    int sinceWhisper = 0;

    public void OnOverheard(string text)
    {
        convo.Add(text);
        lastHeard = Time.time;
        sinceWhisper++;

        bool ready = sinceWhisper >= linesBeforeWhisper && Time.time - lastWhisper > whisperCooldown;
        if (ready && !brain.IsBusy && Random.value < whisperChance)
        {
            lastWhisper = Time.time;
            sinceWhisper = 0;
            int from = Mathf.Max(0, convo.Count - 6);
            StartCoroutine(brain.Whisper(string.Join("\n", convo.GetRange(from, convo.Count - from))));
        }
    }

    void Update()
    {
        if (convo.Count == 0 || Time.time - lastHeard < debriefAfter) return;

        if (convo.Count < minLinesForDebrief) { convo.Clear(); return; } // too short to talk about
        if (brain.IsBusy) return;                                       // wait for the cats to finish

        string all = string.Join("\n", convo);
        convo.Clear();
        sinceWhisper = 0;
        StartCoroutine(brain.Debrief(all));
    }
}