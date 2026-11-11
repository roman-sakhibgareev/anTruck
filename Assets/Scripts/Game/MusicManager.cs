using UnityEngine;

// Background music: menu / calm (day) / dark (night) / fight. Two sources crossfade; calmMusic1 <-> fightMusic1
// are the same tempo, so switching between them keeps the playback position (seamless).
// Clips live in Resources/Music (see MusicImportSettings).
public class MusicManager : MonoBehaviour
{
    enum Mood { Menu, Calm, Night, Fight }

    const float FadeTime = 2.5f;
    const float FightRadius = 45f;      // living ants this close to the truck = a fight
    const float FightHold = 8f;         // stay in fight music this long after the last ant is gone

    static readonly string[] CalmNames = { "calmMusic1", "calm4", "calm5", "calm12" };
    static readonly string[] FightNames = { "fightMusic1", "fightMusic2", "fightMusic3", "fightWithBeat" };

    public static float Volume = GameSettings.DefaultMusicVolume;  // set from GameSettings by the menu

    AudioSource[] src = new AudioSource[2];
    int cur;                            // index of the audible source
    float fade = 1f;                    // 0..1 progress of the crossfade to src[cur]
    Mood mood = (Mood)(-1);
    float lastFightSeen = -999f;
    float nextCheck;
    string curName = "";
    string pausedName;                  // calm track interrupted by a fight
    float pausedTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (Object.FindAnyObjectByType<GameManager>() == null) return;
        DontDestroyOnLoad(new GameObject("Music", typeof(MusicManager)));
    }

    void Awake()
    {
        Volume = GameSettings.MusicVolume;
        for (int i = 0; i < 2; i++)
        {
            src[i] = gameObject.AddComponent<AudioSource>();
            src[i].playOnAwake = false;
            src[i].spatialBlend = 0f;
            src[i].volume = 0f;
            src[i].ignoreListenerPause = true;
        }
    }

    Mood Wanted()
    {
        var game = GameManager.Instance;
        if (game == null || !game.IsStarted) return Mood.Menu;
        if (Time.unscaledTime >= nextCheck)
        {
            nextCheck = Time.unscaledTime + 0.4f;
            if (EnemyNearby(game)) lastFightSeen = Time.unscaledTime;
        }
        if (Time.unscaledTime - lastFightSeen < FightHold) return Mood.Fight;
        return Mood.Calm;   // the dark night track (Mood.Night) is retired: calm tracks play at night too
    }

    static bool EnemyNearby(GameManager game)
    {
        var ants = AntManager.Instance;
        var truck = game.LocalTruck;
        if (ants == null || truck == null || game.IsTruckDead) return false;
        Vector3 p = truck.transform.position;
        float r2 = FightRadius * FightRadius;
        var list = ants.Alive;
        for (int i = 0; i < list.Count; i++)
        {
            var a = list[i];
            if (!a.alive) continue;
            Vector3 d = a.position - p; d.y = 0f;
            if (d.sqrMagnitude < r2) return true;
        }
        return false;
    }

    bool musicPaused;

    void Update()
    {
        // The Esc pause menu pauses the music (and the crossfade); resumes from the same position.
        var gm = GameManager.Instance;
        bool hold = gm != null && gm.PauseMenuOpen;
        if (hold != musicPaused)
        {
            musicPaused = hold;
            foreach (var s in src) { if (hold) s.Pause(); else s.UnPause(); }
        }
        if (hold) return;

        Mood want = Wanted();
        var active = src[cur];
        bool ended = active.clip != null && !active.isPlaying && mood != (Mood)(-1);
        if (want != mood || ended) Switch(want);

        fade = Mathf.Min(1f, fade + Time.unscaledDeltaTime / FadeTime);
        float v = Volume;
        src[cur].volume = v * fade;
        var other = src[1 - cur];
        other.volume = v * (1f - fade);
        if (fade >= 1f && other.isPlaying) other.Stop();
    }

    static string Pick(string[] names, string avoid)
    {
        string n;
        int guard = 0;
        do { n = names[Random.Range(0, names.Length)]; } while (n == avoid && names.Length > 1 && ++guard < 8);
        return n;
    }

    void Switch(Mood want)
    {
        string name;
        float startTime = 0f;
        switch (want)
        {
            case Mood.Menu: name = "mainmenu2"; break;
            case Mood.Night: name = "dark5"; break;
            case Mood.Fight:
                // Remember the calm track and where it was interrupted, to resume it when the fight is over.
                if (mood == Mood.Calm && System.Array.IndexOf(CalmNames, curName) >= 0) { pausedName = curName; pausedTime = src[cur].time; }
                // Pair with the playing calm track when it has a matching fight track (same tempo: keep the position).
                if (curName == "calmMusic1") { name = "fightMusic1"; startTime = src[cur].time; }
                else if (curName == "calm12") { name = "dark12"; startTime = src[cur].time; }
                else name = Pick(FightNames, curName);
                break;
            default:
                if (mood == Mood.Fight && pausedName != null) { name = pausedName; startTime = pausedTime; }
                else name = Pick(CalmNames, curName);
                break;
        }
        if (want != Mood.Fight) pausedName = null;   // consumed (or irrelevant after menu/night)
        // A track that merely ended while the mood stayed the same: do not repeat it at once (menu/night loop it).
        if (want == mood && (want == Mood.Menu || want == Mood.Night)) { name = curName; startTime = 0f; }

        var clip = Resources.Load<AudioClip>("Music/" + name);
        mood = want;
        if (clip == null) return;
        int next = 1 - cur;
        src[next].clip = clip;
        src[next].time = Mathf.Clamp(startTime, 0f, Mathf.Max(0f, clip.length - 1f));
        src[next].volume = 0f;
        src[next].Play();
        cur = next;
        curName = name;
        fade = 0f;
    }
}
