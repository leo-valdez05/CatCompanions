using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

public class LLMClient : MonoBehaviour
{
    public int maxTokens = 800;
    public float temperature = 0.9f;
    public bool logRaw = false; // turn on only when debugging

    private LLMConfig config;

    void Awake()
    {
        string path = Path.Combine(Application.dataPath, "..", "llm_config.json");
        if (!File.Exists(path))
        {
            Debug.LogError("llm_config.json not found next to the Assets folder");
            return;
        }
        config = JsonUtility.FromJson<LLMConfig>(File.ReadAllText(path));
    }

    // only gpt-oss models understand reasoning_effort; others reject it
    static bool IsReasoningModel(string model) => model.StartsWith("openai/gpt-oss");

    // ---------- chat ----------
    public IEnumerator Ask(string system, string user, Action<string> onDone,
        float temperatureOverride = -1f, string modelOverride = null, string reasoningOverride = null)
    {
        if (config == null) { onDone?.Invoke(null); yield break; }

        string model = string.IsNullOrEmpty(modelOverride) ? config.model : modelOverride;
        float temp = temperatureOverride >= 0 ? temperatureOverride : temperature;
        var msgs = new[]
        {
            new ChatMessage { role = "system", content = system },
            new ChatMessage { role = "user", content = user }
        };

        // two request shapes: with reasoning_effort for gpt-oss, without for everything else
        string json;
        if (IsReasoningModel(model))
            json = JsonUtility.ToJson(new ReasoningRequest
            {
                model = model, max_tokens = maxTokens, temperature = temp, messages = msgs,
                reasoning_effort = string.IsNullOrEmpty(reasoningOverride) ? "low" : reasoningOverride
            });
        else
            json = JsonUtility.ToJson(new ChatRequest
            {
                model = model, max_tokens = maxTokens, temperature = temp, messages = msgs
            });

        string url = config.baseUrl.TrimEnd('/') + "/chat/completions";

        using (var www = new UnityWebRequest(url, "POST"))
        {
            www.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
            www.downloadHandler = new DownloadHandlerBuffer();
            www.SetRequestHeader("Content-Type", "application/json");
            www.SetRequestHeader("Authorization", "Bearer " + config.apiKey);
            www.timeout = 30;

            yield return www.SendWebRequest();

            if (www.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError("LLM call failed (" + model + "): " + www.error + "\n" + www.downloadHandler.text);
                onDone?.Invoke(null);
                yield break;
            }
            if (logRaw) Debug.Log("RAW REPLY: " + www.downloadHandler.text);

            // never crash on a weird reply, just hand back null
            string content = null;
            try
            {
                var resp = JsonUtility.FromJson<ChatResponse>(www.downloadHandler.text);
                if (resp != null && resp.choices != null && resp.choices.Length > 0 && resp.choices[0].message != null)
                    content = resp.choices[0].message.content;
            }
            catch (Exception e) { Debug.LogError("Bad LLM reply: " + e.Message); }

            onDone?.Invoke(string.IsNullOrWhiteSpace(content) ? null : content.Trim());
        }
    }

    // ---------- speech to text ----------
    public IEnumerator Transcribe(byte[] wav, Action<string> onDone, string model = "whisper-large-v3-turbo")
    {
        if (config == null) { onDone?.Invoke(null); yield break; }

        var form = new List<IMultipartFormSection>
        {
            new MultipartFormFileSection("file", wav, "audio.wav", "audio/wav"),
            new MultipartFormDataSection("model", model),
            new MultipartFormDataSection("language", "en"),
            new MultipartFormDataSection("response_format", "json")
        };
        string url = config.baseUrl.TrimEnd('/') + "/audio/transcriptions";

        using (var www = UnityWebRequest.Post(url, form))
        {
            www.SetRequestHeader("Authorization", "Bearer " + config.apiKey);
            www.timeout = 30;
            yield return www.SendWebRequest();

            if (www.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError("Transcribe failed: " + www.error + "\n" + www.downloadHandler.text);
                onDone?.Invoke(null);
                yield break;
            }
            var r = JsonUtility.FromJson<TranscriptResponse>(www.downloadHandler.text);
            onDone?.Invoke(r != null && r.text != null ? r.text.Trim() : null);
        }
    }

    // ---------- text to speech ----------
    public IEnumerator Speech(string text, string voice, Action<AudioClip> onDone, string model = "canopylabs/orpheus-v1-english")
    {
        if (config == null || string.IsNullOrWhiteSpace(text)) { onDone?.Invoke(null); yield break; }

        string json = JsonUtility.ToJson(new SpeechRequest { model = model, input = text, voice = voice, response_format = "wav" });
        string url = config.baseUrl.TrimEnd('/') + "/audio/speech";

        using (var www = new UnityWebRequest(url, "POST"))
        {
            www.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
            www.downloadHandler = new DownloadHandlerBuffer();
            www.SetRequestHeader("Content-Type", "application/json");
            www.SetRequestHeader("Authorization", "Bearer " + config.apiKey);
            www.timeout = 30;
            yield return www.SendWebRequest();

            if (www.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError("Speech failed: " + www.error + "\n" + www.downloadHandler.text);
                onDone?.Invoke(null);
                yield break;
            }
            onDone?.Invoke(WavToClip(www.downloadHandler.data));
        }
    }

    // turns WAV bytes into a Unity AudioClip (16-bit PCM); CatVoice uses it for the Windows voice too
    public static AudioClip WavToClip(byte[] b) // public
    {
        if (b == null || b.Length < 44 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF") return null;

        int channels = 1, rate = 24000, bits = 16, dataStart = -1, dataLen = 0, pos = 12;
        while (pos + 8 <= b.Length)
        {
            string id = Encoding.ASCII.GetString(b, pos, 4);
            int size = BitConverter.ToInt32(b, pos + 4);
            if (id == "fmt ")
            {
                channels = BitConverter.ToInt16(b, pos + 10);
                rate = BitConverter.ToInt32(b, pos + 12);
                bits = BitConverter.ToInt16(b, pos + 22);
            }
            else if (id == "data")
            {
                dataStart = pos + 8;
                dataLen = (size <= 0 || size > b.Length - dataStart) ? b.Length - dataStart : size;
                break;
            }
            pos += 8 + size + (size % 2);
        }
        if (dataStart < 0 || bits != 16) { Debug.LogError("Unsupported WAV format"); return null; }

        int n = dataLen / 2;
        var samples = new float[n];
        for (int i = 0; i < n; i++) samples[i] = BitConverter.ToInt16(b, dataStart + i * 2) / 32768f;

        var clip = AudioClip.Create("catVoice", n / channels, channels, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}

[Serializable] public class LLMConfig { public string baseUrl; public string apiKey; public string model; }
[Serializable] public class ChatMessage { public string role; public string content; }
[Serializable] public class ChatRequest { public string model; public int max_tokens; public float temperature; public ChatMessage[] messages; }
[Serializable] public class ReasoningRequest { public string model; public int max_tokens; public float temperature; public string reasoning_effort; public ChatMessage[] messages; }
[Serializable] public class ChatChoice { public ChatMessage message; }
[Serializable] public class ChatResponse { public ChatChoice[] choices; }
[Serializable] public class TranscriptResponse { public string text; }
[Serializable] public class SpeechRequest { public string model; public string input; public string voice; public string response_format; }