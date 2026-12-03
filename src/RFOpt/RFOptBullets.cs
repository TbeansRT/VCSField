using System.Collections;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// Player-gun projectile feedback: short additive tracer trails and
// world-impact sparks + smoke. Everything is created at runtime and pooled;
// no prefabs, BepInEx files or game assets are modified.
public static class RFOptBullets
{
    public static bool MasterEnabled = true;
    public static bool TrailsEnabled = true;
    public static bool ImpactsEnabled = true;
    public static int TrailCount;
    public static int ImpactCount;
    public static float MaxRange = 160f;
    public static int MaxImpactRate = 60;
    private static bool initialized;
    private static float impactWindowStart;
    private static int impactWindowCount;

    public static bool TryConsumeImpact()
    {
        float now = Time.unscaledTime;
        if (now - impactWindowStart >= 1f)
        {
            impactWindowStart = now;
            impactWindowCount = 0;
        }
        if (impactWindowCount >= MaxImpactRate) return false;
        impactWindowCount++;
        return true;
    }

    public static void SetMasterEnabled(bool on)
    {
        if (MasterEnabled == on) return;
        MasterEnabled = on;
        Debug.Log("[RFOpt] bullet fx master=" + (on ? 1 : 0));
    }

    public static void Initialize()
    {
        if (initialized) return;
        initialized = true;
        LoadConfig();
        try
        {
            RFOptAoBundle.EnsureLoaded();
            var go = new GameObject("RFOptBulletFx");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<RFOptBulletDriver>();
        }
        catch (Exception e)
        {
            Debug.Log("[RFOpt] bullet fx init failed " + e.GetType().Name);
        }
        Debug.Log("[RFOpt] bullet fx master=" + (MasterEnabled ? 1 : 0) + " trails=" + (TrailsEnabled ? 1 : 0) + " impacts=" + (ImpactsEnabled ? 1 : 0));
    }

    private static void LoadConfig()
    {
        bool trails = true;
        bool impacts = true;
        float range = 160f;
        int rate = 60;
        try
        {
            string cfg = Path.Combine(Path.GetDirectoryName(Application.dataPath), "RFOpt.cfg");
            if (File.Exists(cfg))
            {
                string[] lines = File.ReadAllLines(cfg);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string val = line.Substring(eq + 1).Trim().ToLowerInvariant();
                    if (key == "bullettrails") trails = val != "0" && val != "false";
                    else if (key == "bulletimpacts") impacts = val != "0" && val != "false";
                    else if (key == "bulletfxrange") { float f; if (float.TryParse(val, out f) && f > 10f) range = f; }
                    else if (key == "bulletfxrate") { int n; if (int.TryParse(val, out n) && n >= 0) rate = n; }
                }
            }
        }
        catch { }
        try { var e = Environment.GetEnvironmentVariable("RFOPT_BULLETTRAIL"); if (e != null) trails = e != "0"; } catch { }
        try { var e = Environment.GetEnvironmentVariable("RFOPT_BULLETIMPACT"); if (e != null) impacts = e != "0"; } catch { }
        TrailsEnabled = trails;
        ImpactsEnabled = impacts;
        MaxRange = range;
        MaxImpactRate = rate;
    }

    internal static void AttachTrail(Projectile p)
    {
        if (p == null || !MasterEnabled) return;
        var existing = p.GetComponent<RFOptBulletTrailFx>();
        if (existing != null)
        {
            existing.Rebind(p);
            return;
        }
        if (p.GetType() == typeof(Projectile)) TrailCount++;
        p.gameObject.AddComponent<RFOptBulletTrailFx>().Bind(p);
    }

    public static void SpawnImpact(Vector3 point, Vector3 normal)
    {
        if (!MasterEnabled || !ImpactsEnabled) return;
        if (!TryConsumeImpact()) return;
        ImpactCount++;
        RFOptImpactFx.Play(point, normal);
    }
}

public class RFOptBulletDriver : MonoBehaviour
{
    public static RFOptBulletDriver Active;
    private readonly HashSet<int> subscribed = new HashSet<int>();
    private float nextScan;

    private void OnEnable() { Active = this; }
    private void OnDisable() { if (Active == this) Active = null; }

