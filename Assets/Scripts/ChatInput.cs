using UnityEngine;

public class ChatInput : MonoBehaviour
{
    public BrainTest brain;
    private string text = "";

    void OnGUI()
    {
        GUI.skin.textField.fontSize = 18;
        GUI.skin.button.fontSize = 18;

        GUI.SetNextControlName("chat");
        text = GUI.TextField(new Rect(20, Screen.height - 50, Screen.width - 160, 32), text);

        bool enterPressed = Event.current.type == EventType.KeyDown
            && Event.current.keyCode == KeyCode.Return
            && GUI.GetNameOfFocusedControl() == "chat";

        if (GUI.Button(new Rect(Screen.width - 130, Screen.height - 50, 110, 32), "Send") || enterPressed)
        {
            brain.Talk(text);
            text = "";
        }
    }
}