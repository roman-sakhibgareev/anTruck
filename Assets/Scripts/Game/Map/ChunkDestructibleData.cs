using UnityEngine;

// Per-chunk records of the destroyable scenery objects (DESTRUCTIBLE_PROPS.md). Written by CountrysideBuilder
// next to the chunk mesh; one record = one tree / fence section / barrel ..., with the index ranges its
// triangles occupy in the chunk's render submeshes and in the Solid collider mesh.
public class ChunkDestructibleData : ScriptableObject
{
    public float mapHalf, chunkSize;
    public int cx, cz;
    public byte[] kind;
    public Vector4[] posR;       // xyz = object centre at its base height, w = radius
    public float[] height;
    public float[] halfX, halfZ, yaw;   // footprint box (half sizes along the object's own axes, yaw in degrees)
    public int[] segStart;       // per record, first segment (length = count + 1)
    public int[] segSub;         // per segment: render submesh
    public int[] segFrom;        // per segment: first index in that submesh's index list
    public int[] segCount;
    public int[] solidFrom;      // per record: range in the Solid mesh index list
    public int[] solidCount;
    public int Count => kind != null ? kind.Length : 0;
}
