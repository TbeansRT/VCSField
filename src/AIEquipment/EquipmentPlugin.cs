using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace RFOpt.Equipment
{
    [BepInPlugin("rfopt.equipment.render", "RFOpt AI Equipment Rendering", "1.1.2")]
    [BepInDependency("local.rfopt.sr", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("local.rfopt.occluded-lighting", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class EquipmentPlugin : BaseUnityPlugin
    {
        internal sealed class Asset
        {
            internal Mesh original, reduced;
            internal float error;
            internal int references;
        }

        internal static EquipmentPlugin Instance;
        private readonly Dictionary<Mesh, Asset> assets = new Dictionary<Mesh, Asset>();
        private readonly Queue<Asset> queue = new Queue<Asset>();
        internal readonly List<HeldEquipment> active = new List<HeldEquipment>();
        private Task<EquipmentMesh.Result> job;
        private Asset building;
        private GpuMeshJob readback;
        private Harmony patches;
        private readonly UnityEngine.Plane[] planes = new UnityEngine.Plane[6];
        private int renderMask;
        private Func<Camera, Vector2Int> mainOutputSize;
        internal Func<Material, bool> isAdaptedStandard;
        internal Shader stockStandard;

        private static T OptionalMethod<T>(string plugin, string method) where T : class
        {
            PluginInfo info;
            if (!Chainloader.PluginInfos.TryGetValue(plugin, out info) || !info.Instance) return null;
            return Delegate.CreateDelegate(typeof(T), info.Instance.GetType(), method, false, false) as T;
        }

        private void Awake()
        {
            Instance = this;
            mainOutputSize = OptionalMethod<Func<Camera, Vector2Int>>("local.rfopt.sr", "MainOutputSize");
            isAdaptedStandard = OptionalMethod<Func<Material, bool>>("local.rfopt.occluded-lighting", "IsAdaptedStandard");
            stockStandard = Shader.Find("Standard");
            GpuMeshJob.Initialize(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Info.Location),"RFOpt.AIEquipment.Native.dll"));
            Logger.LogInfo(GpuMeshJob.Available ? "AI mesh processing: CPU + D3D11 readback" :
                "AI mesh processing: CPU-readable meshes; other meshes keep original models");
            patches = new Harmony("rfopt.equipment.render");
            patches.PatchAll(typeof(EquipmentPlugin).Assembly);
            Camera.onPreCull += BeforeCamera;
        }

        internal Asset Acquire(Mesh mesh)
        {
            Asset asset;
            if (!assets.TryGetValue(mesh, out asset))
            {
                asset = new Asset { original = mesh };
                assets.Add(mesh, asset);
                queue.Enqueue(asset);
            }
            asset.references++;
            return asset;
        }

        internal void Release(Asset asset)
        {
            if (--asset.references != 0) return;
            assets.Remove(asset.original);
            if (asset.reduced) Destroy(asset.reduced);
        }

        internal void Register(HeldEquipment holder)
        {
            active.Add(holder);
            renderMask |= holder.Mask;
        }

        private void Update()
        {
            if (readback!=null)
            {
                bool success;
                if(!readback.Poll(out success)) return;
                var completed=readback;readback=null;
                if(success && building.references>0 && building.original)
                    job=Task.Run(()=>{var data=completed.Decode();return data==null?null:EquipmentMesh.Reduce(data);});
                else building=null;
                return;
            }
            if (job != null)
            {
                if (!job.IsCompleted) return;
                try
                {
                    var result = job.GetAwaiter().GetResult();
                    if (result != null && building.references > 0 && building.original)
                    {
                        building.reduced = EquipmentMesh.Make(building.original, result);
                        building.error = result.displacement;
                    }
                }
                catch (Exception e) { Logger.LogWarning("AI equipment kept its source mesh: " + e.Message); }
                job = null;
                building = null;
                return;
            }
            while (queue.Count > 0)
            {
                var asset = queue.Dequeue();
                if (asset.references == 0 || !asset.original) continue;
                try
                {
                    if(!asset.original.isReadable)
                    {
                        readback=GpuMeshJob.Start(asset.original);
                        if(readback!=null) building=asset;
                        return;
                    }
                    var input = EquipmentMesh.Read(asset.original);
                    if (input != null)
                    {
                        building = asset;
                        job = Task.Run(() => EquipmentMesh.Reduce(input));
                        return;
                    }
                }
                catch (Exception e) { Logger.LogWarning("AI equipment mesh was unavailable: " + e.Message); }
                return;
            }
        }

        private void BeforeCamera(Camera camera)
        {
            if (active.Count == 0 || (camera.cullingMask & renderMask) == 0) return;
            var fp = LocalPlayer.controller;
            var projection = camera.projectionMatrix;
            float x = Mathf.Abs(projection.m00), y = Mathf.Abs(projection.m11);
            Vector2Int output = Vector2Int.zero;
            if (fp && camera == fp.fpCamera && !camera.orthographic && !camera.stereoEnabled &&
                !fp.inPhotoMode && !GameManager.IsSpectating() &&
                x > 0f && y > 0f && y <= 1f / Mathf.Tan(25f * Mathf.Deg2Rad) &&
                Mathf.Abs(projection.m02) < .05f && Mathf.Abs(projection.m12) < .05f)
            {
                if (!camera.targetTexture) output = new Vector2Int(camera.pixelWidth, camera.pixelHeight);
                else if (mainOutputSize != null) output = mainOutputSize(camera);
            }
            bool normalView = output.x > 0 && output.y > 0;
            Vector3 eye = camera.transform.position, forward = camera.transform.forward;
            float pixels = 0f;
            if (normalView)
            {
                GeometryUtility.CalculateFrustumPlanes(camera, planes);
                // Perspective magnifies depth errors towards the edge of the image.
                pixels = Mathf.Max(x * output.x, y * output.y) * .5f *
                    Mathf.Sqrt(1f + 1f/(x*x) + 1f/(y*y));
            }
            for (int i=0; i<active.Count; i++)
            {
                var holder=active[i];
                if ((camera.cullingMask & holder.Mask) != 0)
                    holder.Select(normalView, eye, forward, pixels, planes, camera.cullingMask);
            }
        }

        private void OnDestroy()
        {
            Camera.onPreCull -= BeforeCamera;
            if(readback!=null) GpuMeshJob.Cancel();
            if (patches != null) patches.UnpatchSelf();
            foreach (var holder in Resources.FindObjectsOfTypeAll<HeldEquipment>()) holder.Detach();
            if (job != null && job.IsFaulted) { var ignored=job.Exception; }
            Instance = null;
        }
    }

    [HarmonyPatch(typeof(Actor), "Unholster", new Type[] { typeof(Weapon) })]
    internal static class OnEquip
    {
        private static void Postfix(Actor __instance, Weapon weapon)
        {
            if (!EquipmentPlugin.Instance || !__instance.aiControlled || !weapon ||
                !weapon.thirdPersonTransform || weapon.GetComponent<HeldEquipment>()) return;
            HeldEquipment.Attach(weapon);
        }
    }

    internal sealed class HeldEquipment : MonoBehaviour
    {
        private sealed class Part
        {
            internal MeshFilter filter;
            internal MeshRenderer renderer;
            internal EquipmentPlugin.Asset asset;
            internal bool usingLow;
        }
        private static readonly List<Material> materials = new List<Material>(8);
        private List<Part> parts;
        private Weapon weapon;
        private bool registered, anyLow;
        internal int Mask { get; private set; }

        private static bool Opaque(MeshRenderer renderer)
        {
            if (renderer.HasPropertyBlock()) return false;
            renderer.GetSharedMaterials(materials);
            if (materials.Count == 0) return false;
            var plugin = EquipmentPlugin.Instance;
            foreach (var m in materials)
            {
                if (!m || !m.shader || m.renderQueue != 2000 || !m.HasProperty("_Mode") || m.GetFloat("_Mode") != 0f ||
                    m.IsKeywordEnabled("_ALPHATEST_ON") || m.IsKeywordEnabled("_ALPHABLEND_ON") ||
                    m.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON")) return false;
                if (m.shader != plugin.stockStandard &&
                    (plugin.isAdaptedStandard == null || !plugin.isAdaptedStandard(m))) return false;
            }
            return true;
        }

        internal static void Attach(Weapon weapon)
        {
            var prefab=weapon.weaponEntry==null || !weapon.weaponEntry.prefab ? null : weapon.weaponEntry.prefab.GetComponent<Weapon>();
            if (!prefab || !prefab.thirdPersonTransform) return;
            // Runtime-generated meshes can change after a worker takes its snapshot.
            HashSet<Mesh> prefabMeshes=null;
            List<Part> found=null;
            int mask=0;
            foreach (var filter in weapon.thirdPersonTransform.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh=filter.sharedMesh;
                if (!mesh || (!mesh.isReadable && !GpuMeshJob.Available) || mesh.vertexCount < 512 || mesh.vertexCount > 65535) continue;
                var renderer=filter.GetComponent<MeshRenderer>();
                if (!renderer || renderer.isPartOfStaticBatch || filter.GetComponentInParent<LODGroup>() || !Opaque(renderer)) continue;
                if (prefabMeshes==null)
                {
                    prefabMeshes=new HashSet<Mesh>();
                    foreach (var source in prefab.thirdPersonTransform.GetComponentsInChildren<MeshFilter>(true))
                        if (source.sharedMesh) prefabMeshes.Add(source.sharedMesh);
                }
                if (!prefabMeshes.Contains(mesh)) continue;
                if (found==null) found=new List<Part>();
                found.Add(new Part { filter=filter, renderer=renderer, asset=EquipmentPlugin.Instance.Acquire(mesh) });
                mask |= 1 << filter.gameObject.layer;
            }
            if (found==null) return;
            var holder=weapon.gameObject.AddComponent<HeldEquipment>();
            holder.parts=found;
            holder.weapon=weapon;
            holder.Mask=mask;
            holder.OnEnable();
        }

        private void OnEnable()
        {
            if (parts==null || registered || !EquipmentPlugin.Instance) return;
            EquipmentPlugin.Instance.Register(this);
            registered=true;
        }

        private void OnDisable()
        {
            if (registered && EquipmentPlugin.Instance) EquipmentPlugin.Instance.active.Remove(this);
            registered=false;
            Restore();
        }

        private void Restore()
        {
            if (!anyLow || parts==null) return;
            foreach (var p in parts)
            {
                if (p.usingLow && p.filter && p.filter.sharedMesh==p.asset.reduced)
                    p.filter.sharedMesh=p.asset.original;
                p.usingLow=false;
            }
            anyLow=false;
        }

        internal void Select(bool normal, Vector3 eye, Vector3 forward, float pixels, UnityEngine.Plane[] planes, int mask)
        {
            if (!normal || !weapon || !weapon.user || !weapon.user.aiControlled || weapon.user.activeWeapon != weapon ||
                weapon.isHidden || (transform.position-eye).sqrMagnitude<144f)
            {
                Restore();
                return;
            }
            bool low=false;
            foreach (var p in parts)
            {
                if (!p.asset.reduced || !p.filter || !p.renderer) continue;
                var r=p.renderer;
                if ((mask & (1<<r.gameObject.layer))==0) { low |= p.usingLow; continue; }
                bool use=false;
                if (r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy)
                {
                    var bounds=r.bounds;
                    float z=Vector3.Dot(bounds.center-eye,forward)-bounds.extents.magnitude;
                    if (z>=12f && GeometryUtility.TestPlanesAABB(planes,bounds))
                    {
                        var t=p.filter.transform.localToWorldMatrix;
                        float scale=Mathf.Sqrt(t.m00*t.m00+t.m01*t.m01+t.m02*t.m02+
                            t.m10*t.m10+t.m11*t.m11+t.m12*t.m12+t.m20*t.m20+t.m21*t.m21+t.m22*t.m22);
                        use=p.asset.error*scale*pixels <= z * (p.usingLow ? .15f : .12f) && Opaque(r);
                    }
                }
                if (use!=p.usingLow)
                {
                    var expected=p.usingLow?p.asset.reduced:p.asset.original;
                    if (p.filter.sharedMesh==expected) p.filter.sharedMesh=use?p.asset.reduced:p.asset.original;
                    else { p.usingLow=false; continue; }
                    p.usingLow=use;
                }
                low |= p.usingLow;
            }
            anyLow=low;
        }

        internal void Detach()
        {
            OnDisable();
            if (parts!=null && EquipmentPlugin.Instance)
                foreach (var p in parts) EquipmentPlugin.Instance.Release(p.asset);
            parts=null;
        }
        private void OnDestroy(){Detach();}
    }
}
