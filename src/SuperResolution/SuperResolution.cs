using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

[BepInPlugin("local.rfopt.sr", "RFOpt Super Resolution", "0.1.4")]
[BepInDependency("rfopt.workshop")]
[DefaultExecutionOrder(16000)]
public sealed class SuperResolution : BaseUnityPlugin
{
    public static SuperResolution Instance;
    public static int TrialMode = -1;
    internal ConfigEntry<int> mode, sharp;
    internal string status = "Native";
    internal RenderTexture world, output, scratch, postTarget, background;
    Camera backgroundCamera;
    CommandBuffer backdrop;
    internal Camera main, last, presenter;
    internal ComputeShader fsr;
    int upsample, sharpenKernel;
    internal Material inputs;
    internal int active, outputWidth, outputHeight;
    internal readonly HashSet<Camera> routed = new HashSet<Camera>();
    Camera[] cameras = new Camera[16];
    int reconstructionFrame = -1;
    readonly HashSet<Camera> postCameras = new HashSet<Camera>();
    readonly List<Camera> eligible = new List<Camera>();
    AssetBundle bundle;
    Harmony patches;
    bool supportsCompute;
    void Awake()
    {
        Instance = this;
        supportsCompute = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D11 && SystemInfo.supportsComputeShaders;
        // An obsolete saved mode falls back to the first choice (native).
        mode = Config.Bind("Display", "Mode", 0, new ConfigDescription(
            "0 native, 1 FSR 85%, 2 FSR Ultra Quality, 3 FSR Quality", new AcceptableValueList<int>(0, 1, 2, 3)));
        sharp = Config.Bind("Display", "Sharpening", 15,
                            new ConfigDescription("FSR sharpening percent", new AcceptableValueRange<int>(0, 100)));
        patches = new Harmony("local.rfopt.sr");
        foreach (var method in new[] { "ApplyCameras", "IsSsaoCamera", "ApplyTaa" })
            patches.Patch(AccessTools.Method(typeof(RFOptGraphics), method),
                          transpiler: new HarmonyMethod(typeof(SuperResolution), "RouteCheck"));
        SREffects.Install(patches);
        SRMenu.Install(patches);
    }
    static IEnumerable<CodeInstruction> RouteCheck(IEnumerable<CodeInstruction> code)
    {
        var getter = AccessTools.PropertyGetter(typeof(Camera), "targetTexture");
        foreach (var ins in code)
        {
            if (ins.Calls(getter))
            {
                ins.opcode = OpCodes.Call;
                ins.operand = AccessTools.Method(typeof(SuperResolution), "ExistingTarget");
            }
            yield return ins;
        }
    }
    public static Vector2Int MainOutputSize(Camera camera)
    {
        var s = Instance;
        if (s && s.active != 0 && camera && camera == s.main && s.world && camera.targetTexture == s.world && s.routed.Contains(camera))
            return new Vector2Int(s.outputWidth, s.outputHeight);
        return Vector2Int.zero;
    }

