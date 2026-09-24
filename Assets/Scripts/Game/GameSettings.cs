using UnityEngine;

// Player preferences (not part of the save): camera sensitivity, zoom speed, follow mode.
public static class GameSettings
{
    const string SensitivityKey = "cam.sensitivity";
    const string ZoomKey = "cam.zoomSpeed";
    const string FollowKey = "cam.follow";

    static bool loaded;
    static float sensitivity, zoomSpeed;
    static bool follow;

    static void Load()
    {
        if (loaded) return;
        loaded = true;
        sensitivity = PlayerPrefs.GetFloat(SensitivityKey, 1f);
        zoomSpeed = PlayerPrefs.GetFloat(ZoomKey, 1f);
        follow = PlayerPrefs.GetInt(FollowKey, 1) != 0;
    }

    // Multipliers on CameraFollow's base values; 1 = default.
    public static float MouseSensitivity
    {
        get { Load(); return sensitivity; }
        set { Load(); sensitivity = value; PlayerPrefs.SetFloat(SensitivityKey, value); PlayerPrefs.Save(); }
    }

    public static float ZoomSpeed
    {
        get { Load(); return zoomSpeed; }
        set { Load(); zoomSpeed = value; PlayerPrefs.SetFloat(ZoomKey, value); PlayerPrefs.Save(); }
    }

    // Camera swings back behind the truck after the player stops moving the mouse for a while.
    public static bool CameraFollow
    {
        get { Load(); return follow; }
        set { Load(); follow = value; PlayerPrefs.SetInt(FollowKey, value ? 1 : 0); PlayerPrefs.Save(); }
    }
}
