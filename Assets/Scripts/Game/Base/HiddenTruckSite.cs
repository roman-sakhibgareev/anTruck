using UnityEngine;

// One hidden truck on the map: the truck model and the cover standing over it (built into the
// scene by HiddenTruckBuilder; both share the site's origin). The truck is just a prop until
// it is delivered to the base: no engine, no physics, only a box collider so nobody drives
// through it. HiddenTruckSystem drives the phases.
public class HiddenTruckSite : MonoBehaviour
{
    public enum Phase { Hidden, Revealed, Towed, Delivered }

    public string truckId;
    public int copy;                 // 0 = the scene's site, 1.. = extra POI sites cloned at runtime (HiddenTruckSystem)
    public bool Unplaced { get; set; } // an extra copy that found no POI spot: stays off
    public string coverName;
    public Transform truck;
    public Transform cover;
    public BoxCollider coverBox;
    public BoxCollider truckBox;

    // Heading of the parked truck (set by HiddenTruckPlacer), and why the spot was chosen (debug).
    public float Yaw { get; set; }
    public string PlacementNote { get; set; }

    public SecretVehicle parkedVehicle;   // set for a parked copy of the player's old truck (towable, not a map site)

    public Phase PhaseNow { get; private set; }
    public TruckSpec Spec => TruckSpecs.Get(truckId);

    Vector3 coverScale, coverPos;
    float sink = -1f;
    const float SinkTime = 1.4f;

    void Awake()
    {
        Yaw = transform.eulerAngles.y;
        if (cover != null)
        {
            coverScale = cover.localScale;
            coverPos = cover.localPosition;
        }
    }

    // Truck back under its cover at its original place (new game / loaded save).
    public void ResetToHidden()
    {
        sink = -1f;
        PhaseNow = Phase.Hidden;
        gameObject.SetActive(true);
        if (truck != null)
        {
            truck.SetParent(transform, false);
            truck.localPosition = Vector3.zero;
            truck.localRotation = Quaternion.identity;
            truck.gameObject.SetActive(true);
        }
        if (cover != null)
        {
            cover.gameObject.SetActive(true);
            cover.localScale = coverScale;
            cover.localPosition = coverPos;
        }
        if (coverBox != null) coverBox.enabled = true;
        if (truckBox != null) truckBox.enabled = false;
    }

    public void Reveal()
    {
        if (PhaseNow != Phase.Hidden) return;
        PhaseNow = Phase.Revealed;
        sink = 0f;
        if (coverBox != null) coverBox.enabled = false;
        if (truckBox != null) truckBox.enabled = true;
    }

    public void SetTowed(bool towed)
    {
        if (PhaseNow != Phase.Revealed && PhaseNow != Phase.Towed) return;
        PhaseNow = towed ? Phase.Towed : Phase.Revealed;
        if (truckBox != null) truckBox.enabled = !towed;
    }

    // The player climbed out of this truck again: it stands uncovered where they left it, towable once more.
    public void RestoreRevealed(Vector3 pos, float yaw)
    {
        sink = -1f;
        PhaseNow = Phase.Revealed;
        if (cover != null) cover.gameObject.SetActive(false);
        if (coverBox != null) coverBox.enabled = false;
        if (truck != null)
        {
            truck.gameObject.SetActive(true);
            truck.position = pos;
            truck.rotation = Quaternion.Euler(0f, yaw, 0f);
        }
        if (truckBox != null) truckBox.enabled = true;
    }

    public void SetDelivered()
    {
        PhaseNow = Phase.Delivered;
        sink = -1f;
        if (cover != null) cover.gameObject.SetActive(false);
        if (truck != null) truck.gameObject.SetActive(false);
        if (truckBox != null) truckBox.enabled = false;
        if (coverBox != null) coverBox.enabled = false;
    }

    void Update()
    {
        if (sink < 0f || cover == null) return;
        sink += Time.deltaTime / SinkTime;
        float k = Mathf.Clamp01(sink);
        float e = k * k;
        cover.localScale = new Vector3(coverScale.x, Mathf.Lerp(coverScale.y, coverScale.y * 0.02f, e), coverScale.z);
        cover.localPosition = coverPos + Vector3.down * 0.6f * e;
        if (k >= 1f)
        {
            cover.gameObject.SetActive(false);
            sink = -1f;
        }
    }
}
