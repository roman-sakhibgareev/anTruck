using UnityEngine;

// Dev-only: a player started with "-rocketstress [-ants N]" starts a new game in scratch slot 3, runs RocketStressTest
// (result file: persistentDataPath/rocket_stress_x1.txt) and quits. Used to measure a development build without the editor.
public class RocketStressAuto : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var args = System.Environment.GetCommandLineArgs();
        int ants = 600;
        bool on = false;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "-rocketstress") on = true;
            if (args[i] == "-ants" && i + 1 < args.Length) int.TryParse(args[i + 1], out ants);
        }
        if (!on) return;
        var go = new GameObject("RocketStressAuto");
        DontDestroyOnLoad(go);
        go.AddComponent<RocketStressAuto>().ants = ants;
    }

    int ants;
    float clock;
    int stage;

    void Update()
    {
        clock += Time.unscaledDeltaTime;
        var gm = GameManager.Instance;
        if (stage == 0 && gm != null && clock > 5f)
        {
            Application.runInBackground = true;
            gm.NewGame(3);
            stage = 1; clock = 0f;
        }
        else if (stage == 1 && gm != null && gm.IsStarted && clock > 12f)
        {
            RocketStressTest.Run(1f, ants);
            stage = 2; clock = 0f;
        }
        else if (stage == 2 && clock > 5f && !RocketStressTest.Running)
        {
            Application.Quit();
            stage = 3;
        }
        if (clock > 900f) Application.Quit();
    }
}