    private void Update()
    {
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + 0.5f;
        ScanAll();
    }

    public void ForceScan() { nextScan = 0f; ScanAll(); }

    private void ScanAll()
    {
        ActorManager manager = ActorManager.instance;
        if (manager != null)
        {
            List<Actor> actors = manager.actors;
            if (actors != null)
            {
                for (int i = 0; i < actors.Count; i++)
                {
                    Actor a = actors[i];
                    if (a == null || a.weapons == null) continue;
                    for (int s = 0; s < a.weapons.Length; s++) Subscribe(a.weapons[s]);
                }
            }
            List<Vehicle> vehicles = manager.vehicles;
            if (vehicles != null)
            {
                for (int i = 0; i < vehicles.Count; i++)
                {
                    Vehicle v = vehicles[i];
                    if (v == null || v.seats == null) continue;
                    for (int s = 0; s < v.seats.Count; s++)
                    {
                        Seat seat = v.seats[s];
                        if (seat == null || seat.weapons == null) continue;
                        for (int w = 0; w < seat.weapons.Length; w++) Subscribe(seat.weapons[w]);
                    }
                }
            }
        }
        Actor player = LocalPlayer.actor;
        if (player != null && player.weapons != null)
        {
            for (int s = 0; s < player.weapons.Length; s++) Subscribe(player.weapons[s]);
        }
    }

    private void Subscribe(Weapon w)
    {
        if (w == null) return;
        if (!subscribed.Add(w.GetInstanceID())) return;
        try { w.onSpawnProjectiles.AddListener(OnSpawn); } catch { }
    }

    private void OnSpawn(Projectile[] projectiles)
    {
        if (!RFOptBullets.MasterEnabled || !RFOptBullets.TrailsEnabled || projectiles == null) return;
        for (int i = 0; i < projectiles.Length; i++)
        {
            Projectile p = projectiles[i];
            if (p == null) continue;
            if (p is ExplodingProjectile || p is GrenadeProjectile || p is RigidbodyProjectile) continue;
            if (p.configuration == null || p.configuration.speed < 60f) continue;
            RFOptBullets.AttachTrail(p);
        }
    }
}

public class RFOptBulletTrailFx : MonoBehaviour
{
    private Projectile projectile;
    private TrailRenderer trail;
    private Transform glow;
    private bool trailOn;
    private Vector3 lastPos;
    private Vector3 lastVel;
    private static int diagCount;

