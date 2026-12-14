using UnityEngine;

// moves the 3D cat model to show emotion; sits on the model, under the floating object
public class CatBody : MonoBehaviour
{
    [Header("Tuning")]
    public float moveAmount = 0.3f;    // how far it moves (tune to your scale)
    public float moodSpeed = 6f;       // how fast it switches poses
    public float breatheSpeed = 2f;
    public float breatheAmount = 0.02f;
    public bool flipLean = false;      // tick if leaning/drooping goes the wrong way

    Vector3 basePos, baseScale;
    Quaternion baseRot;

    string mood = "neutral";
    float moodUntil, talkUntil;

    Vector3 posOff, rotOff;
    float scaleMul = 1f;

    void Start()
    {
        basePos = transform.localPosition;
        baseScale = transform.localScale;
        baseRot = transform.localRotation;
    }

    // called when the cat speaks: tone from the [tag], seconds = how long the line stays up
    public void Express(string tone, float seconds)
    {
        mood = tone;
        talkUntil = Time.time + seconds;
        moodUntil = Time.time + seconds + 2f; // hold the emotion a bit after talking
    }

    void Update()
    {
        if (Time.time > moodUntil) mood = "neutral";
        float t = Time.time;
        float lean = flipLean ? -1f : 1f;

        // target pose for each emotion
        Vector3 p = Vector3.zero, r = Vector3.zero;
        float s = 1f;
        switch (mood)
        {
            case "smirk":   r = new Vector3(0, 0, 12f); s = 1.03f; break;                 // cocky tilt
            case "puff":    r = new Vector3(-10f * lean, 35f, 0); s = 1.2f; break;        // swell, chin up, turn away
            case "worried": p = new Vector3(0, -0.3f, 0); r = new Vector3(15f * lean, 0, 0); s = 0.92f; break; // droop
            case "soft":    p = new Vector3(0, 0, 0.3f); r = new Vector3(8f * lean, 0, 0); break; // lean in
            case "angry":   s = 1.08f; break;
            case "happy":   s = 1.05f; break;
        }

        // glide toward the pose
        float k = moodSpeed * Time.deltaTime;
        posOff = Vector3.Lerp(posOff, p, k);
        rotOff = Vector3.Lerp(rotOff, r, k);
        scaleMul = Mathf.Lerp(scaleMul, s, k);

        // fast wiggles added on top
        Vector3 extraPos = Vector3.zero, extraRot = Vector3.zero;
        if (mood == "happy") extraPos.y = Mathf.Abs(Mathf.Sin(t * 7f)) * 0.4f;  // hops
        if (mood == "angry") extraRot.y = Mathf.Sin(t * 40f) * 6f;            // shake

        // breathing, plus squash-bounce while talking
        float squash = Mathf.Sin(t * breatheSpeed) * breatheAmount;
        if (Time.time < talkUntil) squash += Mathf.Sin(t * 12f) * 0.04f;

        transform.localPosition = basePos + (posOff + extraPos) * moveAmount;
        transform.localRotation = baseRot * Quaternion.Euler(rotOff + extraRot);
        transform.localScale = new Vector3(baseScale.x * scaleMul,
                                           baseScale.y * scaleMul * (1f + squash),
                                           baseScale.z * scaleMul);
    }
}