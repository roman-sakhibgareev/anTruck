using System;
using System.Collections.Generic;
using UnityEngine;

// Spacer models (blenderAgentDirectory/Spacers): a weapon stands on a stack of 0..N spacers of its
// spacer class; each next spacer goes onto the <name>_Top point of the previous one.
[CreateAssetMenu(menuName = "Truck Prototype/Spacer Catalog", fileName = "SpacerCatalog")]
public class SpacerCatalog : ScriptableObject
{
    [Serializable]
    public class Spacer
    {
        public string id;           // SP_S_025
        public string spacerClass;  // S / M / L / XL
        public float height;
        public float flangeRadius;
        public GameObject model;
    }

    public Spacer[] spacers = new Spacer[0];

    public Spacer Find(string id)
    {
        foreach (var s in spacers)
            if (s.id == id) return s;
        return null;
    }

    // Every stack of up to 'maxPieces' spacers of the class, lowest first; the empty stack comes
    // first. Stacks with the same total height keep only the one with fewer pieces.
    public List<Spacer[]> Stacks(string spacerClass, int maxPieces = 2)
    {
        var pieces = new List<Spacer>();
        foreach (var s in spacers)
            if (s.spacerClass == spacerClass && s.model != null) pieces.Add(s);
        pieces.Sort((a, b) => b.height.CompareTo(a.height));

        var result = new List<Spacer[]> { new Spacer[0] };
        var seen = new HashSet<int> { 0 };
        void Add(Spacer[] stack)
        {
            float h = 0f;
            foreach (var s in stack) h += s.height;
            int key = Mathf.RoundToInt(h * 100f);
            if (seen.Add(key)) result.Add(stack);
        }
        foreach (var a in pieces) Add(new[] { a });
        if (maxPieces >= 2)
            for (int i = 0; i < pieces.Count; i++)
                for (int j = i; j < pieces.Count; j++)
                    Add(new[] { pieces[i], pieces[j] });
        result.Sort((x, y) => Height(x).CompareTo(Height(y)));
        return result;
    }

    public static float Height(Spacer[] stack)
    {
        float h = 0f;
        foreach (var s in stack) h += s.height;
        return h;
    }
}