    public void Bind(Projectile p)
    {
        projectile = p;
        RFOptBulletAssets.Ensure();
        var go = new GameObject("RFOptTrail");
        go.transform.SetParent(transform, false);
        trail = go.AddComponent<TrailRenderer>();
        trail.autodestruct = false;
        float speed = Mathf.Max(1f, p.configuration != null ? p.configuration.speed : 300f);
        trail.time = Mathf.Clamp(16f / speed, 0.05f, 0.085f);
        trail.minVertexDistance = 0.15f;
        trail.widthMultiplier = 0.09f;
        trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0.3f);
        var grad = new Gradient();
        grad.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.9f, 0.66f), 0f),
                new GradientColorKey(new Color(1f, 0.76f, 0.42f), 0.55f),
                new GradientColorKey(new Color(0.88f, 0.6f, 0.28f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0.55f, 0.35f),
                new GradientAlphaKey(0f, 1f)
            });
        trail.colorGradient = grad;
        trail.sharedMaterial = RFOptBulletAssets.TrailMaterial;
        trail.textureMode = LineTextureMode.Stretch;
        trail.alignment = LineAlignment.View;
        trail.numCapVertices = 2;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.generateLightingData = false;
        trail.Clear();

        var glowGo = new GameObject("RFOptGlow");
        glowGo.transform.SetParent(go.transform, false);
        var glowMf = glowGo.AddComponent<MeshFilter>();
        glowMf.sharedMesh = RFOptBulletAssets.QuadMesh;
        var glowMr = glowGo.AddComponent<MeshRenderer>();
        glowMr.sharedMaterial = RFOptBulletAssets.GlowMaterial;
        glowMr.shadowCastingMode = ShadowCastingMode.Off;
        glowMr.receiveShadows = false;
        glowMr.lightProbeUsage = LightProbeUsage.Off;
        glowMr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        glow = glowGo.transform;

        SetTrail(true);
        lastPos = transform.position;
        lastVel = p.velocity;
        if (diagCount < 3)
        {
            diagCount++;
            Debug.Log("[RFOpt] bullet trail speed=" + speed
                + " time=" + trail.time.ToString("0.000")
                + " width=" + trail.widthMultiplier
                + " layer=" + gameObject.layer + "/" + go.layer
                + " shader=" + (trail.sharedMaterial != null ? trail.sharedMaterial.shader.name : "null")
                + " emitting=" + trail.emitting + " pl=" + p.firedByPlayer + " ai=" + p.firedByAI);
        }
    }

    public void Rebind(Projectile p)
    {
        projectile = p;
        if (trail == null) return;
        float speed = Mathf.Max(1f, p.configuration != null ? p.configuration.speed : 300f);
        trail.time = Mathf.Clamp(16f / speed, 0.05f, 0.085f);
        trail.Clear();
        SetTrail(true);
        lastPos = transform.position;
        lastVel = p.velocity;
    }

    private void Update()
    {
        if (projectile == null) return;
        Camera cam = LocalPlayer.controller != null ? LocalPlayer.controller.fpCamera : null;
        bool on = RFOptBullets.MasterEnabled && (projectile.firedByPlayer || projectile.firedByAI);
        if (on && RFOptBullets.MaxRange > 0f)
        {
            if (cam != null && (transform.position - cam.transform.position).sqrMagnitude > RFOptBullets.MaxRange * RFOptBullets.MaxRange)
                on = false;
        }
        if (on != trailOn) SetTrail(on);
        if (on)
        {
            lastPos = transform.position;
            lastVel = projectile.velocity;
        }
        if (glow != null && cam != null)
        {
            glow.position = transform.position;
            glow.rotation = cam.transform.rotation;
            float dist = Vector3.Distance(transform.position, cam.transform.position);
            float size = Mathf.Clamp(0.07f + dist * 0.0018f, 0.07f, 0.32f);
            glow.localScale = new Vector3(size, size, 1f);
        }
    }

    private void SetTrail(bool on)
    {
        trailOn = on;
        if (trail == null) return;
        if (on) trail.Clear();
        trail.emitting = on;
        trail.enabled = on;
        if (glow != null) glow.gameObject.SetActive(on);
    }

    private void OnDisable()
    {
        if (projectile == null) return;
        if (!projectile.firedByPlayer && !projectile.firedByAI) return;
        if (!RFOptBullets.MasterEnabled || !RFOptBullets.ImpactsEnabled || lastVel.sqrMagnitude < 1f) return;
        Camera cam = LocalPlayer.controller != null ? LocalPlayer.controller.fpCamera : null;
        if (cam == null) return;
        if ((lastPos - cam.transform.position).sqrMagnitude > RFOptBullets.MaxRange * RFOptBullets.MaxRange) return;
        float step = Mathf.Max(Time.deltaTime, 0.0167f);
        float range = Mathf.Clamp(lastVel.magnitude * step * 3f + 0.6f, 0.6f, 16f);
        RaycastHit hit;
        if (!Physics.Raycast(new Ray(lastPos, lastVel.normalized), out hit, range, Projectile.HIT_MASK_STATIC_LEVEL_GEOMETRY, QueryTriggerInteraction.Ignore))
            return;
        if (hit.collider == null || hit.collider.attachedRigidbody != null) return;
        int layer = hit.collider.gameObject.layer;
        if (((1 << layer) & 0x8001) == 0) return;
        if (hit.distance < 0.02f) return;
        if ((hit.point - cam.transform.position).sqrMagnitude > RFOptBullets.MaxRange * RFOptBullets.MaxRange) return;
        RFOptBullets.SpawnImpact(hit.point, hit.normal);
    }
}

internal static class RFOptBulletAssets
{
    private static bool built;
    public static Material TrailMaterial;
    public static Material SparkMaterial;
    public static Material SmokeMaterial;
    public static Material GlowMaterial;
    public static Mesh QuadMesh;

