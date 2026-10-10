# Orbs brief: biomass and XP pickups

Design doc: `Docs/Design/ORBS.md`. Agent copy: `blenderAgentDirectory/Props/BRIEF_FROM_UNITY_ORBS.md`.

The glowing pickups dropped by dead ants are the most-seen object in the game and are still tilted cubes. Make proper low-poly models.

| File | What | Size |
|---|---|---|
| `ORB_Bio_A/B/C` | Biomass: lumpy green goo / crystal cluster, 3 distinct silhouettes | ~0.5 m wide |
| `ORB_Xp_A/B/C` | XP: faceted blue gem or energy core, optionally a thin ring around it; 3 silhouettes | ~0.5 m wide |
| `ORB_Bio_Big`, `ORB_Xp_Big` | Optional: bigger, richer versions for large drops | ~0.7 m wide |

- Pivot at the centre of the object; Unity bobs it ~0.6 m above ground and spins it around world Y, so keep it roughly symmetric around the vertical axis.
- Read from a 30 m top-down camera: chunky shapes, strong silhouette, no tiny detail. < 300 tris each.
- Materials: a bright glow material whose name contains `Glow` (e.g. `P_BioGlow`, `P_XpGlow`; Unity multiplies its base colour into emission) and at most one dark/neutral support material. Biomass = green (~0.35, 1, 0.45), XP = blue (~0.3, 0.75, 1).
- Export with `Props/common.py export_fbx()`, 1 unit = 1 m, flat shading. No colliders, no animation.
- Deliver to `Props/Orbs/`; Unity copies to `Assets/Resources/Orbs/`.
