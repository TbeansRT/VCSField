using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Ravenfield.Trigger;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;
using UnityEngine.SceneManagement;

// Runtime removal of the old global lighting stack. Community-map safe:
// capability-based auto mode, conservative hybrid/legacy fallback, and a
// complete snapshot that F4/vanilla can restore. Replace mode installs a
// temporary neutral baseline (bridge, to be replaced by lighting v2).
public static class RFOptLegacyLighting
{
    public enum Mode { Auto, Replace, Hybrid, Legacy }

    private static Mode configured = Mode.Auto;
    private static Mode resolved = Mode.Legacy;
    private static readonly Dictionary<string, Mode> overrides = new Dictionary<string, Mode>(StringComparer.OrdinalIgnoreCase);
    private static bool nightVisionWasOn;
    private static int driftCount;
    private static Color baseSky, baseEq, baseGround;
    private static float baseAmbInt, baseFogDensity;
    private static float baseReflectionIntensity = 1f;
    private static Color baseFog, baseSunColor;
    private static float baseSunIntensity;
    private static Color expSky, expEq, expGround;
    private static float expSunIntensity = 1f, expReflection = 1f;
    private static string autoReason = "";
    private static string sceneKey = "";
    private static bool captured;
    private static bool suppress;
    private static bool applied;
    private static float nextWatch;
    private static float nextHash;
    private static float lastDriftLog;

    private sealed class LightState
    {
        public Light light;
        public bool enabled;
        public float intensity;
        public Color color;
        public int cullingMask;
        public LightShadows shadows;
        public float shadowStrength;
        public float shadowBias;
        public float shadowNormalBias;
        public int shadowCustomResolution;
        public float shadowNearPlane;
        public Quaternion rotation;
    }

    private sealed class CompState
    {
        public Behaviour comp;
        public bool enabled;
    }

    private sealed class ProfileState
    {
        public PostProcessProfile profile;
        public bool aoActive;
        public bool aoEnabled;
        public bool cgActive;
        public bool cgEnabled;
    }

    // --- snapshot ---
    private static AmbientMode ambMode;
    private static Color ambLight, ambSky, ambEquator, ambGround;
    private static float ambIntensity, reflectionIntensity;
    private static bool fog;
    private static FogMode fogMode;
    private static Color fogColor;
    private static float fogDensity;
    private static Material skybox;
    private static float halo, flare;
    private static readonly List<LightState> suns = new List<LightState>();
    private static readonly List<CompState> fpl = new List<CompState>();
    private static readonly List<CompState> triggers = new List<CompState>();
    private static readonly List<CompState> citadel = new List<CompState>();
    private static readonly List<ProfileState> profiles = new List<ProfileState>();
    private static Vector3 normalProbeSize, nightProbeSize;
    private static bool probesCaptured;
    private static float nextTriggerScan;

    // --- capability report ---
    private static int lightmapCount, lightmapSlices, lightProbeCount, directionalCount, customPpCount, triggerCount, extraSuns;
    private static bool hasTimeOfDay, hasProber, hasSun;
    private static string lightDetails = "";

    public static bool SuppressFpl { get { return suppress && (resolved == Mode.Replace || resolved == Mode.Hybrid); } }
    public static bool SuppressTimeOfDay { get { return suppress && resolved == Mode.Replace; } }
    public static bool SuppressProber { get { return suppress && resolved == Mode.Replace; } }
    public static bool SuppressNightVision { get { return suppress && resolved == Mode.Replace; } }
    public static bool SuppressGamePP { get { return suppress && resolved == Mode.Replace; } }
    public static Mode CurrentMode { get { return resolved; } }
    public static bool Active { get { return suppress; } }

    public static Light GetPrimarySun()
    {
        return PrimarySun();
    }

    public static void Initialize()
    {
        LoadConfig();
    }

