using UnityEngine;

// Village props for the main menu backdrop (MenuBackdrop): the models can't be found by name at
// runtime, so this asset (Assets/Resources/MenuScenery.asset, filled by Tools > Truck Prototype >
// Build Menu Scenery) holds the references. Missing asset = the backdrop has no villages.
public class MenuScenery : ScriptableObject
{
    [Header("Happy countryside")]
    public GameObject[] happyHouses;
    public GameObject[] happyTrees;
    public GameObject[] happyFields;
    public GameObject[] happyExtras;

    [Header("Infected village")]
    public GameObject[] infestedHouses;
    public GameObject[] infestedTrees;
    public GameObject[] infestedExtras;
}
