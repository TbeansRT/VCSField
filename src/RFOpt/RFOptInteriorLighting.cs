using System;
using UnityEngine;

// Indoor/exterior transition for the replace-mode bridge lighting. Ray probes detect a
// ceiling and blocked sun, then ambient/sun/reflection are faded to interior levels.
// Hybrid/legacy modes never call Tick so map-authored lighting stays untouched.
public static class RFOptInteriorLighting
{
    private static readonly Vector3[] CeilDirs =
    {
        new Vector3(0f, 1f, 0f),
        new Vector3(0.45f, 1f, 0f),
        new Vector3(-0.45f, 1f, 0f),
        new Vector3(0f, 1f, 0.45f),
        new Vector3(0f, 1f, -0.45f),
    };

    private static readonly Vector3[] WallDirs = new Vector3[8];

    private static bool dirsBuilt;
    private static float nextSample;
    private static bool indoorTarget;
    private static float indoorSince;
    private static float outdoorSince;
    private static float indoorT;
    private static bool lastAppliedState;
    private static float lastCacheT = -1f;
    private static float nextDiag;
    private static int lastCeil, lastWalls;
    private static bool lastSunBlocked;

    private static readonly RaycastHit[] hits = new RaycastHit[8];

    public static float IndoorFactor { get { return indoorT; } }

    public static Camera ActiveCameraForTest()
    {
        return ActiveCamera();
    }

    private static void BuildDirs()
    {
        if (dirsBuilt) return;
        dirsBuilt = true;
        for (int i = 0; i < WallDirs.Length; i++)
        {
            float a = i * Mathf.PI * 2f / WallDirs.Length;
            WallDirs[i] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
        }
    }

    public static void Tick(bool ownsCore, Light sun, Color baseSky, Color baseEq, Color baseGround,
        float baseSunIntensity, float baseReflection)
    {
        if (!ownsCore)
        {
            Reset();
            return;
        }
        BuildDirs();
        var cam = ActiveCamera();
        if (cam == null)
        {
            Reset();
            return;
        }
        if (Time.unscaledTime >= nextSample)
        {
            nextSample = Time.unscaledTime + 0.1f;
            Sample(cam, sun);
        }
        if (Environment.GetEnvironmentVariable("RFOPT_INDOORLOG") == "1" && Time.unscaledTime >= nextDiag)
        {
            nextDiag = Time.unscaledTime + 5f;
            Debug.Log("[RFOpt] interior probe cam=" + cam.name + " pos=" + cam.transform.position
                + " ceil=" + lastCeil + "/" + CeilDirs.Length + " walls=" + lastWalls + "/" + WallDirs.Length
                + " sunBlocked=" + (lastSunBlocked ? 1 : 0) + " target=" + (indoorTarget ? 1 : 0)
                + " t=" + indoorT.ToString("0.00"));
        }
        float target = indoorTarget ? 1f : 0f;
        float speed = indoorTarget ? 4f : 5f;
        indoorT = Mathf.MoveTowards(indoorT, target, Time.unscaledDeltaTime * speed);

        bool night = false;
        try { night = GameManager.GameParameters() != null && GameManager.GameParameters().nightMode; } catch { }
        float sunScale = night ? 0.50f : 0.65f;
        float ambScale = night ? 0.90f : 0.85f;
        float reflScale = 0.75f;

        float sunMul = Mathf.Lerp(1f, sunScale, indoorT);
        float ambMul = Mathf.Lerp(1f, ambScale, indoorT);
        float reflMul = Mathf.Lerp(1f, reflScale, indoorT);

        float sunValue = sun != null ? baseSunIntensity * sunMul : baseSunIntensity;
        Color sky = baseSky * ambMul;
        Color eq = baseEq * ambMul;
        Color gr = baseGround * ambMul;
        sky.a = 1f; eq.a = 1f; gr.a = 1f;
        float reflValue = baseReflection * reflMul;

        bool dirty = Mathf.Abs(RenderSettings.reflectionIntensity - reflValue) > 0.004f
            || (RenderSettings.ambientSkyColor - sky).maxColorComponent > 0.004f
            || (RenderSettings.ambientEquatorColor - eq).maxColorComponent > 0.004f
            || (RenderSettings.ambientGroundColor - gr).maxColorComponent > 0.004f;
        if (sun != null && Mathf.Abs(sun.intensity - sunValue) > 0.005f) dirty = true;
        if (!dirty)
        {
            return;
        }

        if (sun != null)
        {
            sun.intensity = sunValue;
        }
        RenderSettings.ambientSkyColor = sky;
        RenderSettings.ambientEquatorColor = eq;
        RenderSettings.ambientGroundColor = gr;
        RenderSettings.reflectionIntensity = reflValue;

        RFOptLegacyLighting.AcceptInteriorBaseline(sky, eq, gr, sunValue, reflValue);

        if (Mathf.Abs(indoorT - lastCacheT) > 0.2f)
        {
            lastCacheT = indoorT;
            RFOptLegacyLighting.RefreshGameCacheForInterior();
        }
        bool state = indoorT > 0.5f;
        if (state != lastAppliedState)
        {
            lastAppliedState = state;
            Debug.Log("[RFOpt] interior lighting " + (state ? "engaged" : "released")
                + " t=" + indoorT.ToString("0.00"));
        }
    }

