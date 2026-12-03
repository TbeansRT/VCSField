using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class BuildRFOptBundles
{
    // All three bundles keep the asset paths expected by the shipped plugins.
    static string Build(string output, string name, string[] assets, BuildAssetBundleOptions options)
    {
        string directory = Path.Combine(output, name + "-output");
        Directory.CreateDirectory(directory);
        var spec = new AssetBundleBuild { assetBundleName = name, assetNames = assets };
        if (!BuildPipeline.BuildAssetBundles(directory, new[] { spec }, options, BuildTarget.StandaloneWindows64))
            throw new InvalidOperationException("Bundle build failed: " + name);
        return Path.Combine(directory, name);
    }

    public static void BuildAll()
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../.."));
        string output = Path.Combine(root, "build/shaders");
        string[] world = { "Assets/FixtureGeometry.shader", "Assets/WorldMaskedOverlay.shader", "Assets/WorldStandard.shader",
            "Assets/WorldSpecular.shader", "Assets/WorldTerrain.shader", "Assets/WorldTerrainAdd.shader", "Assets/WorldTerrainBase.shader",
            "Assets/WorldDiffuseTerrain.shader", "Assets/WorldDiffuseTerrainAdd.shader", "Assets/WorldDiffuseTerrainBase.shader",
            "Assets/WorldGrass.shader", "Assets/WorldGrassBillboard.shader", "Assets/WorldDetailMesh.shader", "Assets/WorldLambert.shader" };
        string sky = Build(output, "world-sky", world,
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle);
        string lighting = Build(output, "relightsky", new[] { "Assets/OwnedSky.shader", "Assets/RoomSurface.shader",
            "Assets/PackedDiffuse.shader", "Assets/MapSurface.shader", "Assets/VisibilityDepth.shader", "Assets/ReceiverDepth.compute" },
            BuildAssetBundleOptions.ChunkBasedCompression);
        string sr = Build(output, "rfsr", new[] { "Assets/SR/Upscale.compute", "Assets/SR/Inputs.shader" },
            BuildAssetBundleOptions.ForceRebuildAssetBundle);
        string assets = Path.Combine(root, "assets/bundles");
        File.Copy(sky, Path.Combine(assets, "world-sky"), true);
        File.Copy(lighting, Path.Combine(assets, "relightsky-061"), true);
        File.Copy(sr, Path.Combine(assets, "rfsr"), true);
    }
}
