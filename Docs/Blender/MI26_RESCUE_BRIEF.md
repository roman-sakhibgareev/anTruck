# Mi-26 rescue helicopter asset

Delivered `Assets/Resources/Rescue/Mi26.fbx`; Blender collection source `Docs/Blender/sources/Mi26Rescue.blend`; reproducible geometry script `Docs/Blender/scripts/build_mi26_rescue.py`.

The 2026-11-16 revision replaces the primitive first draft with a long lofted cargo fuselage, blunt glazed cockpit, twin roof nacelles/intakes/exhausts, upswept tail, swept fin, stabilizer, portholes, crew door, ramp seams, heavy tricycle gear, and tapered eight-blade main/five-blade tail rotors. Dimensions are game approximations, not a manufacturing replica. No unrelated Blender objects were changed.

References used for silhouette/proportion: [Mi-26 orthographic drawing](https://commons.wikimedia.org/wiki/File:Mil_Mi-26_Line_Drawing.svg), [Mi-26 at MAKS-2009](https://commons.wikimedia.org/wiki/File:Mil_Mi-26_on_the_MAKS-2009_(01).jpg).

## Coordinate contract

- Blender metres, nose -Y, Z up. Export uses FBX -Z forward / Y up. Verify imported basis before setting runtime flight yaw; do not assume rotor local axes were baked.
- Root `Mi26Rescue`, ground under the aircraft at zero; main rotor radius 16 m; mesh bounds approximately 32 x 41.55 x 13.49 m including rotating blades.
- `MainRotor`: Blender position (0,-2.1,8.55), blade geometry entirely pivot-local XY; rotate around Blender local Z.
- `TailRotor`: Blender position (0.72,20.3,10.4), blade geometry entirely pivot-local YZ; rotate around Blender local X.
- `Sling_0..3`: Blender X +/-1.5, Y +/-2.5, Z 1.25.
- Blade surfaces have applied export thickness, outward hull normals recalculated, materials use `Mi26_` prefix.

Blender three-quarter, side, front and top views inspected before export. Unity heading, material conversion, rotor spin and pickup/return screenshots remain the runtime integrator's verification responsibility.