    private static void LoadConfig()
    {
        configured = Mode.Auto;
        overrides.Clear();
        try
        {
            string cfg = Path.Combine(Path.GetDirectoryName(Application.dataPath), "RFOpt.cfg");
            if (File.Exists(cfg))
            {
                foreach (string raw in File.ReadAllLines(cfg))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string val = line.Substring(eq + 1).Trim();
                    if (key == "lightingmode") configured = ParseMode(val, configured);
                    else if (key.StartsWith("lightingmode.", StringComparison.Ordinal))
                        overrides[key.Substring("lightingmode.".Length).Trim()] = ParseMode(val, Mode.Auto);
                }
            }
        }
        catch { }
        try
        {
            string env = Environment.GetEnvironmentVariable("RFOPT_LIGHTINGMODE");
            if (!string.IsNullOrEmpty(env)) configured = ParseMode(env, configured);
        }
        catch { }
    }

    private static Mode ParseMode(string s, Mode fallback)
    {
        if (string.IsNullOrEmpty(s)) return fallback;
        switch (s.Trim().ToLowerInvariant())
        {
            case "replace": return Mode.Replace;
            case "hybrid": return Mode.Hybrid;
            case "legacy": return Mode.Legacy;
            case "auto": return Mode.Auto;
            default: return fallback;
        }
    }

    public static void OnSceneLoaded(Scene scene, LoadSceneMode loadMode)
    {
        if (loadMode == LoadSceneMode.Additive)
        {
            // Additive interiors: keep the main snapshot, but capture/disable
            // their FPLightIntensity/triggers/CitadelAmbience/PP profiles.
            RescanComponents();
            nextWatch = 0f;
            return;
        }
        CaptureScene(scene);
    }

    private static void RescanComponents()
    {
        var comps = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>(true);
        for (int i = 0; i < comps.Length; i++)
        {
            var c = comps[i];
            if (c == null) continue;
            string n = c.GetType().Name;
            if (n == "FPLightIntensity") Remember(fpl, c);
            else if (n == "CitadelAmbience") Remember(citadel, c);
            else if (n == "TriggerUpdateSunlight" || n == "TriggerUpdateAmbientLighting" ||
                     n == "TriggerUpdateFog")
                Remember(triggers, c);
            else
            {
                var sky = c as TriggerChangeMaterial;
                if (sky != null && sky.targetType == TriggerChangeMaterial.TargetType.Skybox)
                    Remember(triggers, c);
            }
        }
        CaptureProfiles();
        if (suppress)
        {
            if (resolved == Mode.Replace)
            {
                DisableFpl();
                DisableTriggers();
                DisableCitadel();
                SuppressGamePp();
            }
            else if (resolved == Mode.Hybrid)
            {
                DisableFpl();
            }
        }
    }

    private static bool InGame()
    {
        try
        {
            bool noGameplay;
            return GameManager.IsIngame(out noGameplay) && !noGameplay;
        }
        catch { return false; }
    }

    public static void CaptureScene(Scene scene)
    {
        if (!InGame()) return;
        string path = scene.IsValid() ? scene.path : "?";
        if (captured && path == sceneKey) return;
        // New scene: drop the old snapshot without applying it to the new level.
        ClearSnapshot();
        sceneKey = path;
        captured = true;

        ProbeCapabilities(scene);

        ambMode = RenderSettings.ambientMode;
        ambLight = RenderSettings.ambientLight;
        ambSky = RenderSettings.ambientSkyColor;
        ambEquator = RenderSettings.ambientEquatorColor;
        ambGround = RenderSettings.ambientGroundColor;
        ambIntensity = RenderSettings.ambientIntensity;
        reflectionIntensity = RenderSettings.reflectionIntensity;
        fog = RenderSettings.fog;
        fogMode = RenderSettings.fogMode;
        fogColor = RenderSettings.fogColor;
        fogDensity = RenderSettings.fogDensity;
        skybox = RenderSettings.skybox;
        halo = RenderSettings.haloStrength;
        flare = RenderSettings.flareStrength;

        var lights = UnityEngine.Object.FindObjectsOfType<Light>(true);
        for (int i = 0; i < lights.Length; i++)
        {
            var l = lights[i];
            if (l == null || l.type != LightType.Directional) continue;
            suns.Add(new LightState
            {
                light = l,
                enabled = l.enabled,
                intensity = l.intensity,
                color = l.color,
                cullingMask = l.cullingMask,
                shadows = l.shadows,
                shadowStrength = l.shadowStrength,
                shadowBias = l.shadowBias,
                shadowNormalBias = l.shadowNormalBias,
                shadowCustomResolution = l.shadowCustomResolution,
                shadowNearPlane = l.shadowNearPlane,
                rotation = l.transform.rotation
            });
        }

        var comps = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>(true);
        for (int i = 0; i < comps.Length; i++)
        {
            var c = comps[i];
            if (c == null) continue;
            string n = c.GetType().Name;
            if (n == "FPLightIntensity") fpl.Add(new CompState { comp = c, enabled = c.enabled });
            else if (n == "CitadelAmbience") citadel.Add(new CompState { comp = c, enabled = c.enabled });
            else if (n == "TriggerUpdateSunlight" || n == "TriggerUpdateAmbientLighting" ||
                     n == "TriggerUpdateFog")
                triggers.Add(new CompState { comp = c, enabled = c.enabled });
            else
            {
                var sky = c as TriggerChangeMaterial;
                if (sky != null && sky.targetType == TriggerChangeMaterial.TargetType.Skybox)
                    triggers.Add(new CompState { comp = c, enabled = c.enabled });
            }
        }

        var rp = ReflectionProber.instance;
        if (rp != null && rp.normalProbe != null && rp.nightVisionProbe != null)
        {
            normalProbeSize = rp.normalProbe.size;
            nightProbeSize = rp.nightVisionProbe.size;
            probesCaptured = true;
        }
        try { nightVisionWasOn = NightVision.isEnabled; } catch { nightVisionWasOn = false; }

        CaptureProfiles();

        resolved = ResolveMode();
        autoReason = BuildReason();
        Debug.Log("[RFOpt] lighting map scene='" + sceneKey + "' mode=" + resolved + " (" + autoReason + ")"
            + " lightmaps=" + lightmapCount + "/" + lightmapSlices + " probes=" + lightProbeCount
            + " suns=" + directionalCount + " extraSuns=" + extraSuns + " customPP=" + customPpCount
            + " tod=" + hasTimeOfDay + " prober=" + hasProber + " triggers=" + triggerCount
            + " details=" + lightDetails);
        LogAudit();
    }

    private static void MaybeLogStateHash()
    {
        try
        {
            if (Environment.GetEnvironmentVariable("RFOPT_LIGHTHASH") != "1") return;
            if (Time.unscaledTime < nextHash) return;
            nextHash = Time.unscaledTime + 5f;
            var sb = new StringBuilder();
            sb.Append((int)resolved).Append('|').Append(suppress ? 1 : 0).Append('|');
            AppendColor(sb, RenderSettings.ambientSkyColor);
            AppendColor(sb, RenderSettings.ambientEquatorColor);
            AppendColor(sb, RenderSettings.ambientGroundColor);
            sb.Append(Math.Round(RenderSettings.ambientIntensity, 2)).Append('|');
            sb.Append(Math.Round(RenderSettings.reflectionIntensity, 2)).Append('|');
            sb.Append(RenderSettings.fog ? 1 : 0).Append(Math.Round(RenderSettings.fogDensity, 3)).Append('|');
            AppendColor(sb, RenderSettings.fogColor);
            sb.Append(RenderSettings.skybox != null ? RenderSettings.skybox.name : "none").Append('|');
            for (int i = 0; i < suns.Count; i++)
            {
                var s = suns[i];
                if (s.light == null) { sb.Append("null|"); continue; }
                sb.Append(s.light.name).Append(s.light.enabled ? 1 : 0).Append(Math.Round(s.light.intensity, 2));
                AppendColor(sb, s.light.color);
                sb.Append(s.light.cullingMask).Append((int)s.light.shadows).Append('|');
            }
            for (int i = 0; i < fpl.Count; i++) sb.Append(fpl[i].comp != null && fpl[i].comp.enabled ? 1 : 0);
            sb.Append('|');
            for (int i = 0; i < triggers.Count; i++) sb.Append(triggers[i].comp != null && triggers[i].comp.enabled ? 1 : 0);
            sb.Append('|');
            sb.Append(Math.Round(normalProbeSize.x, 2)).Append('/').Append(Math.Round(nightProbeSize.x, 2)).Append('|');
            for (int i = 0; i < profiles.Count; i++)
            {
                var p = profiles[i];
                if (p.profile == null) continue;
                var ao = p.profile.GetSetting<AmbientOcclusion>();
                var cg = p.profile.GetSetting<ColorGrading>();
                sb.Append(ao != null && ao.active && ao.enabled.value ? 1 : 0);
                sb.Append(cg != null && cg.active && cg.enabled.value ? 1 : 0);
                sb.Append('|');
            }
            var cams = Camera.allCameras;
            var keys = new System.Collections.Generic.List<string>();
            for (int i = 0; i < cams.Length; i++)
            {
                var c = cams[i];
                if (c == null) continue;
                keys.Add(c.name + ":" + c.depth + ":" + (c.enabled ? 1 : 0) + ":0x" + c.cullingMask.ToString("X8")
                    + ":" + c.nearClipPlane.ToString("0.000"));
            }
            keys.Sort(StringComparer.Ordinal);
            for (int i = 0; i < keys.Count; i++) sb.Append(keys[i]).Append('|');
            ulong h = 1469598103934665603UL;
            for (int i = 0; i < sb.Length; i++) { h ^= sb[i]; h *= 1099511628211UL; }
            Debug.Log("[RFOpt] state hash=" + h.ToString("X16"));
        }
        catch { }
    }

    private static void AppendColor(StringBuilder sb, Color c)
    {
        sb.Append((int)Math.Round(c.r * 100)).Append(',')
          .Append((int)Math.Round(c.g * 100)).Append(',')
          .Append((int)Math.Round(c.b * 100)).Append('|');
    }

    private static void LogAudit()
    {
        try
        {
            var sb = new StringBuilder("[RFOpt] lighting audit");
            bool night = false, halloween = false;
            try
            {
                var gp = GameManager.GameParameters();
                if (gp != null) { night = gp.nightMode; halloween = gp.halloweenMode; }
            }
            catch { }
            sb.Append(" night=").Append(night ? 1 : 0).Append(" halloween=").Append(halloween ? 1 : 0);
            sb.Append(" amb=").Append(RenderSettings.ambientMode)
              .Append(" sky=").Append(RenderSettings.ambientSkyColor.ToString("0.00"))
              .Append(" eq=").Append(RenderSettings.ambientEquatorColor.ToString("0.00"))
              .Append(" gr=").Append(RenderSettings.ambientGroundColor.ToString("0.00"))
              .Append(" fog=").Append(RenderSettings.fog ? RenderSettings.fogColor.ToString("0.00") + "/" + RenderSettings.fogDensity.ToString("0.000") : "off")
              .Append(" skybox=").Append(RenderSettings.skybox != null ? RenderSettings.skybox.name : "none");
            Light sun = PrimarySun();
            sb.Append(" sun=").Append(sun != null ? sun.name + "/" + sun.intensity.ToString("0.00") + "/" + sun.color.ToString("0.00") : "none");
            if (probesCaptured) sb.Append(" probes=").Append(normalProbeSize.x.ToString("0")).Append("/").Append(nightProbeSize.x.ToString("0"));
            var ppm = PostProcessingManager.instance;
            if (ppm != null)
            {
                sb.Append(" ppAO=").Append(AoState(ppm.aoProfile)).Append("/").Append(AoState(ppm.ingameProfile));
                sb.Append(" ppCG=").Append(CgState(ppm.ingameProfile));
            }
            sb.Append(" cams=");
            var cams = Camera.allCameras;
            int shown = 0;
            for (int i = 0; i < cams.Length && shown < 5; i++)
            {
                var c = cams[i];
                if (c == null) continue;
                sb.Append(c.name).Append(":d").Append(c.depth).Append(":0x").Append(c.cullingMask.ToString("X8")).Append(" ");
                shown++;
            }
            Debug.Log(sb.ToString());
        }
        catch { }
    }

    private static string AoState(PostProcessProfile p)
    {
        try
        {
            var ao = p != null ? p.GetSetting<AmbientOcclusion>() : null;
            return ao == null ? "-" : (ao.active ? "1" : "0");
        }
        catch { return "?"; }
    }

    private static string CgState(PostProcessProfile p)
    {
        try
        {
            var cg = p != null ? p.GetSetting<ColorGrading>() : null;
            return cg == null ? "-" : (cg.active ? "1" : "0");
        }
        catch { return "?"; }
    }

    private static void ProbeCapabilities(Scene scene)
    {
        lightmapCount = 0;
        lightmapSlices = 0;
        try
        {
            var maps = LightmapSettings.lightmaps;
            lightmapCount = maps != null ? maps.Length : 0;
            for (int i = 0; i < lightmapCount; i++)
            {
                if (maps[i].lightmapColor != null) lightmapSlices++;
            }
        }
        catch { }
        try
        {
            var probes = LightmapSettings.lightProbes;
            lightProbeCount = probes != null ? probes.count : 0;
        }
        catch { lightProbeCount = 0; }

        directionalCount = 0;
        extraSuns = 0;
        lightDetails = "";
        Light todSun = null, todMoon = null;
        try
        {
            if (TimeOfDay.instance != null)
            {
                todSun = TimeOfDay.instance.GetSunlight();
                todMoon = TimeOfDay.instance.GetMoonlight();
            }
        }
        catch { }
        var lights = UnityEngine.Object.FindObjectsOfType<Light>(true);
        for (int i = 0; i < lights.Length; i++)
        {
            var l = lights[i];
            if (l == null || l.type != LightType.Directional) continue;
            if (!l.enabled || !l.gameObject.activeInHierarchy) continue;
            bool world = (l.cullingMask & 1) != 0;
            if (world) directionalCount++;
            bool expected = l == todSun || l == todMoon;
            if (!expected && world) extraSuns++;
            if (lightDetails.Length < 220)
            {
                lightDetails += " [" + (l.transform.parent != null ? l.transform.parent.name + "/" : "") + l.name
                    + " i=" + l.intensity.ToString("0.00") + " m=0x" + l.cullingMask.ToString("X")
                    + (expected ? " tod" : "") + "]";
            }
        }
        hasTimeOfDay = TimeOfDay.instance != null;
        hasProber = ReflectionProber.instance != null;
        hasSun = (GameManager.instance != null && GameManager.instance.sceneSunlight != null)
            || todSun != null || todMoon != null || directionalCount > 0;

        customPpCount = 0;
        var ppm = PostProcessingManager.instance;
        var volumes = UnityEngine.Object.FindObjectsOfType<PostProcessVolume>(true);
        for (int i = 0; i < volumes.Length; i++)
        {
            var v = volumes[i];
            if (v == null) continue;
            if (ppm != null && (v == ppm.globalVolume || v == ppm.aoVolume)) continue;
            int layer = v.gameObject.layer;
            if (layer == 28 || layer == 29) continue; // game PP layers
            customPpCount++;
            if (lightDetails.Length < 300) lightDetails += " [pp:" + v.name + " l=" + layer + "]";
        }

        triggerCount = 0;
        var comps = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>(true);
        for (int i = 0; i < comps.Length; i++)
        {
            if (comps[i] == null) continue;
            string n = comps[i].GetType().Name;
            if (n == "TriggerUpdateSunlight" || n == "TriggerUpdateAmbientLighting" ||
                n == "TriggerUpdateFog" || n == "TriggerSphereFogUpdate") triggerCount++;
        }
    }

    private static Mode ResolveMode()
    {
        try
        {
            string sname = SceneManager.GetActiveScene().name;
            Mode ov;
            if (overrides.TryGetValue(sname, out ov) && ov != Mode.Auto) return ov;
            if (overrides.TryGetValue(sceneKey, out ov) && ov != Mode.Auto) return ov;
        }
        catch { }
        if (configured != Mode.Auto) return configured;
        if (lightmapCount > 0 || lightProbeCount > 0) return Mode.Hybrid;
        if (extraSuns > 0) return Mode.Hybrid;
        if (customPpCount > 0) return Mode.Hybrid;
        if (!hasSun) return Mode.Legacy;
        if (!hasTimeOfDay && !hasProber) return Mode.Legacy;
        return Mode.Replace;
    }

    private static string BuildReason()
    {
        try
        {
            string sname = SceneManager.GetActiveScene().name;
            if (overrides.ContainsKey(sname) || overrides.ContainsKey(sceneKey)) return "per-map override";
        }
        catch { }
        if (configured != Mode.Auto) return "forced " + configured;
        if (lightmapCount > 0 || lightProbeCount > 0) return "baked GI present";
        if (extraSuns > 0) return "extra directional lights";
        if (customPpCount > 0) return "custom PostProcessVolume";
        if (!hasSun) return "no reliable scene sun";
        if (!hasTimeOfDay && !hasProber) return "custom lighting setup";
        return "official-style single sun";
    }

    public static void Tick(bool ownsCore)
    {
        try
        {
            if (!captured)
            {
                if (InGame() && SceneManager.GetActiveScene().IsValid())
                    CaptureScene(SceneManager.GetActiveScene());
                if (!captured) return;
            }

            MaybeLogStateHash();

            bool want = ownsCore && (resolved == Mode.Replace || resolved == Mode.Hybrid);
            if (want != suppress)
            {
                suppress = want;
                if (suppress) Apply();
                else RestoreIfApplied();
            }
            if (!suppress)
            {
                RFOptInteriorLighting.Reset();
                return;
            }

            if (resolved == Mode.Replace)
            {
                // Check external writes BEFORE the interior fade rewrites RenderSettings
                // and updates the expected values; otherwise map scripts would be masked.
                if (Time.unscaledTime >= nextWatch) CheckDrift();
                if (resolved != Mode.Replace) return;
                RFOptInteriorLighting.Tick(true, PrimarySun(), baseSky, baseEq, baseGround,
                    baseSunIntensity, baseReflectionIntensity);
            }
            else
            {
                RFOptInteriorLighting.Reset();
            }

            if (Time.unscaledTime < nextWatch) return;
            nextWatch = Time.unscaledTime + 1f;
            Watch();
        }
        catch (Exception e)
        {
            if (Time.unscaledTime - lastDriftLog > 10f)
            {
                lastDriftLog = Time.unscaledTime;
                Debug.Log("[RFOpt] legacy lighting tick failed " + e.GetType().Name + ": " + e.Message);
            }
        }
    }

    private static void Apply()
    {
        if (applied) return;
        applied = true;
        if (resolved == Mode.Replace)
        {
            ApplyBaseline();
            DisableFpl();
            DisableTriggers();
            DisableCitadel();
            SuppressProbes();
            SuppressGamePp();
        }
        else if (resolved == Mode.Hybrid)
        {
            DisableFpl();
        }
        Debug.Log("[RFOpt] legacy lighting " + (resolved == Mode.Replace ? "replaced (bridge baseline)" : "hybrid: old global lighting kept, FPLightIntensity removed"));
    }

    public static void OnTimeOfDayStart()
    {
        if (!captured) CaptureScene(SceneManager.GetActiveScene());
        if (resolved == Mode.Replace) ApplyBaseline();
    }

    // Halloween swaps in a map-authored theme and disables TimeOfDay. Auto mode must not
    // overwrite that theme with the neutral bridge baseline.
    public static void OnGameStart()
    {
        try
        {
            var gp = GameManager.GameParameters();
            if (gp == null || !gp.halloweenMode) return;
            bool overrideMode = false;
            try { overrideMode = overrides.ContainsKey(SceneManager.GetActiveScene().name) || overrides.ContainsKey(sceneKey); } catch { }
            if (configured != Mode.Auto || overrideMode) return;
            if (resolved == Mode.Legacy) return;
            resolved = Mode.Legacy;
            RestoreIfApplied();
            Debug.Log("[RFOpt] halloween detected; map theme owns lighting (legacy fallback)");
        }
        catch { }
    }

    public static void OnGameManagerLightUpdated()
    {
        if (suppress && resolved == Mode.Replace) ApplyBaseline();
    }

    private static void ApplyBaseline()
    {
        if (resolved != Mode.Replace) return;
        try
        {
            bool night = false;
            try { night = GameManager.GameParameters() != null && GameManager.GameParameters().nightMode; } catch { }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            if (night)
            {
                RenderSettings.ambientSkyColor = new Color(0.060f, 0.070f, 0.090f);
                RenderSettings.ambientEquatorColor = new Color(0.045f, 0.050f, 0.065f);
                RenderSettings.ambientGroundColor = new Color(0.030f, 0.030f, 0.035f);
            }
            else
            {
                RenderSettings.ambientSkyColor = new Color(0.32f, 0.34f, 0.38f);
                RenderSettings.ambientEquatorColor = new Color(0.26f, 0.26f, 0.27f);
                RenderSettings.ambientGroundColor = new Color(0.16f, 0.15f, 0.14f);
            }
            RenderSettings.ambientIntensity = 1f;

            Light sun = PrimarySun();
            if (sun != null)
            {
                var state = FindSun(sun);
                if (state != null)
                {
                    sun.enabled = true;
                    sun.intensity = state.intensity > 0f ? state.intensity : 1f;
                    sun.color = state.color;
                    sun.cullingMask = state.cullingMask;
                    sun.shadows = state.shadows;
                    sun.shadowStrength = 0.7f;
                    RFOptShadowQuality.ApplySun(sun);
                }
            }
            baseSky = RenderSettings.ambientSkyColor;
            baseEq = RenderSettings.ambientEquatorColor;
            baseGround = RenderSettings.ambientGroundColor;
            baseAmbInt = RenderSettings.ambientIntensity;
            baseFog = RenderSettings.fogColor;
            baseFogDensity = RenderSettings.fogDensity;
            baseReflectionIntensity = reflectionIntensity;
            if (sun != null) { baseSunColor = sun.color; baseSunIntensity = sun.intensity; }
            expSky = baseSky; expEq = baseEq; expGround = baseGround;
            expSunIntensity = baseSunIntensity; expReflection = baseReflectionIntensity;
            Debug.Log("[RFOpt] baseline " + (night ? "night" : "day")
                + " sky=" + baseSky.ToString("0.00") + " eq=" + baseEq.ToString("0.00")
                + " gr=" + baseGround.ToString("0.00")
                + " sun=" + (sun != null ? sun.name + "/" + sun.intensity.ToString("0.00") : "none"));
            driftCount = 0;
            RecomputeGameCache(sun);
        }
        catch { }
    }

    private static Light PrimarySun()
    {
        try
        {
            var tod = TimeOfDay.instance;
            if (tod != null)
            {
                bool night = false;
                try { night = GameManager.GameParameters() != null && GameManager.GameParameters().nightMode; } catch { }
                Light l = night ? tod.GetMoonlight() : tod.GetSunlight();
                if (l != null) return l;
            }
        }
        catch { }
        try { if (GameManager.instance != null && GameManager.instance.sceneSunlight != null) return GameManager.instance.sceneSunlight; } catch { }
        for (int i = 0; i < suns.Count; i++)
        {
            if (suns[i].light != null && suns[i].light.enabled) return suns[i].light;
        }
        return suns.Count > 0 ? suns[0].light : null;
    }

    private static LightState FindSun(Light l)
    {
        for (int i = 0; i < suns.Count; i++) if (suns[i].light == l) return suns[i];
        return null;
    }

    private static void RecomputeGameCache(Light sun)
    {
        try
        {
            var gm = GameManager.instance;
            if (gm == null) return;
            gm.sceneAmbientColor = (RenderSettings.ambientSkyColor + RenderSettings.ambientEquatorColor + RenderSettings.ambientGroundColor) / 3f;
            gm.sceneAmbientColor.a = 1f;
            if (sun != null)
            {
                gm.sceneSunlight = sun;
                gm.sceneSunlightDefaultIntensity = sun.intensity;
                gm.sceneSunlightColorMultIntensity = sun.color * sun.intensity;
                gm.sceneSunlightColorMultIntensity.a = 1f;
            }
        }
        catch { }
    }

    // Interior scaling records only the expected values; the unscaled baseline stays intact
    // so the fade math cannot compound. Drift compares against these expected values.
    public static void AcceptInteriorBaseline(Color sky, Color eq, Color ground, float sunIntensity, float reflection)
    {
        expSky = sky;
        expEq = eq;
        expGround = ground;
        expSunIntensity = sunIntensity;
        expReflection = reflection;
    }

    public static void RefreshGameCacheForInterior()
    {
        RecomputeGameCache(PrimarySun());
    }

    private static void Remember(List<CompState> list, Behaviour b)
    {
        if (b == null) return;
        for (int i = 0; i < list.Count; i++) if (list[i].comp == b) return;
        list.Add(new CompState { comp = b, enabled = b.enabled });
    }

    private static void DisableFpl()
    {
        var all = UnityEngine.Object.FindObjectsOfType<FPLightIntensity>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null) continue;
            Remember(fpl, all[i]);
            all[i].enabled = false;
        }
    }

    private static void DisableTriggers()
    {
        // Local fog (TriggerSphereFogUpdate/SphereFog/MineDarkness) is gameplay and
        // must stay with the map. Only global lighting triggers are suppressed, and
        // runtime-instantiated ones are picked up by a targeted rescan.
        if (Time.unscaledTime >= nextTriggerScan)
        {
            nextTriggerScan = Time.unscaledTime + 2f;
            try
            {
                var all = UnityEngine.Object.FindObjectsOfType<Ravenfield.Trigger.TriggerBaseComponent>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    var t = all[i];
                    if (t == null) continue;
                    string n = t.GetType().Name;
                    bool global = n == "TriggerUpdateSunlight" || n == "TriggerUpdateAmbientLighting" ||
                                  n == "TriggerUpdateFog";
                    if (!global)
                    {
                        var sky = t as Ravenfield.Trigger.TriggerChangeMaterial;
                        global = sky != null && sky.targetType == Ravenfield.Trigger.TriggerChangeMaterial.TargetType.Skybox;
                    }
                    if (global) Remember(triggers, t);
                }
            }
            catch { }
        }
        for (int i = 0; i < triggers.Count; i++)
        {
            var s = triggers[i];
            if (s.comp != null && s.comp.enabled) s.comp.enabled = false;
        }
    }

    private static void DisableCitadel()
    {
        foreach (var s in citadel)
        {
            if (s.comp != null) s.comp.enabled = false;
        }
    }

    private static void SuppressProbes()
    {
        try
        {
            var rp = ReflectionProber.instance;
            if (rp == null) return;
            if (rp.normalProbe != null) rp.normalProbe.size = Vector3.zero;
            if (rp.nightVisionProbe != null) rp.nightVisionProbe.size = Vector3.zero;
        }
        catch { }
    }

    public static void SuppressGamePp()
    {
        if (!SuppressGamePP) return;
        for (int i = 0; i < profiles.Count; i++)
        {
            var p = profiles[i];
            if (p.profile == null) continue;
            try
            {
                var ao = p.profile.GetSetting<AmbientOcclusion>();
                if (ao != null)
                {
                    ao.active = false;
                    ao.enabled = new BoolParameter { value = false, overrideState = true };
                }
                var cg = p.profile.GetSetting<ColorGrading>();
                if (cg != null)
                {
                    cg.active = false;
                    cg.enabled = new BoolParameter { value = false, overrideState = true };
                }
            }
            catch { }
        }
    }

    private static void CaptureProfiles()
    {
        profiles.Clear();
        var ppm = PostProcessingManager.instance;
        if (ppm == null) return;
        AddProfile(ppm.ingameProfile);
        AddProfile(ppm.menuProfile);
        AddProfile(ppm.aoProfile);
        AddProfile(ppm.nightVisionProfile);
        if (ppm.globalVolume != null) AddProfile(ppm.globalVolume.sharedProfile);
        if (ppm.aoVolume != null) AddProfile(ppm.aoVolume.sharedProfile);
        if (ppm.aoVolume != null) AddProfile(ppm.aoVolume.profile);
    }

    private static void AddProfile(PostProcessProfile p)
    {
        if (p == null) return;
        for (int i = 0; i < profiles.Count; i++) if (profiles[i].profile == p) return;
        var st = new ProfileState { profile = p };
        try
        {
            var ao = p.GetSetting<AmbientOcclusion>();
            if (ao != null) { st.aoActive = ao.active; st.aoEnabled = ao.enabled.value; }
            var cg = p.GetSetting<ColorGrading>();
            if (cg != null) { st.cgActive = cg.active; st.cgEnabled = cg.enabled.value; }
        }
        catch { }
        profiles.Add(st);
    }

    public static void ApplyShadowQuality()
    {
        if (!RFOptGraphicsConfig.Enabled || RFOptGraphicsConfig.IsGame) return;
        if (resolved != Mode.Replace) return;
        try
        {
            Light sun = PrimarySun();
            if (sun == null) return;
            sun.shadowStrength = 0.7f;
            RFOptShadowQuality.ApplySun(sun);
        }
        catch { }
    }

    private static void Watch()
    {
        if (resolved == Mode.Replace)
        {
            DisableFpl();
            DisableTriggers();
            DisableCitadel();
            SuppressProbes();
            SuppressGamePp();
            if (!applied) Apply();
            ApplyShadowQuality();
        }
        else if (resolved == Mode.Hybrid)
        {
            DisableFpl();
        }
    }

    private static void CheckDrift()
    {
        try
        {
            if (!DriftDetected())
            {
                driftCount = 0;
                return;
            }
            driftCount++;
            if (driftCount < 2) return;
            bool overrideMode = false;
            try { overrideMode = overrides.ContainsKey(SceneManager.GetActiveScene().name) || overrides.ContainsKey(sceneKey); } catch { }
            if (configured == Mode.Auto && !overrideMode)
            {
                Debug.Log("[RFOpt] lighting drift detected; auto downgrade to legacy (map owns lighting)");
                resolved = Mode.Legacy;
                RestoreIfApplied();
                return;
            }
            if (Time.unscaledTime - lastDriftLog > 10f)
            {
                lastDriftLog = Time.unscaledTime;
                Debug.Log("[RFOpt] lighting drift detected; reasserting replace baseline");
            }
            ApplyBaseline();
        }
        catch { }
    }

    private static bool DriftDetected()
    {
        try
        {
            if ((RenderSettings.ambientSkyColor - expSky).maxColorComponent > 0.02f) return true;
            if ((RenderSettings.ambientEquatorColor - expEq).maxColorComponent > 0.02f) return true;
            if ((RenderSettings.ambientGroundColor - expGround).maxColorComponent > 0.02f) return true;
            if (Mathf.Abs(RenderSettings.ambientIntensity - baseAmbInt) > 0.02f) return true;
            if (Mathf.Abs(RenderSettings.reflectionIntensity - expReflection) > 0.03f) return true;
            if (RenderSettings.fog && ((RenderSettings.fogColor - baseFog).maxColorComponent > 0.03f ||
                Mathf.Abs(RenderSettings.fogDensity - baseFogDensity) > 0.002f)) return true;
            Light sun = PrimarySun();
            if (sun != null && (Mathf.Abs(sun.intensity - expSunIntensity) > 0.03f ||
                (sun.color - baseSunColor).maxColorComponent > 0.03f)) return true;
        }
        catch { }
        return false;
    }

    private static void RestoreIfApplied()
    {
        RFOptInteriorLighting.Reset();
        if (!applied) { suppress = false; return; }
        applied = false;
        suppress = false;
        try
        {
            RenderSettings.ambientMode = ambMode;
            RenderSettings.ambientLight = ambLight;
            RenderSettings.ambientSkyColor = ambSky;
            RenderSettings.ambientEquatorColor = ambEquator;
            RenderSettings.ambientGroundColor = ambGround;
            RenderSettings.ambientIntensity = ambIntensity;
            RenderSettings.reflectionIntensity = reflectionIntensity;
            RenderSettings.fog = fog;
            RenderSettings.fogMode = fogMode;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = fogDensity;
            RenderSettings.skybox = skybox;
            RenderSettings.haloStrength = halo;
            RenderSettings.flareStrength = flare;

            for (int i = 0; i < suns.Count; i++)
            {
                var s = suns[i];
                if (s.light == null) continue;
                s.light.enabled = s.enabled;
                s.light.intensity = s.intensity;
                s.light.color = s.color;
                s.light.cullingMask = s.cullingMask;
                s.light.shadows = s.shadows;
                s.light.shadowStrength = s.shadowStrength;
                s.light.shadowBias = s.shadowBias;
                s.light.shadowNormalBias = s.shadowNormalBias;
                s.light.shadowCustomResolution = s.shadowCustomResolution;
                s.light.shadowNearPlane = s.shadowNearPlane;
                s.light.transform.rotation = s.rotation;
            }
            foreach (var s in fpl) if (s.comp != null) s.comp.enabled = s.enabled;
            foreach (var s in triggers) if (s.comp != null) s.comp.enabled = s.enabled;
            foreach (var s in citadel) if (s.comp != null) s.comp.enabled = s.enabled;

            var rp = ReflectionProber.instance;
            if (rp != null && probesCaptured)
            {
                if (rp.normalProbe != null) rp.normalProbe.size = normalProbeSize;
                if (rp.nightVisionProbe != null) rp.nightVisionProbe.size = nightProbeSize;
            }

            for (int i = 0; i < profiles.Count; i++)
            {
                var p = profiles[i];
                if (p.profile == null) continue;
                var ao = p.profile.GetSetting<AmbientOcclusion>();
                if (ao != null) { ao.active = p.aoActive; ao.enabled = new BoolParameter { value = p.aoEnabled, overrideState = true }; }
                var cg = p.profile.GetSetting<ColorGrading>();
                if (cg != null) { cg.active = p.cgActive; cg.enabled = new BoolParameter { value = p.cgEnabled, overrideState = true }; }
            }

            try
            {
                var tod = TimeOfDay.instance;
                if (tod != null)
                {
                    tod.StartGame();
                    Debug.Log("[RFOpt] legacy lighting restored via TimeOfDay");
                }
                else
                {
                    var ppm = PostProcessingManager.instance;
                    if (ppm != null) PostProcessingManager.OnOptionsApplied();
                }
            }
            catch { }
            if (nightVisionWasOn)
            {
                try
                {
                    var nv = UnityEngine.Object.FindObjectOfType<NightVision>();
                    if (nv != null && !NightVision.isEnabled) nv.ToggleEnable();
                }
                catch { }
            }
            RecomputeGameCache(PrimarySun());
            Debug.Log("[RFOpt] legacy lighting restored");
        }
        catch (Exception e)
        {
            Debug.Log("[RFOpt] legacy lighting restore failed " + e.GetType().Name + ": " + e.Message);
        }
    }

    private static void ClearSnapshot()
    {
        suns.Clear();
        fpl.Clear();
        triggers.Clear();
        citadel.Clear();
        profiles.Clear();
        probesCaptured = false;
        applied = false;
        suppress = false;
        nextWatch = 0f;
    }
}

