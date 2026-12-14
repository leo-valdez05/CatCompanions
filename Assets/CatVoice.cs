using System.Collections;
using System.IO;
using UnityEngine;

// one per cat: fetches and plays its voice, from the cat's position
// tries Groq first (optional); if that fails, falls back to the free offline Windows voice
[RequireComponent(typeof(AudioSource))]
public class CatVoice : MonoBehaviour
{
    public LLMClient llm;
    public string voice = "troy";   // Groq voice: troy, austin, hannah
    public float pitch = 1.1f;      // pitch for the Groq voice
    public bool useVoice = true;    // untick to go back to text only
    public bool tryGroqFirst = true; // untick when the Groq voice limit is used up (no waiting)

    [Header("Offline backup (Windows voices)")]
    public bool useWindowsFallback = true;
    public string windowsVoice = "Microsoft David Desktop"; // Purr: "Microsoft Zira Desktop"
    public float windowsPitch = 1.25f;                       // higher = more cat-like
    [Range(-10, 10)] public int windowsRate = 1;             // speaking speed

    // shared by both cats: after a Groq failure, skip it for a while
    static float groqBlockedUntil = -1f;
    const float groqCooldown = 300f;

    AudioSource src;
    float currentPitch;
    public float Pitch => currentPitch;

    void Awake()
    {
        src = GetComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = 1f;  // 3D: sound comes from the cat
        src.minDistance = 0.5f;
        src.dopplerLevel = 0f;  // floating cats shouldn't change pitch as they move
        currentPitch = pitch;
    }

    public IEnumerator Fetch(string text, System.Action<AudioClip> onDone)
    {
        if (!useVoice) { onDone(null); yield break; }

        AudioClip clip = null;

        // 1. Groq voice, unless switched off or it failed recently
        if (tryGroqFirst && llm != null && Time.time >= groqBlockedUntil)
        {
            yield return StartCoroutine(llm.Speech(text, voice, c => clip = c));
            if (clip != null) { currentPitch = pitch; onDone(clip); yield break; }
            groqBlockedUntil = Time.time + groqCooldown;
            Debug.Log("Groq voice failed, using the Windows voice for the next 5 minutes");
        }

        // 2. offline Windows voice
        if (useWindowsFallback)
        {
            yield return StartCoroutine(WindowsSpeak(text, c => clip = c));
            if (clip != null) { currentPitch = windowsPitch; onDone(clip); yield break; }
        }

        onDone(null); // no voice at all: the cat just shows its bubble
    }

    // runs Windows' built-in speech engine in the background and loads the WAV it writes
    IEnumerator WindowsSpeak(string text, System.Action<AudioClip> onDone)
    {
        if (Application.platform != RuntimePlatform.WindowsEditor && Application.platform != RuntimePlatform.WindowsPlayer)
        { onDone(null); yield break; }

        string id = System.Guid.NewGuid().ToString("N");
        string dir = Application.temporaryCachePath;
        string txtPath = Path.Combine(dir, "cat_" + id + ".txt");
        string wavPath = Path.Combine(dir, "cat_" + id + ".wav");
        File.WriteAllText(txtPath, text, System.Text.Encoding.UTF8);

        // the line is read from a file, so nothing the cat says can break the command
        string script =
            "Add-Type -AssemblyName System.Speech; " +
            "$s = New-Object System.Speech.Synthesis.SpeechSynthesizer; " +
            "try { $s.SelectVoice('" + windowsVoice + "') } catch {}; " +
            "$s.Rate = " + windowsRate + "; " +
            "$t = Get-Content -Raw -Encoding UTF8 '" + txtPath + "'; " +
            "$s.SetOutputToWaveFile('" + wavPath + "'); $s.Speak($t); $s.Dispose()";
        string encoded = System.Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));

        var task = System.Threading.Tasks.Task.Run(() =>
        {
            var psi = new System.Diagnostics.ProcessStartInfo("powershell",
                "-NoProfile -NonInteractive -EncodedCommand " + encoded)
            { CreateNoWindow = true, UseShellExecute = false };
            using (var p = System.Diagnostics.Process.Start(psi)) { p.WaitForExit(20000); }
        });
        while (!task.IsCompleted) yield return null;

        AudioClip clip = null;
        if (File.Exists(wavPath))
        {
            clip = LLMClient.WavToClip(File.ReadAllBytes(wavPath));
            try { File.Delete(wavPath); } catch { }
        }
        try { File.Delete(txtPath); } catch { }
        if (clip == null) Debug.LogError("Windows voice failed");
        onDone(clip);
    }

    public void Play(AudioClip clip, float volume = 1f)
    {
        src.Stop();
        src.pitch = currentPitch;
        src.volume = volume;
        src.clip = clip;
        src.Play();
    }

    public void Stop() { if (src != null) src.Stop(); }
}