    public static void Ensure()
    {
        if (built) return;
        built = true;
        RFOptAoBundle.EnsureLoaded();
        Shader trailShader = RFOptAoBundle.TrailShader;
        if (trailShader == null) trailShader = Shader.Find("Legacy Shaders/Particles/Additive");
        if (trailShader == null) trailShader = Shader.Find("Sprites/Default");
        Shader smokeShader = RFOptAoBundle.SmokeShader;
        if (smokeShader == null) smokeShader = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
        if (smokeShader == null) smokeShader = Shader.Find("Sprites/Default");

        Texture2D trailTex = MakeTrailTexture();
        Texture2D sparkTex = MakeSparkTexture();
        Texture2D smokeTex = LoadSmokeSheet();

        if (trailShader != null)
        {
            TrailMaterial = new Material(trailShader);
            TrailMaterial.hideFlags = HideFlags.HideAndDontSave;
            TrailMaterial.mainTexture = trailTex;
            TrailMaterial.SetFloat("_Intensity", 1.15f);

            GlowMaterial = new Material(trailShader);
            GlowMaterial.hideFlags = HideFlags.HideAndDontSave;
            GlowMaterial.mainTexture = sparkTex;
            GlowMaterial.SetFloat("_Intensity", 1.1f);
            QuadMesh = MakeQuadMesh();
        }
        if (trailShader != null)
        {
            SparkMaterial = new Material(trailShader);
            SparkMaterial.hideFlags = HideFlags.HideAndDontSave;
            SparkMaterial.mainTexture = sparkTex;
            SparkMaterial.SetFloat("_Intensity", 1.3f);
        }
        if (smokeShader != null)
        {
            SmokeMaterial = new Material(smokeShader);
            SmokeMaterial.hideFlags = HideFlags.HideAndDontSave;
            SmokeMaterial.mainTexture = smokeTex;
            SmokeMaterial.SetFloat("_Intensity", 1.1f);
        }
        Debug.Log("[RFOpt] bullet fx shaders trail=" + (trailShader != null ? trailShader.name : "none")
            + " smoke=" + (smokeShader != null ? smokeShader.name : "none")
            + " sheet=" + (smokeTex != null ? smokeTex.width + "x" + smokeTex.height : "none"));
    }

