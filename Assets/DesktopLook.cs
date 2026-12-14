using UnityEngine;
using UnityEngine.InputSystem;

// desktop testing only: hold right-click and move the mouse to look around
public class DesktopLook : MonoBehaviour
{
    public float sensitivity = 0.15f;
    float yaw, pitch;

    void Update()
    {
        var m = Mouse.current;
        if (m == null || !m.rightButton.isPressed) return;

        Vector2 d = m.delta.ReadValue();
        yaw += d.x * sensitivity;
        pitch = Mathf.Clamp(pitch - d.y * sensitivity, -70f, 70f);
        transform.localRotation = Quaternion.Euler(pitch, yaw, 0f);
    }
}