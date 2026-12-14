using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

// listens to the mic, cuts speech into clips, transcribes, and routes it
public class MicListener : MonoBehaviour
{
    public LLMClient llm;
    public BrainTest brain;
    public Ambient ambient;
    public bool listening = true;

    [Header("Voice detection (tune Threshold with Current Level)")]
    public float threshold = 0.01f;   // how loud counts as speech
    public float silenceToEnd = 1.2f; // pause that ends a sentence
    public float minSpeech = 0.4f;    // ignore shorter sounds
    public float maxSpeech = 15f;     // cut very long speech
    [SerializeField] float currentLevel; // watch this while talking

    [Header("Routing")]
    public float followUpWindow = 10f; // seconds after cats talk where you don't need their name
    public bool aloneMode = false;     // tick when nobody else is around: everything goes to the cats
    public string checkModel = "openai/gpt-oss-20b";
    public string[] names = { "whiskers", "whisker", "purr", "pur" };
    public List<string> overheard = new List<string>();

    const int RATE = 16000;
    AudioClip clip;
    string device;
    int lastPos;
    bool speaking;
    float silentFor;
    bool pttActive = false; // holding Right Ctrl = talking to the cats
    readonly List<float> buf = new List<float>();

    void Start()
    {
        if (Microphone.devices.Length == 0) { Debug.LogError("No microphone found"); enabled = false; return; }
        device = Microphone.devices[0];
        clip = Microphone.Start(device, true, 10, RATE);
        Debug.Log("Mic listening: " + device);
    }

    void Update()
    {
        if (clip == null) return;
        int pos = Microphone.GetPosition(device);
        if (pos == lastPos) return;

        // read the new samples since last frame (the mic buffer loops)
        float[] chunk;
        if (pos > lastPos)
        {
            chunk = new float[pos - lastPos];
            clip.GetData(chunk, lastPos);
        }
        else
        {
            var a = new float[clip.samples - lastPos];
            clip.GetData(a, lastPos);
            var b = new float[pos];
            if (pos > 0) clip.GetData(b, 0);
            chunk = new float[a.Length + b.Length];
            a.CopyTo(chunk, 0);
            b.CopyTo(chunk, a.Length);
        }
        lastPos = pos;

        currentLevel = RMS(chunk);
        if (!listening) { speaking = false; buf.Clear(); return; }

        // push-to-talk: hold Right Ctrl, everything you say goes straight to the cats
        bool ptt = Keyboard.current != null && Keyboard.current.rightCtrlKey.isPressed;
        if (ptt)
        {
            if (!pttActive) { pttActive = true; speaking = false; buf.Clear(); }
            buf.AddRange(chunk);
            return;
        }
        if (pttActive)
        {
            pttActive = false;
            var held = buf.ToArray();
            buf.Clear();
            if (held.Length > RATE * 0.3f) StartCoroutine(Send(held, true));
            return;
        }

        // ignore the mic while a cat is talking, so we don't "overhear" the cats
        if (brain != null && Time.time < brain.lastCatTime + 0.3f) { speaking = false; buf.Clear(); return; }

        // hands-free: detect speech by loudness
        if (currentLevel > threshold) { speaking = true; silentFor = 0f; }
        if (speaking)
        {
            buf.AddRange(chunk);
            if (currentLevel <= threshold) silentFor += (float)chunk.Length / RATE;
            if (silentFor >= silenceToEnd || buf.Count >= maxSpeech * RATE) Finish();
        }
    }

    void Finish()
    {
        speaking = false;
        silentFor = 0f;
        float dur = (float)buf.Count / RATE;
        var samples = buf.ToArray();
        buf.Clear();
        if (dur < minSpeech + silenceToEnd) return; // just a noise
        StartCoroutine(Send(samples));
    }

    IEnumerator Send(float[] samples, bool toCats = false)
    {
        string text = null;
        yield return StartCoroutine(llm.Transcribe(ToWav(samples), t => text = t));
        if (string.IsNullOrWhiteSpace(text) || IsJunk(text)) yield break;

        if (toCats)
        {
            Debug.Log("YOU (push-to-talk) → cats: " + text);
            brain.Talk(text);
        }
        else yield return StartCoroutine(Route(text));
    }

    IEnumerator Route(string text)
    {
        string low = text.ToLower();
        bool named = false;
        foreach (var n in names) if (low.Contains(n)) { named = true; break; }
        bool replying = Time.time - brain.lastCatTime < followUpWindow;

        bool toCats = named || replying || aloneMode;
        if (!toCats) yield return StartCoroutine(IsForCats(text, b => toCats = b));

        if (toCats)
        {
            Debug.Log("YOU → cats: " + text);
            brain.Talk(text);
        }
        else
        {
            overheard.Add(System.DateTime.Now.ToString("HH:mm:ss") + " " + text);
            Debug.Log("OVERHEARD: " + text);
            if (ambient != null) ambient.OnOverheard(text);
        }
    }

    // asks a small model: is he talking to the cats or to someone else?
    IEnumerator IsForCats(string text, System.Action<bool> onDone)
    {
        int from = Mathf.Max(0, overheard.Count - 3);
        string recent = overheard.Count > 0 ? string.Join("\n", overheard.GetRange(from, overheard.Count - from)) : "(nothing)";

        string sys = "You decide who a person is speaking to. Answer only CATS or OTHER.";
        string q = "The person has two floating AI cat companions named Whiskers and Purr. Other people may be nearby.\n" +
                   "Things they recently said to other people:\n" + recent +
                   "\n\nThey just said: \"" + text + "\"\n" +
                   "Are they talking to the cats or to another person? If it's a greeting or question with nobody else clearly involved, say CATS. Answer only CATS or OTHER.";

        string ans = null;
        yield return StartCoroutine(llm.Ask(sys, q, r => ans = r, 0.1f, checkModel, "low"));
        onDone(ans != null && ans.Trim().ToUpper().StartsWith("CATS"));
    }

    // on-screen hint
    void OnGUI()
    {
        var style = new GUIStyle(GUI.skin.label) { fontSize = 20 };
        string s = pttActive ? "🎙 Talking to the cats..." : "👂 Cats are listening (hold Right Ctrl to talk to them)";
        GUI.Label(new Rect(20, 20, 700, 40), s, style);
    }

    // Whisper sometimes "hears" these in background noise
    static bool IsJunk(string t)
    {
        string s = t.Trim().ToLower().TrimEnd('.', '!', '?');
        return s.Length < 2 || s == "you" || s == "thank you" || s == "thanks for watching" || s == "bye";
    }

    static float RMS(float[] s)
    {
        if (s.Length == 0) return 0f;
        double sum = 0;
        foreach (var x in s) sum += x * x;
        return Mathf.Sqrt((float)(sum / s.Length));
    }

    static byte[] ToWav(float[] s)
    {
        using (var ms = new MemoryStream())
        using (var w = new BinaryWriter(ms))
        {
            int bytes = s.Length * 2;
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            w.Write(36 + bytes);
            w.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
            w.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
            w.Write(16);           // header size
            w.Write((short)1);     // PCM
            w.Write((short)1);     // mono
            w.Write(RATE);
            w.Write(RATE * 2);     // bytes per second
            w.Write((short)2);     // bytes per sample
            w.Write((short)16);    // bits per sample
            w.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            w.Write(bytes);
            foreach (var f in s) w.Write((short)(Mathf.Clamp(f, -1f, 1f) * short.MaxValue));
            return ms.ToArray();
        }
    }
}