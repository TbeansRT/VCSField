using UnityEngine;

// Unity reports the adapter actually rendering this process, including on hybrid laptops.
public static class RFOptGpu
{
    internal static readonly BepInEx.Logging.ManualLogSource Log = BepInEx.Logging.Logger.CreateLogSource("VCSField Graphics");
    static int width, height, requested = -1, samples;
    static bool hdr;
    public static readonly bool MotionVectors = SystemInfo.supportsMotionVectors &&
        SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGHalf);
    public static bool TemporalAA { get { return MotionVectors && SystemInfo.supportedRenderTargetCount >= 2; } }
    public static int Blur { get { return MotionVectors ? Mathf.Clamp(RFOptGraphicsConfig.MotionBlurAmount, 0, 100) : 0; } }

    public static int EffectiveMSAA()
    {
        int want = RFOptGraphicsConfig.TAA ? 0 : Mathf.Clamp(RFOptGraphicsConfig.MSAA, 0, 8);
        if (want < 2) return 0;
        var controller = LocalPlayer.controller;
        var view = controller ? controller.GetActiveCamera() : null;
        bool useHdr = !view || view.allowHDR;
        if (requested != want || width != Screen.width || height != Screen.height || hdr != useHdr)
        {
            requested = want;
            width = Screen.width;
            height = Screen.height;
            hdr = useHdr;
            var target = new RenderTextureDescriptor(Mathf.Max(1, width), Mathf.Max(1, height),
                hdr ? RenderTextureFormat.DefaultHDR : RenderTextureFormat.Default, 24) { msaaSamples = want };
            int supported = SystemInfo.GetRenderTextureSupportedMSAASampleCount(target);
            samples = supported < 2 ? 0 : Mathf.Min(want, supported);
        }
        return samples;
    }
}
