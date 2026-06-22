using UnityEngine;

public class SafeAreaFitter : MonoBehaviour
{
    RectTransform rect;
    Rect lastSafeArea;

    void Awake()
    {
        rect = GetComponent<RectTransform>();
        Apply();
    }

    void Update() => Apply();

    void Apply()
    {
        Rect safe = Screen.safeArea;
        if (safe == lastSafeArea) return;
        lastSafeArea = safe;

        Vector2 size = new(Screen.width, Screen.height);
        rect.anchorMin = safe.position / size;
        rect.anchorMax = (safe.position + safe.size) / size;
    }
}