using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;

internal static class SREffects
{
    static PostProcessEffectRenderer grain, chromatic;
    static int frame = -1;
    static CommandBuffer cmd;
    static PropertySheetFactory sheets;
    static PostProcessRenderContext native;
    static FieldInfo uber = AccessTools.Field(typeof(PostProcessRenderContext), "uberSheet");
    internal static void Install(Harmony h)
    {
        foreach (string name in new[] { "GrainRenderer", "ChromaticAberrationRenderer" })
        {
            var type = typeof(PostProcessLayer).Assembly.GetType("UnityEngine.Rendering.PostProcessing." + name, true);
            h.Patch(AccessTools.Method(type, "Render"), prefix: new HarmonyMethod(typeof(SREffects), "Capture"));
        }
    }
    static bool Capture(PostProcessEffectRenderer __instance, PostProcessRenderContext context)
    {
        var s = SuperResolution.Instance;
        if (!s || !s.world || context.camera != s.last)
            return true;
        if (frame != Time.frameCount)
        {
            Clear();
            frame = Time.frameCount;
        }
        if (__instance.GetType().Name == "GrainRenderer")
            grain = __instance;
        else
            chromatic = __instance;
        return false;
    }
    internal static void Present(SuperResolution s, Texture source, RenderTexture dest)
    {
        if (frame != Time.frameCount || (grain == null && chromatic == null))
        {
            Graphics.Blit(source, dest);
            return;
        }
        Prepare(s);
        var resources = native.resources;
        var sheet = sheets.Get(resources.shaders.uber);
        sheet.ClearKeywords();
        sheet.properties.Clear();
        // Match PostProcessLayer's render-texture pass. A zero UV scale repeats one scene texel across the screen.
        sheet.properties.SetVector("_UVTransform", SystemInfo.graphicsUVStartsAtTop ? new Vector4(1, -1, 0, 1)
                                                                                   : new Vector4(1, 1, 0, 0));
        sheet.properties.SetTexture("_AutoExposureTex", RuntimeUtilities.whiteTexture);
        uber.SetValue(native, sheet);
        if (chromatic != null)
            chromatic.Render(native);
        if (grain != null)
            grain.Render(native);
        var film = RenderTexture.GetTemporary(s.outputWidth, s.outputHeight, 0, RenderTextureFormat.ARGBHalf,
                                              RenderTextureReadWrite.Linear);
        try
        {
            cmd.BlitFullscreenTriangle(source, film, sheet, 0);
            Graphics.ExecuteCommandBuffer(cmd);
            Graphics.Blit(film, dest);
        }
        finally
        {
            RenderTexture.ReleaseTemporary(film);
        }
    }
    static void Prepare(SuperResolution s)
    {
        if (cmd == null)
        {
            cmd = new CommandBuffer { name = "RFOpt output-resolution effects" };
            sheets = new PropertySheetFactory();
            native = new PostProcessRenderContext();
            native.Reset();
            native.command = cmd;
            AccessTools.PropertySetter(typeof(PostProcessRenderContext), "propertySheets")
                .Invoke(native, new object[] { sheets });
        }
        var resources = PostProcessingManager.instance.ppResources;
        if (native.resources != resources)
            AccessTools.PropertySetter(typeof(PostProcessRenderContext), "resources")
                .Invoke(native, new object[] { resources });
        native.camera = s.presenter;
        cmd.Clear();
    }
    internal static void Clear()
    {
        frame = -1;
        grain = chromatic = null;
    }
    internal static void Dispose()
    {
        if (cmd != null)
            cmd.Release();
        if (sheets != null)
            sheets.Release();
        cmd = null;
        sheets = null;
    }
}
