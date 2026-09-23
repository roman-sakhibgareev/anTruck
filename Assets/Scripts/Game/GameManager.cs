using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    public CarController truck;
    public TruckHealth truckHealth;
    public Experience experience;
    public BugManager bugs;
    public HiveSystem hives;
    public GameUI ui;

    [Tooltip("Truck must be slower than this (m/s) to be put back on its wheels with F.")]
    public float maxFlipSpeed = 3f;

    [Tooltip("Game speeds cycled with F2 (for testing hive growth and expansion).")]
    public float[] timeSpeeds = { 1f, 5f, 10f };

    public int Kills { get; private set; }
    public bool IsGameOver { get; private set; }
    public bool IsPaused { get; private set; }
    public float TimeSpeed => timeSpeeds[speedIndex];
    public float SurvivalTime => Time.timeSinceLevelLoad;

    Rigidbody truckBody;
    int speedIndex;

    void Awake()
    {
        Instance = this;
        Time.timeScale = 1f;
        truckBody = truck.GetComponent<Rigidbody>();
    }

    void OnEnable()
    {
        bugs.BugKilled += OnBugKilled;
        truckHealth.Died += OnTruckDied;
        if (hives != null) hives.StructureDestroyed += OnStructureDestroyed;
    }

    void OnDisable()
    {
        bugs.BugKilled -= OnBugKilled;
        truckHealth.Died -= OnTruckDied;
        if (hives != null) hives.StructureDestroyed -= OnStructureDestroyed;
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        if (IsGameOver)
        {
            if (kb.rKey.wasPressedThisFrame) Restart();
            return;
        }
        if (IsPaused) return;
        if (kb.fKey.wasPressedThisFrame) FlipTruck();
        if (kb.f2Key.wasPressedThisFrame)
        {
            speedIndex = (speedIndex + 1) % timeSpeeds.Length;
            Time.timeScale = TimeSpeed;
        }
    }

    void OnBugKilled(BugManager.Bug bug)
    {
        Kills++;
        experience.Add(bugs.xpPerBug);
    }

    void OnStructureDestroyed(BugGroup structure, int xp)
    {
        experience.Add(xp);
    }

    void OnTruckDied()
    {
        IsGameOver = true;
        IsPaused = true;
        Time.timeScale = 0f;
        ui.HideLevelUp();
        ui.ShowGameOver(SurvivalTime, Kills, experience.Level);
    }

    public void SetPaused(bool paused)
    {
        if (IsGameOver) return;
        IsPaused = paused;
        Time.timeScale = paused ? 0f : TimeSpeed;
    }

    public void Restart()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    // Puts a stuck/overturned truck back upright, keeping its heading.
    void FlipTruck()
    {
        if (truckBody.linearVelocity.magnitude > maxFlipSpeed) return;
        Vector3 forward = Vector3.ProjectOnPlane(truck.transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.ProjectOnPlane(truck.transform.up, Vector3.up);
        truckBody.position = truck.transform.position + Vector3.up * 1.5f;
        truckBody.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
        truckBody.linearVelocity = Vector3.zero;
        truckBody.angularVelocity = Vector3.zero;
    }
}
