using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class RFOptFxTest
{
    private static bool init;
    private static bool enabled;
    private static bool done;
    private static bool deployRequested;
    private static bool stillMode;
    private static bool stillStarted;
    private static bool stillShot;
    private static float stillTime;
    private static int stage;
    private static float stageTime;
    private static float nextShot;
    private static int shotIndex;
    private static Vehicle heli;
    private static float baseYaw;

    public static void Tick()
    {
        if (done) return;
        if (!init)
        {
            init = true;
            stillMode = Environment.GetEnvironmentVariable("RFOPT_STILL") == "1";
            enabled = Environment.GetEnvironmentVariable("RFOPT_FXTEST") == "1" || stillMode;
        }
        if (!enabled) return;
        try
        {
            string scene = SceneManager.GetActiveScene().name;
            if (!scene.StartsWith("Island", StringComparison.OrdinalIgnoreCase)) return;
            if (!deployRequested && LoadoutUi.instance != null && LoadoutUi.IsOpen())
            {
                deployRequested = true;
                LoadoutUi.Hide();
                Debug.Log("[RFOpt] fxtest auto deploy");
                return;
            }
            var fp = LocalPlayer.controller;
            if (fp == null || fp.actor == null || fp.fpCamera == null || !fp.fpCamera.enabled) return;
            fp.unlockCursorRavenscriptOverride = true;
            if (!fp.actor.dead) fp.actor.isInvulnerable = true;
            if (stillMode)
            {
                if (!stillStarted)
                {
                    stillStarted = true;
                    stillTime = Time.unscaledTime + 3f;
                    fp.fpParent.fpCameraRoot.localEulerAngles = new Vector3(-6f, fp.fpParent.fpCameraRoot.localEulerAngles.y, 0f);
                    Debug.Log("[RFOpt] fxtest still start");
                    return;
                }
                if (!stillShot && Time.unscaledTime >= stillTime)
                {
                    stillShot = true;
                    RFOptGraphics.Screenshot("mbstill");
                    Debug.Log("[RFOpt] fxtest still done");
                }
                return;
            }

            if (stage == 0)
            {
                LoadoutUi.Hide();
                stageTime = Time.unscaledTime;
                stage = 1;
                Debug.Log("[RFOpt] fxtest deploy requested");
                return;
            }
            if (stage == 1)
            {
                if (Time.unscaledTime - stageTime < 2.5f) return;
                Spawn(fp);
                if (heli == null) { done = true; return; }
                baseYaw = fp.fpParent.fpCameraRoot.localEulerAngles.y;
                nextShot = Time.unscaledTime + 2.2f;
                stage = 2;
                return;
            }
            if (stage == 2)
            {
                fp.fpParent.fpCameraRoot.localEulerAngles = new Vector3(-14f, baseYaw, 0f);
                if (Time.unscaledTime >= nextShot)
                {
                    RFOptGraphics.Screenshot("fx_on_" + shotIndex.ToString("00"));
                    nextShot = Time.unscaledTime + 0.4f;
                    if (++shotIndex >= 3)
                    {
                        shotIndex = 0;
                        RFOptGraphicsConfig.WeaponDepth = false;
                        Debug.Log("[RFOpt] fxtest weapon depth off");
                        stage = 3;
                        nextShot = Time.unscaledTime + 1.2f;
                    }
                }
                return;
            }
            if (stage == 3)
            {
                fp.fpParent.fpCameraRoot.localEulerAngles = new Vector3(-14f, baseYaw, 0f);
                if (Time.unscaledTime >= nextShot)
                {
                    RFOptGraphics.Screenshot("fx_off_" + shotIndex.ToString("00"));
                    nextShot = Time.unscaledTime + 0.4f;
                    if (++shotIndex >= 3)
                    {
                        shotIndex = 0;
                        RFOptGraphicsConfig.WeaponDepth = true;
                        Debug.Log("[RFOpt] fxtest weapon depth on");
                        stage = 4;
                        nextShot = Time.unscaledTime + 1.2f;
                    }
                }
                return;
            }
            if (stage == 4)
            {
                fp.fpParent.fpCameraRoot.localEulerAngles = new Vector3(-14f, baseYaw, 0f);
                if (Time.unscaledTime >= nextShot)
                {
                    RFOptGraphics.Screenshot("fx_on2_" + shotIndex.ToString("00"));
                    nextShot = Time.unscaledTime + 0.4f;
                    if (++shotIndex >= 3)
                    {
                        shotIndex = 0;
                        stage = 5;
                        stageTime = Time.unscaledTime;
                        nextShot = Time.unscaledTime + 0.3f;
                    }
                }
                return;
            }
            if (stage == 5)
            {
                float t = Time.unscaledTime - stageTime;
                fp.fpParent.fpCameraRoot.localEulerAngles = new Vector3(-14f, baseYaw + 11f * Mathf.Sin(t * 1.6f), 0f);
                if (Time.unscaledTime >= nextShot)
                {
                    RFOptGraphics.Screenshot("fx_move_" + shotIndex.ToString("00"));
                    nextShot = Time.unscaledTime + 0.32f;
                    if (++shotIndex >= 8)
                    {
                        shotIndex = 0;
                        stage = 6;
                        stageTime = Time.unscaledTime;
                        nextShot = Time.unscaledTime + 0.6f;
                    }
                }
                return;
            }
            if (stage == 6)
            {
                fp.fpParent.fpCameraRoot.localEulerAngles = new Vector3(55f, baseYaw, 0f);
                if (Time.unscaledTime >= nextShot)
                {
                    var w = fp.actor.activeWeapon;
                    if (w != null) w.Fire(fp.fpCamera.transform.forward, false, true);
                    nextShot = Time.unscaledTime + 0.18f;
                    if (shotIndex++ >= 8)
                    {
                        shotIndex = 0;
                        stage = 7;
                        stageTime = Time.unscaledTime;
                        nextShot = Time.unscaledTime + 0.9f;
                    }
                }
                return;
            }
            if (stage == 7)
            {
                if (Time.unscaledTime >= nextShot)
                {
                    RFOptGraphics.Screenshot("fx_decal_" + shotIndex.ToString("00"));
                    nextShot = Time.unscaledTime + 0.3f;
                    if (++shotIndex >= 4)
                    {
                        done = true;
                        Debug.Log("[RFOpt] fxtest done");
                    }
                }
            }
        }
        catch (Exception e)
        {
            done = true;
            try { Debug.LogException(e); } catch { }
        }
    }

    private static void Spawn(FpsActorController fp)
    {
        try
        {
            var cam = fp.fpCamera.transform;
            Vector3 forward = cam.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            else forward.Normalize();
            Vector3 basePos = cam.position + forward * 35f;
            float groundY = cam.position.y;
            RaycastHit hit;
            if (Physics.Raycast(new Vector3(basePos.x, cam.position.y + 80f, basePos.z), Vector3.down, out hit, 200f))
            {
                groundY = hit.point.y;
            }
            Vector3 pos = new Vector3(basePos.x, groundY + 16f, basePos.z);
            Quaternion rot = Quaternion.Euler(0f, cam.eulerAngles.y + 90f, 0f);
            heli = VehicleSpawner.SpawnVehicleAt(pos, rot, fp.actor.team,
                VehicleSpawner.VehicleSpawnType.AttackHelicopter,
                RarityTier.Common, RarityTierFallback.LowerThenHigher, true);
            if (heli == null)
            {
                heli = VehicleSpawner.SpawnVehicleAt(pos, rot, fp.actor.team,
                    VehicleSpawner.VehicleSpawnType.TransportHelicopter,
                    RarityTier.Common, RarityTierFallback.LowerThenHigher, true);
            }
            if (heli == null)
            {
                Debug.Log("[RFOpt] fxtest spawn failed");
                return;
            }
            var rb = heli.rigidbody;
            if (rb != null)
            {
                rb.isKinematic = true;
                rb.detectCollisions = false;
            }
            heli.engine.enabled = true;
            heli.engine.power = 1f;
            heli.health = heli.maxHealth * 0.4f;
            if (heli.smokeParticles != null) heli.smokeParticles.Play();
            Debug.Log("[RFOpt] fxtest heli=" + heli.name
                + " pos=" + heli.transform.position.ToString("0.0")
                + " rotors=" + heli.GetComponentsInChildren<Rotor>().Length
                + " smoke=" + (heli.smokeParticles != null)
                + " hp=" + heli.health.ToString("0") + "/" + heli.maxHealth.ToString("0"));
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }
    }
}
