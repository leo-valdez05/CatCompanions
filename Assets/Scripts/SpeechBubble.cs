using System.Collections;
using TMPro;
using UnityEngine;

public class SpeechBubble : MonoBehaviour
{
    public TMP_Text label;      // the text object above this cat
    public Transform head;      // who to face (Main Camera)
    public string testLine = "";

    private Coroutine hideRoutine;

    void Start()
    {
        label.text = "";
        if (testLine != "") Say(testLine, 4f);
    }

    void LateUpdate()
    {
        label.transform.rotation =
            Quaternion.LookRotation(label.transform.position - head.position);
    }

    public void Say(string line, float seconds)
    {
        label.text = line;
        if (hideRoutine != null) StopCoroutine(hideRoutine);
        hideRoutine = StartCoroutine(HideAfter(seconds));
    }

    IEnumerator HideAfter(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        label.text = "";
    }
}