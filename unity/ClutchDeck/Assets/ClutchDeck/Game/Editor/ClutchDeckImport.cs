// Import rules for the Blender exports placed under Assets/ClutchDeck/Resources/ClutchDeck/{Characters,Weapons,Map}.
using UnityEditor;
using UnityEngine;

namespace ClutchDeck.Game.Editor
{
    public sealed class ClutchDeckImport : AssetPostprocessor
    {
        const string Root = "Assets/ClutchDeck/Resources/ClutchDeck/";
        static readonly string[] Loops = { "idle", "walk", "run", "jog", "sprint", "loop", "defuse", "crouch" };

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Root)) return;
            var mi = (ModelImporter)assetImporter;
            mi.globalScale = 1f; mi.useFileScale = true; mi.bakeAxisConversion = true;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.importBlendShapes = false; mi.importCameras = false; mi.importLights = false;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            if (assetPath.StartsWith(Root + "Characters/"))
            {
                mi.animationType = ModelImporterAnimationType.Generic;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.importAnimation = true;
                mi.optimizeGameObjects = false;            // keep bones (weapon_r) as transforms
                mi.animationCompression = ModelImporterAnimationCompression.Optimal;
            }
            else
            {
                mi.animationType = ModelImporterAnimationType.None;
                mi.importAnimation = false;
                mi.isReadable = false;
            }
        }

        void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith(Root + "Characters/")) return;
            var mi = (ModelImporter)assetImporter;
            var clips = mi.defaultClipAnimations;
            foreach (var c in clips)
            {
                var n = c.name.ToLowerInvariant();
                bool loop = false; foreach (var k in Loops) if (n.Contains(k)) loop = true;
                if (n.Contains("death") || n.Contains("die") || n.Contains("plant") || n.Contains("fire") || n.Contains("reload") || n.Contains("throw")) loop = false;
                c.loopTime = loop; c.loopPose = false;
                c.lockRootRotation = true; c.lockRootHeightY = false; c.lockRootPositionXZ = true;
                c.keepOriginalOrientation = true; c.keepOriginalPositionY = true; c.keepOriginalPositionXZ = true;
            }
            mi.clipAnimations = clips;
        }
    }
}