    public static void Reset()
    {
        indoorTarget = false;
        indoorSince = 0f;
        outdoorSince = 0f;
        indoorT = 0f;
        lastAppliedState = false;
        lastCacheT = -1f;
        nextSample = 0f;
    }

    private static Camera ActiveCamera()
    {
        try
        {
            var fps = LocalPlayer.controller as FpsActorController;
            if (fps != null)
            {
                var c = fps.GetActiveCamera();
                if (c == null) c = fps.fpCamera;
                if (c != null && c.enabled) return c;
            }
        }
        catch { }
        try { if (Camera.main != null && Camera.main.enabled) return Camera.main; } catch { }
        try
        {
            var cams = Camera.allCameras;
            for (int i = 0; i < cams.Length; i++)
            {
                if (cams[i] != null && cams[i].name.Contains("Scenery")) return cams[i];
            }
        }
        catch { }
        return null;
    }

    private static void Sample(Camera cam, Light sun)
    {
        Vector3 p = cam.transform.position + Vector3.up * 0.4f;
        int ceilHits = 0;
        for (int i = 0; i < CeilDirs.Length; i++)
        {
            if (StaticHit(p, CeilDirs[i].normalized, 6f)) ceilHits++;
        }
        int wallHits = 0;
        for (int i = 0; i < WallDirs.Length; i++)
        {
            if (StaticHit(p, WallDirs[i], 14f)) wallHits++;
        }
        bool sunBlocked = false;
        if (sun != null)
        {
            Vector3 toSun = -sun.transform.forward;
            sunBlocked = StaticHit(p, toSun.normalized, 60f);
        }
        float ceil = ceilHits / (float)CeilDirs.Length;
        float walls = wallHits / (float)WallDirs.Length;
        lastCeil = ceilHits;
        lastWalls = wallHits;
        lastSunBlocked = sunBlocked;
        bool looksIndoor = (ceil >= 0.75f && sunBlocked) || ceil >= 0.90f || (ceil >= 0.60f && sunBlocked && walls >= 0.85f);
        float now = Time.unscaledTime;
        if (looksIndoor)
        {
            outdoorSince = 0f;
            if (indoorSince <= 0f) indoorSince = now;
            if (now - indoorSince >= 0.10f) indoorTarget = true;
        }
        else
        {
            indoorSince = 0f;
            if (outdoorSince <= 0f) outdoorSince = now;
            if (now - outdoorSince >= 0.20f) indoorTarget = false;
        }
    }

    private static bool StaticHit(Vector3 origin, Vector3 dir, float dist)
    {
        int n = Physics.RaycastNonAlloc(origin, dir, hits, dist, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var h = hits[i];
            if (h.collider == null) continue;
            if (h.collider.attachedRigidbody != null) continue;
            if (h.collider.GetComponentInParent<Actor>() != null) continue;
            return true;
        }
        return false;
    }
}