    public static RenderTexture ExistingTarget(Camera c)
    {
        var s = Instance;
        if (s && s.background && c == s.backgroundCamera && c.targetTexture == s.background)
            return null;
        if (s && s.world &&
            ((c.targetTexture == s.world && s.routed.Contains(c)) ||
             (s.postTarget && c.targetTexture == s.postTarget && s.postCameras.Contains(c))))
            return null;
        return c.targetTexture;
    }
    internal static RenderTexture Target(int w, int h, RenderTextureFormat format, int depth, int aa, bool random,
                                         string name)
    {
        if (!SystemInfo.SupportsRenderTextureFormat(format))
            throw new NotSupportedException(name + ": " + format + " render target");
        var descriptor = new RenderTextureDescriptor(w, h, format, depth) { sRGB = false, msaaSamples = aa };
        if (random && !CanWrite(descriptor))
            throw new NotSupportedException(name + ": " + format + " storage writes");
        if (aa > 1 && SystemInfo.GetRenderTextureSupportedMSAASampleCount(descriptor) != aa)
            throw new NotSupportedException(name + ": " + format + " MSAA " + aa);
        var rt =
            new RenderTexture(w, h, depth, format, RenderTextureReadWrite.Linear) { name = name,
                                                                                    antiAliasing = aa,
                                                                                    enableRandomWrite = random,
                                                                                    useMipMap = false,
                                                                                    filterMode = FilterMode.Bilinear,
                                                                                    wrapMode = TextureWrapMode.Clamp };
        try
        {
            if (!rt.Create() || rt.antiAliasing != aa || rt.graphicsFormat != descriptor.graphicsFormat)
                throw new InvalidOperationException("Cannot create " + name);
            return rt;
        }
        catch
        {
            Destroy(rt);
            throw;
        }
    }
    static bool CanWrite(RenderTextureDescriptor descriptor)
    {
        return SystemInfo.IsFormatSupported(descriptor.graphicsFormat, UnityEngine.Experimental.Rendering.FormatUsage.LoadStore);
    }
    internal static void Free(ref RenderTexture tex)
    {
        if (tex)
        {
            tex.Release();
            Destroy(tex);
        }
        tex = null;
    }
    void LoadAssets()
    {
        if (inputs) return;
        if (!bundle) bundle = AssetBundle.LoadFromFile(Path.Combine(Path.GetDirectoryName(Info.Location), "rfsr"));
        if (!bundle)
            throw new IOException("SR shader bundle unavailable");
        fsr = bundle.LoadAsset<ComputeShader>("Upscale");
        var inputShader = bundle.LoadAsset<Shader>("Inputs");
        if (!fsr || !fsr.HasKernel("Upsample") || !fsr.HasKernel("Sharpen") || !inputShader || !inputShader.isSupported)
            throw new NotSupportedException("FSR shader unavailable");
        upsample = fsr.FindKernel("Upsample");
        sharpenKernel = fsr.FindKernel("Sharpen");
        inputs = new Material(inputShader);
    }
    void LateUpdate()
    {
        SRMenu.Refresh(this);
        int choice = TrialMode >= 0 ? TrialMode : mode.Value;
        if (choice != lastChoice)
        {
            failure = null;
            lastChoice = choice;
            Logger.LogInfo(choice == 0 ? "Rendering at native resolution" : "Requested upscaling mode " + choice);
        }
        if (choice == 0 || (choice > 3 && choice != 6))
        {
            StopRoute();
            status = "Native";
            return;
        }
        if (!supportsCompute)
        {
            StopRoute();
            if (failure == null) Logger.LogWarning("FSR unavailable: DX11 compute required");
            failure = "requires DX11 compute";
            status = "Native (requires DX11 compute)";
            return;
        }
        var fp = LocalPlayer.controller;
        Camera view = fp && fp.actor && !fp.actor.dead ? fp.GetActiveCamera() : null;
        var ppm = PostProcessingManager.instance;
        Camera end =
            ppm && ppm.finalLayer && ppm.finalLayer.isActiveAndEnabled ? ppm.finalLayer.GetComponent<Camera>() : null;
        if (!view || !end || !end.enabled || view.orthographic || view.rect != new Rect(0, 0, 1, 1) ||
            ExistingTarget(view))
        {
            StopRoute();
            status = "Native (camera)";
            return;
        }
        int aa = Math.Max(1, view.allowMSAA ? QualitySettings.antiAliasing : 1);
        if (failure != null && failureWidth == Screen.width && failureHeight == Screen.height &&
            failureAA == aa && failureHDR == view.allowHDR)
        {
            StopRoute();
            status = "Native (" + failure + ")";
            return;
        }
        failure = null;
        if (Camera.allCamerasCount > cameras.Length)
            Array.Resize(ref cameras, Camera.allCamerasCount + 4);
        int n = Camera.GetAllCameras(cameras);
        for (int i = 0; i < n; i++)
        {
            var c = cameras[i];
            if (c == presenter || c.orthographic || ExistingTarget(c) || c.rect != view.rect || c.depth > end.depth)
                continue;
            if (c == view || c == end || c.name == "Background Camera" || c.cullingMask == 0 ||
                c == fp.fpViewModelCamera)
                continue;
            StopRoute();
            status = "Native (custom camera)";
            return;
        }
        try
        {
            int w = Screen.width, h = Screen.height;
            var sceneFormat = view.allowHDR ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
            if (active != choice || view != main || end != last || w != outputWidth || h != outputHeight || !world ||
                world.antiAliasing != aa || world.format != sceneFormat)
            {
                StopRoute();
                LoadAssets();
                float ratio = choice == 1 ? .85f : choice == 2 ? 1f / 1.3f : choice == 3 ? 1f / 1.5f : 1;
                int iw = 2 * Mathf.RoundToInt(w * ratio / 2);
                int ih = 2 * Mathf.RoundToInt(h * ratio / 2);
                active = choice;
                main = view;
                last = end;
                outputWidth = w;
                outputHeight = h;
                fsr.SetInts("InputSize", iw, ih);
                fsr.SetInts("OutputSize", w, h);
                fsr.SetInt("LinearProject", QualitySettings.activeColorSpace == ColorSpace.Linear ? 1 : 0);
                world = Target(iw, ih, sceneFormat, 24, aa, false, "RFOpt world");
                var fmt = QualitySettings.activeColorSpace == ColorSpace.Gamma
                              ? RenderTextureFormat.ARGB32
                              : RenderTextureFormat.ARGBHalf;
                output = Target(w, h, fmt, 0, 1, true, "RFOpt reconstructed");
                if (choice != 6)
                    scratch = Target(w, h, fmt, 0, 1, true, "RFOpt SR intermediate");
                var obj = new GameObject("RFOpt presentation");
                obj.transform.SetParent(transform, false);
                presenter = obj.AddComponent<Camera>();
                presenter.cullingMask = 0;
                presenter.clearFlags = CameraClearFlags.Nothing;
                presenter.allowMSAA = false;
                presenter.allowHDR = true;
                presenter.depth = end.depth + .25f;
                obj.AddComponent<SRPresent>();
                postTarget = Target(iw, ih, RenderTextureFormat.ARGBHalf, 24, 1, false, "RFOpt post");
                if (aa > 1)
                    background = Target(iw, ih, RenderTextureFormat.ARGBHalf, 24, 1, false, "RFOpt sky");
                reconstructionFrame = -1;
                Camera.onPreCull += Reconstruct;
                Camera.onPostRender += ReleaseFrameTargets;
                status = iw + "x" + ih + " -> " + w + "x" + h;
                Logger.LogInfo("Mode " + choice + " " + status + " MSAA " + aa);
            }
            eligible.Clear();
            if (backdrop != null && (!backgroundCamera || !backgroundCamera.isActiveAndEnabled))
            {
                main.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque, backdrop);
                backdrop.Release();
                backdrop = null;
                if (backgroundCamera && backgroundCamera.targetTexture == background)
                    backgroundCamera.targetTexture = null;
                backgroundCamera = null;
            }
            foreach (var c in postCameras)
                if (c && c.targetTexture == postTarget && !c.isActiveAndEnabled)
                    c.targetTexture = null;
            for (int i = 0; i < n; i++)
            {
                var c = cameras[i];
                if (!c || !c.isActiveAndEnabled)
                    continue;
                if (background && c.name == "Background Camera" && !ExistingTarget(c))
                {
                    backgroundCamera = c;
                    if (c.targetTexture != background)
                        c.targetTexture = background;
                    if (backdrop == null &&
                        (main.clearFlags == CameraClearFlags.Depth || main.clearFlags == CameraClearFlags.Nothing))
                    {
                        // The built-in image effects can allocate a separate multisampled
                        // color attachment for a depth-only camera. Populate that attachment.
                        backdrop = new CommandBuffer { name = "RFOpt world backdrop" };
                        backdrop.SetGlobalTexture("_RFOptBackdrop", background);
                        backdrop.DrawProcedural(Matrix4x4.identity, inputs, 0, MeshTopology.Triangles, 3);
                        main.AddCommandBuffer(CameraEvent.BeforeForwardOpaque, backdrop);
                    }
                    continue;
                }
                if (c != presenter && c.depth > main.depth && c.depth <= last.depth && !ExistingTarget(c) &&
                    c.cullingMask == 0)
                {
                    postCameras.Add(c);
                    if (c.targetTexture != postTarget)
                        c.targetTexture = postTarget;
                    continue;
                }
                if (c == presenter || c.orthographic || ExistingTarget(c) || c.rect != view.rect ||
                    c.depth >= last.depth + .01f)
                    continue;
                if (c == main || c == last || c == fp.fpViewModelCamera || c.name == "Background Camera" ||
                    c.cullingMask == 0)
                    eligible.Add(c);
                else
                {
                    StopRoute();
                    status = "Native (custom camera)";
                    return;
                }
            }
            foreach (var c in routed)
                if (c && !eligible.Contains(c) && c.targetTexture == world)
                    c.targetTexture = null;
            routed.Clear();
            foreach (var c in eligible)
            {
                routed.Add(c);
                if (c.targetTexture != world)
                    c.targetTexture = world;
            }
        }
        catch (Exception e)
        {
            Fail(e.GetBaseException().Message);
            StopRoute();
        }
    }
    int lastChoice = -1, failureWidth, failureHeight, failureAA;
    bool failureHDR;
    string failure;
    internal void Fail(string why)
    {
        if (failure == why) return;
        failure = why;
        var failedView = LocalPlayer.controller ? LocalPlayer.controller.GetActiveCamera() : null;
        failureHDR = failedView && failedView.allowHDR;
        failureAA = Math.Max(1, failedView && failedView.allowMSAA ? QualitySettings.antiAliasing : 1);
        failureWidth = Screen.width;
        failureHeight = Screen.height;
        status = "Native (" + why + ")";
        Logger.LogWarning(status);
    }
    void Reconstruct(Camera c)
    {
        if (!postCameras.Contains(c) || reconstructionFrame == Time.frameCount)
            return;
        reconstructionFrame = Time.frameCount;
        try { Graphics.Blit(world, postTarget); }
        catch (Exception e)
        {
            Fail(e.GetBaseException().Message);
        }
    }
    internal void Present(RenderTexture dest)
    {
        Texture result = postTarget;
        if (active != 6)
        {
            bool sharpen = sharp.Value > 0;
            fsr.SetInt("Finish", sharpen ? 0 : 1);
            var kernel = upsample;
            fsr.SetTexture(kernel, "Input", postTarget);
            fsr.SetTexture(kernel, "Output", sharpen ? scratch : output);
            fsr.Dispatch(kernel, (outputWidth + 7) / 8, (outputHeight + 7) / 8, 1);
            if (sharpen)
            {
                kernel = sharpenKernel;
                fsr.SetFloat("Strength", sharp.Value * .01f);
                fsr.SetTexture(kernel, "Input", scratch);
                fsr.SetTexture(kernel, "Output", output);
                fsr.Dispatch(kernel, (outputWidth + 7) / 8, (outputHeight + 7) / 8, 1);
            }
            result = output;
        }
        SREffects.Present(this, result, dest);
    }
    void ReleaseFrameTargets(Camera c)
    {
        if (c != presenter)
            return;
        // Game scripts project sights and markers to screen pixels during Update.
        // Give them the output viewport between rendered frames.
        foreach (var routedCamera in routed)
            if (routedCamera && routedCamera.targetTexture == world)
                routedCamera.targetTexture = null;
        foreach (var post in postCameras)
            if (post && post.targetTexture == postTarget)
                post.targetTexture = null;
        if (backgroundCamera && backgroundCamera.targetTexture == background)
            backgroundCamera.targetTexture = null;
    }
    internal void StopRoute()
    {
        if (!activeRoute)
            return;
        Camera.onPreCull -= Reconstruct;
        Camera.onPostRender -= ReleaseFrameTargets;
        if (backdrop != null)
        {
            if (main)
                main.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque, backdrop);
            backdrop.Release();
            backdrop = null;
        }
        if (backgroundCamera && backgroundCamera.targetTexture == background)
            backgroundCamera.targetTexture = null;
        backgroundCamera = null;
        Free(ref background);
        SREffects.Clear();
        foreach (var c in postCameras)
            if (c && c.targetTexture == postTarget)
                c.targetTexture = null;
        postCameras.Clear();
        foreach (var c in routed)
            if (c && c.targetTexture == world)
                c.targetTexture = null;
        routed.Clear();
        if (presenter)
        {
            presenter.enabled = false;
            presenter.targetTexture = null;
            Destroy(presenter.gameObject);
        }
        Free(ref world);
        Free(ref output);
        Free(ref scratch);
        Free(ref postTarget);
        main = last = presenter = null;
        active = 0;
    }
    bool activeRoute
    {
        get {
            return active != 0;
        }
    }
    void OnDestroy()
    {
        StopRoute();
        SREffects.Dispose();
        patches.UnpatchSelf();
        if (inputs)
            Destroy(inputs);
        if (bundle)
            bundle.Unload(true);
        Instance = null;
    }
}
public sealed class SRPresent : MonoBehaviour
{
    void OnRenderImage(RenderTexture src, RenderTexture dest)
    {
        var s = SuperResolution.Instance;
        if (!s || !s.world)
        {
            Graphics.Blit(src, dest);
            return;
        }
        try
        {
            s.Present(dest);
        }
        catch (Exception e)
        {
            Graphics.Blit(s.world, dest);
            s.Fail(e.GetBaseException().Message);
        }
    }
}
