using UnityEngine;

public class FloatingCompanion : MonoBehaviour
{
    [Header("Follow")]
    public Transform head;                                  // the player's head (Main Camera for now)
    public Vector3 offset = new Vector3(0.4f, 0.25f, 0.6f); // x = right, y = up, z = forward
    public float followSmoothness = 3f;

    [Header("Bob")]
    public float bobHeight = 0.05f;
    public float bobSpeed = 2f;

    private Vector3 basePos;

    void Start()
    {
        basePos = transform.position;
    }

    void Update()
    {
        // 1. where we WANT to be: beside the head, relative to where it's looking
        Vector3 target = head.position
            + head.right * offset.x
            + Vector3.up * offset.y
            + head.forward * offset.z;

        // 2. glide toward that spot instead of snapping
        basePos = Vector3.Lerp(basePos, target, followSmoothness * Time.deltaTime);

        // 3. add the floating bob on top
        float bob = Mathf.Sin(Time.time * bobSpeed) * bobHeight;
        transform.position = basePos + new Vector3(0, bob, 0);

        // 4. face the player
        transform.LookAt(head);
    }
}