using UnityEditor;
using UnityEngine;

// Import settings for fromBlender/Ants (copied to Assets/Models/Ants). Ants: Generic rig, no
// root node, clips Idle / Walk / Run / Turn_L / Turn_R loop, Attack / Death play once.
// Anthills: static meshes without animation; readable so the dome colliders can be cooked
// at runtime. The Blender nested-axis fix of BlenderModelPostprocessor is not needed here:
// the ants' only nested objects are bones (animated in their own space) and the anthill
// children are all top level.
public class AntModelPostprocessor : AssetPostprocessor
{
    const string Folder = "Assets/Models/Ants/";
    static readonly string[] LoopingClips = { "Idle", "Walk", "Run", "Turn_L", "Turn_R" };

    bool IsAnt => assetPath.StartsWith(Folder) && System.IO.Path.GetFileName(assetPath).StartsWith("A0");
    bool IsAnthill => assetPath.StartsWith(Folder) && System.IO.Path.GetFileName(assetPath).StartsWith("H0");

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
            importer.optimizeGameObjects = true;
            importer.importAnimation = true;
            importer.importConstraints = false;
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
