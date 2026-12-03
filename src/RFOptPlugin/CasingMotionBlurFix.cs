using System.Collections.Generic;
using UnityEngine;

// PPv2 has no per-particle motion vectors. Casing particles therefore inherit
// camera/object velocity and smear against their flight direction. Keep casing
// particles out of the motion-vector path while leaving all other renderers alone.
public sealed class RFOptCasingMotionBlurFix : MonoBehaviour
{
    private static readonly Dictionary<ParticleSystemRenderer, MotionVectorGenerationMode> states =
        new Dictionary<ParticleSystemRenderer, MotionVectorGenerationMode>(32);
    private static readonly HashSet<ParticleSystemRenderer> seen = new HashSet<ParticleSystemRenderer>();
    private static readonly List<ParticleSystemRenderer> remove = new List<ParticleSystemRenderer>(8);

    private float nextScan;
    private bool wasActive;
    private static int lastCount = -1;

    private void Update()
    {
        bool active = RFOptGraphicsConfig.MotionBlurAmount > 0;
        if (!active)
        {
            if (wasActive) RestoreAll();
            wasActive = false;
            return;
        }

        wasActive = true;
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + 1f;
        Scan();
    }

    private void Scan()
    {
        try
        {
            seen.Clear();
            Weapon[] weapons = Object.FindObjectsOfType<Weapon>(true);
            for (int i = 0; i < weapons.Length; i++)
            {
                Weapon weapon = weapons[i];
                if (weapon == null || weapon.configuration == null) continue;
                ParticleSystem[] particles = weapon.configuration.casingParticles;
                if (particles == null) continue;
                for (int p = 0; p < particles.Length; p++)
                {
                    ParticleSystem system = particles[p];
                    if (system == null) continue;
                    ParticleSystemRenderer renderer = system.GetComponent<ParticleSystemRenderer>();
                    if (renderer == null) continue;
                    seen.Add(renderer);
                    if (!states.ContainsKey(renderer))
                    {
                        states[renderer] = renderer.motionVectorGenerationMode;
                    }
                    renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                }
            }

            remove.Clear();
            foreach (KeyValuePair<ParticleSystemRenderer, MotionVectorGenerationMode> state in states)
            {
                if (state.Key == null || !seen.Contains(state.Key)) remove.Add(state.Key);
            }
            for (int i = 0; i < remove.Count; i++)
            {
                ParticleSystemRenderer renderer = remove[i];
                if (renderer != null)
                {
                    renderer.motionVectorGenerationMode = states[renderer];
                }
                states.Remove(renderer);
            }

            if (states.Count != lastCount)
            {
                lastCount = states.Count;
                Debug.Log("[RFOpt] casing motion blur excluded renderers=" + states.Count);
            }
        }
        catch
        {
        }
    }

    private void RestoreAll()
    {
        foreach (KeyValuePair<ParticleSystemRenderer, MotionVectorGenerationMode> state in states)
        {
            if (state.Key != null)
            {
                state.Key.motionVectorGenerationMode = state.Value;
            }
        }
        states.Clear();
        seen.Clear();
        lastCount = -1;
    }

    private void OnDestroy()
    {
        RestoreAll();
    }
}