    private static Texture2D MakeTrailTexture()
    {
        const int w = 16;
        const int h = 32;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            float ny = (y + 0.5f) / h;
            float a = Mathf.Pow(Mathf.Sin(ny * Mathf.PI), 1.2f);
            for (int x = 0; x < w; x++) px[y * w + x] = new Color(1f, 1f, 1f, a);
        }
        tex.SetPixels(px);
        tex.Apply();
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    private static Mesh MakeQuadMesh()
    {
        var mesh = new Mesh();
        mesh.hideFlags = HideFlags.HideAndDontSave;
        mesh.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3(0.5f, -0.5f, 0f),
            new Vector3(0.5f, 0.5f, 0f),
            new Vector3(-0.5f, 0.5f, 0f)
        };
        mesh.uv = new[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(1f, 1f),
            new Vector2(0f, 1f)
        };
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Texture2D MakeSparkTexture()
    {
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        var px = new Color[n * n];
        float half = (n - 1) * 0.5f;
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Pow(Mathf.Clamp01(1f - r), 2.2f);
                px[y * n + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    private static Texture2D LoadSmokeSheet()
    {
        try
        {
            var asm = typeof(RFOptBulletAssets).Assembly;
            using (Stream s = asm.GetManifestResourceStream("RFOpt.Assets.smoke_sheet_oga.png"))
            {
                if (s == null) return null;
                var data = new byte[s.Length];
                int read = 0;
                while (read < data.Length)
                {
                    int n = s.Read(data, read, data.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tex, data)) return null;
                var px = tex.GetPixels32();
                for (int i = 0; i < px.Length; i++)
                {
                    float f = px[i].a / 255f;
                    px[i].a = (byte)(Mathf.Clamp01(Mathf.Pow(f, 0.6f) * 1.35f) * 255f);
                }
                tex.SetPixels32(px);
                tex.Apply(false, false);
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                return tex;
            }
        }
        catch
        {
            return null;
        }
    }
}

internal static class RFOptImpactFx
{
    private const int MaxUnits = 48;
    private static readonly List<RFOptImpactUnit> units = new List<RFOptImpactUnit>();
    private static int next;

    public static void Play(Vector3 point, Vector3 normal)
    {
        RFOptBulletAssets.Ensure();
        if (units.Count < MaxUnits) units.Add(RFOptImpactUnit.Create());
        if (units.Count == 0) return;
        RFOptImpactUnit unit = units[next];
        next = (next + 1) % units.Count;
        unit.Play(point, normal);
    }
}

public class RFOptImpactUnit : MonoBehaviour
{
    private ParticleSystem sparks;
    private ParticleSystem smoke;

    public static RFOptImpactUnit Create()
    {
        var go = new GameObject("RFOptImpact");
        UnityEngine.Object.DontDestroyOnLoad(go);
        var unit = go.AddComponent<RFOptImpactUnit>();
        unit.Build(go);
        go.SetActive(false);
        return unit;
    }

    private void Build(GameObject host)
    {
        sparks = CreateSparkSystem(host.transform);
        smoke = CreateSmokeSystem(host.transform);
    }

    public void Play(Vector3 point, Vector3 normal)
    {
        transform.position = point + normal * 0.04f;
        transform.rotation = Quaternion.LookRotation(normal, Vector3.up);
        gameObject.SetActive(true);
        if (sparks != null) { sparks.Clear(true); sparks.Play(true); }
        if (smoke != null) { smoke.Clear(true); smoke.Play(true); }
        CancelInvoke();
        Invoke("Sleep", 2.5f);
        StartCoroutine(DebugState(point));
    }

    private IEnumerator DebugState(Vector3 point)
    {
        yield return new WaitForSecondsRealtime(0.08f);
        try
        {
            var sr = sparks != null ? sparks.GetComponent<ParticleSystemRenderer>() : null;
            var mr = smoke != null ? smoke.GetComponent<ParticleSystemRenderer>() : null;
            Debug.Log("[RFOpt] impact state pos=" + point.ToString("0.0")
                + " sparks=" + (sparks != null && sparks.isPlaying) + "/" + (sparks != null ? sparks.particleCount : -1)
                + " smoke=" + (smoke != null && smoke.isPlaying) + "/" + (smoke != null ? smoke.particleCount : -1)
                + " smat=" + (sr != null && sr.sharedMaterial != null ? sr.sharedMaterial.shader.name : "null")
                + " smatVisible=" + (sr != null && sr.isVisible)
                + " mmat=" + (mr != null && mr.sharedMaterial != null ? mr.sharedMaterial.shader.name : "null")
                + " mmatVisible=" + (mr != null && mr.isVisible));
        }
        catch (Exception e)
        {
            Debug.Log("[RFOpt] impact state error " + e.GetType().Name);
        }
    }

    private void Sleep()
    {
        if (sparks != null) sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (smoke != null) smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        gameObject.SetActive(false);
    }

    private static ParticleSystem CreateSparkSystem(Transform parent)
    {
        var go = new GameObject("Sparks");
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 0.25f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.38f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 6.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.07f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(1f, 0.82f, 0.42f, 1f), new Color(1f, 0.5f, 0.15f, 1f));
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = 1.25f;
        main.maxParticles = 48;
        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)12) });
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 38f;
        shape.radius = 0.02f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = RFOptBulletAssets.SparkMaterial;
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.lengthScale = 1.4f;
        r.velocityScale = 0.12f;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    private static ParticleSystem CreateSmokeSystem(Transform parent)
    {
        var go = new GameObject("Smoke");
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 0.5f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 0.9f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.8f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.72f, 0.71f, 0.68f, 0.55f), new Color(0.58f, 0.58f, 0.56f, 0.38f));
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = -0.02f;
        main.maxParticles = 16;
        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)8) });
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 55f;
        shape.radius = 0.05f;
        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.4f, 1f, 1.3f));
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(fade);
        var ts = ps.textureSheetAnimation;
        ts.enabled = true;
        ts.numTilesX = 5;
        ts.numTilesY = 5;
        ts.animation = ParticleSystemAnimationType.WholeSheet;
        ts.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 0.55f));
        ts.startFrame = new ParticleSystem.MinMaxCurve(0f, 6f);
        ts.cycleCount = 1;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = RFOptBulletAssets.SmokeMaterial;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }
}
