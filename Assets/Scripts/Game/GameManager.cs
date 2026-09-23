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
    public GameUI ui;

    [Tooltip("Truck must be slower than this (m/s) to be put back on its wheels with F.")]
    public float maxFlipSpeed = 3f;

    public int Kills { get; private set; }
    public bool IsGameOver { get; private set; }
    public bool IsPaused => Time.timeScale == 0f;
    public float SurvivalTime => Time.timeSinceLevelLoad;

    Rigidbody truckBody;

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
    }

    void OnDisable()
    {
        bugs.BugKilled -= OnBugKilled;
        truckHealth.Died -= OnTruckDied;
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
        if (!IsPaused && kb.fKey.wasPressedThisFrame) FlipTruck();
    }

    void OnBugKilled(BugManager.Bug bug)
    {
        Kills++;
        experience.Add(bugs.xpPerBug);
    }

    void OnTruckDied()
    {
        IsGameOver = true;
        Time.timeScale = 0f;
        ui.HideLevelUp();
        ui.ShowGameOver(SurvivalTime, Kills, experience.Level);
    }

    public void SetPaused(bool paused)
    {
        if (IsGameOver) return;
        Time.timeScale = paused ? 0f : 1f;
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
