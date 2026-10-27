using UnityEngine;

// A shoved scenery object (DESTRUCTIBLE_PROPS.md): owns the mesh built for it.
public class LooseProp : MonoBehaviour
{
    public Mesh mesh;

    void OnDestroy() { if (mesh != null) Destroy(mesh); }
}
