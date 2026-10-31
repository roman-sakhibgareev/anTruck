using UnityEditor;
using UnityEngine;

// Import settings for blenderAgentDirectory/Ants (copied to Assets/Models/Ants). Ants: Generic rig, no
// root node, clips Idle / Walk / Run / Sprint / Turn_L / Turn_R loop, Attack / Alert / Death play once.
// Cripple walks (Crawl_NoLeg_L/R, Crawl_NoFront, Crawl_NoHind) loop too. Giants (A06..A08)
// are ants like the others. Anthills and the abomination hives (H05_*): static meshes
// without animation; readable so the dome colliders can be cooked at runtime. The Blender
// nested-axis fix of BlenderModelPostprocessor is not needed here: the ants' only nested
// objects are bones (animated in their own space) and the anthill children are all top level.
public class AntModelPostprocessor : AssetPostprocessor
{
    const string Folder = "Assets/Models/Ants/";
    static readonly string[] LoopingClips = { "Idle", "Walk", "Run", "Turn_L", "Turn_R",
        "Idle_Hurt", "Crawl_Hurt", "Idle_Dying", "Crawl_Dying", "Carry_Idle", "Carry_Walk", "Carry_Run", "Jump_Air",
        "Sprint", "Carry_Sprint", "Crawl_NoLeg_L", "Crawl_NoLeg_R", "Crawl_NoFront", "Crawl_NoHind",
        "Shield_Hold_Low", "Shield_Hold_High" };

    bool IsAnt => assetPath.StartsWith(Folder) && (System.IO.Path.GetFileName(assetPath).StartsWith("A0") || System.IO.Path.GetFileName(assetPath).StartsWith("A1")) && !IsLimbs;
    // *_Limbs.fbx: one static mesh per limb (flying gibs), no skeleton.
    bool IsLimbs => assetPath.StartsWith(Folder) && System.IO.Path.GetFileName(assetPath).Contains("_Limbs");
    bool IsAnthill => assetPath.StartsWith(Folder) && System.IO.Path.GetFileName(assetPath).StartsWith("H0") || System.IO.Path.GetFileName(assetPath).StartsWith("H10_");

    void OnPreprocessModel()
    {
        var importer = (ModelImporter)assetImporter;
        if (IsAnt)
        {
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.motionNodeName = "";
            // Bones are not needed as GameObjects (nothing attaches to them): the Animator
            // writes the skeleton straight to the skinned meshes, much cheaper per ant.
            // *_Rig.fbx (a copy of the model): the full skeleton, for ants that lose limbs
            // (scaling a limb bone only hides the limb when every bone is a real transform).
            bool rig = assetPath.Contains("_Rig");
            importer.optimizeGameObjects = !rig;
            // The optimized ones keep the loot socket exposed.
            // Giant rigs are cut into body chunks at runtime (GiantBodyParts): readable meshes.
            if (rig && System.IO.Path.GetFileName(assetPath).StartsWith("A0") && IsGiantFile(assetPath)) importer.isReadable = true;
            importer.extraExposedTransformPaths = rig ? new string[0] : ExposedPaths(System.IO.Path.GetFileNameWithoutExtension(assetPath));
            importer.importAnimation = true;
            importer.importConstraints = false;
            importer.importCameras = false;
            importer.importLights = false;
        }
        else if (IsLimbs)
        {
            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
        }
        else if (IsAnthill)
        {
            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = false;
            importer.isReadable = true;
            importer.importCameras = false;
            importer.importLights = false;
        }
    }

    static bool IsGiantFile(string path)
    {
        string f = System.IO.Path.GetFileName(path);
        return f.StartsWith("A06_") || f.StartsWith("A07_") || f.StartsWith("A08_");
    }

    static string[] ExposedPaths(string model)
    {
        if (model.StartsWith("A04")) return new string[0];       // larva: 5 bones, no limbs
        string thorax = model + "/Root/Thorax/";
        var paths = new System.Collections.Generic.List<string>();
        foreach (var leg in new[] { "L1", "L2", "L3", "R1", "R2", "R3" }) paths.Add(thorax + "Leg_" + leg + "_Femur");
        foreach (var side in new[] { "L", "R" })
        {
            paths.Add(thorax + "Head/Antenna_" + side + "_1");
            paths.Add(thorax + "Head/Mandible_" + side);
        }
        paths.Add(thorax + "Petiole/Gaster");
        paths.Add(thorax + "Head/Carry_Socket");
        return paths.ToArray();
    }

    void OnPreprocessAnimation()
    {
        if (!IsAnt) return;
        var importer = (ModelImporter)assetImporter;
        var clips = importer.defaultClipAnimations;
        if (clips == null || clips.Length == 0) return;
        foreach (var clip in clips)
        {
            clip.loopTime = System.Array.IndexOf(LoopingClips, clip.name) >= 0;
            clip.loopPose = false;
            clip.lockRootRotation = false;
            clip.lockRootHeightY = false;
            clip.lockRootPositionXZ = false;
        }
        importer.clipAnimations = clips;
    }
}
