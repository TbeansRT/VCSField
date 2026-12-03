using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

internal enum FixtureFace { None, Masked, Dedicated, VehiclePair, Emissive }

internal sealed class FixtureFilter {
    [Flags] enum Use { None=0, Fixture=1, Lens=2, Vehicle=4, Display=8, Interior=16 }
    static readonly Regex words=new Regex(@"[a-z]+");
    static readonly Regex caseBreak=new Regex(@"(?<=[a-z])(?=[A-Z])");
    readonly Dictionary<string,Use> meanings=new Dictionary<string,Use>(StringComparer.Ordinal);
    readonly Dictionary<int,FixtureFace> faceRules=new Dictionary<int,FixtureFace>();
    readonly HashSet<Transform> authored=new HashSet<Transform>();
    readonly Dictionary<Transform,Transform> owners=new Dictionary<Transform,Transform>();

    readonly bool strict;
    internal FixtureFilter(List<Light> locals,bool strict=true){
        this.strict=strict;
        foreach(var lamp in locals){
            var t=lamp.transform;authored.Add(t);authored.Add(ModelOf(t));
            if(t.GetComponent<Renderer>() || t.GetComponent<LODGroup>())continue;
            // A Unity Light child often has the generic name "Light". Match its nearest
            // fixture assembly, never a map-wide parent containing unrelated objects.
            for(var p=t.parent;p!=null && p.parent!=null;p=p.parent){
                if(IsFixture(p.name)){authored.Add(p);break;}
                if(p.GetComponent<Renderer>()){authored.Add(p);break;}
                if(p.GetComponent<LODGroup>()){authored.Add(p);break;}
            }
        }
    }
    Use Meaning(string name){
        Use result;if(meanings.TryGetValue(name,out result))return result;
        string lower=caseBreak.Replace(name," ").ToLowerInvariant();
        foreach(Match word in words.Matches(lower))switch(word.Value){
            case "light":case "lamp":case "lantern":case "luminaire":case "spotlight":case "downlight":
            case "floodlight":case "streetlight":case "streetlamp":case "chandelier":case "sconce":case "lamppost":
            case "headlamp":case "flashlight":case "searchlight":case "fluorescent":case "siren":result|=Use.Fixture;break;
            case "bulb":case "headlight":case "headlampglass":case "taillight":case "lightbulb":case "lightbar":
            case "lighttube":case "filament":result|=Use.Fixture|Use.Lens;break;
            case "lens":case "diffuser":case "tube":result|=Use.Lens;break;
            case "train":case "tram":case "locomotive":case "truck":case "bus":case "car":case "vehicle":result|=Use.Vehicle;break;
            case "mid":case "middle":case "interior":case "saloon":case "seat":case "wheel":case "door":result|=Use.Interior;break;
            case "display":case "screen":case "monitor":case "indicator":case "billboard":case "sign":case "sticker":
            case "poster":case "decal":case "lightmap":case "probe":case "reflection":result|=Use.Display;break;
        }
        if(lower.Contains("灯泡") || lower.Contains("灯管") || lower.Contains("车灯") || lower.Contains("電球"))result|=Use.Fixture|Use.Lens;
        if(lower.Contains("照明") || lower.Contains("路灯") || lower.Contains("顶灯") || lower.Contains("ランプ") || lower.Contains("ライト"))result|=Use.Fixture;
        meanings.Add(name,result);return result;
    }
    bool IsFixture(string name){return (Meaning(name)&(Use.Fixture|Use.Display))==Use.Fixture;}
    internal Transform ModelOf(Transform part){
        Transform owner;
        if(owners.TryGetValue(part,out owner))return owner;
        var lod=part.GetComponentInParent<LODGroup>(true);
        owner=lod?lod.transform:part;
        for(var p=part;!lod && p;p=p.parent){
            if(p.GetComponent<Rigidbody>() || p.GetComponent<Destructible>() || p.name.EndsWith("(Clone)",StringComparison.Ordinal)){
                owner=p;break;
            }
            if(owner==part && p!=part && (IsFixture(p.name) || (Meaning(p.name)&Use.Vehicle)!=0 || p.GetComponent<MeshFilter>()))owner=p;
        }
        owners.Add(part,owner);return owner;
    }
    internal bool HasAuthor(Transform owner){return authored.Contains(owner);}
    internal FixtureFace Identify(Renderer r,Mesh mesh,Material material,bool nativeFace=false){
        if(!strict){
            if(!material.HasProperty("_EmissionColor") || (!material.IsKeywordEnabled("_EMISSION") &&
                !(material.HasProperty("_EmissionMap") && material.GetTexture("_EmissionMap"))))return FixtureFace.None;
            if(!nativeFace && (HasAuthor(r.transform) || HasAuthor(ModelOf(r.transform))))return FixtureFace.None;
            return FixtureFace.Emissive;
        }
        var t=r.transform;var group=r.GetComponentInParent<LODGroup>();
        Use part=Meaning(r.name);
        if(!r.isPartOfStaticBatch)part|=Meaning(mesh.name);
        bool fixture=(part&Use.Fixture)!=0;
        if(!nativeFace && authored.Contains(t))return FixtureFace.None;
        for(var p=t.parent;p!=null;p=p.parent){
            if(!nativeFace && authored.Contains(p))return FixtureFace.None;
            if((p.parent || (group && p==group.transform)) && IsFixture(p.name)){fixture=true;break;}
            if((group && p==group.transform) || p.GetComponent<Renderer>())break;
        }
        var materialRole=Meaning(material.name);
        int key=((int)part<<8)|((int)materialRole<<1)|(fixture?1:0);
        FixtureFace face;if(!faceRules.TryGetValue(key,out face)){
            face=Classify(fixture,part,materialRole);faceRules.Add(key,face);
        }
        if(nativeFace)return face==FixtureFace.VehiclePair?FixtureFace.None:face;
        return face!=FixtureFace.None && HasAuthor(ModelOf(t))?FixtureFace.None:face;
    }
    static FixtureFace Classify(bool fixture,Use part,Use materialRole){
        if((part&Use.Display)!=0)return FixtureFace.None;
        if((materialRole&Use.Display)!=0 && (part&Use.Lens)==0)return FixtureFace.None;
        if((part&Use.Lens)!=0 && (materialRole&Use.Fixture)!=0)fixture=true;
        if(fixture && ((part|materialRole)&Use.Lens)!=0)return FixtureFace.Dedicated;
        if(fixture)return FixtureFace.Masked;
        return (part&(Use.Vehicle|Use.Interior))==Use.Vehicle?FixtureFace.VehiclePair:FixtureFace.None;
    }
    internal static bool Allows(FixtureFace face,Texture mask){
        if(face==FixtureFace.Dedicated || face==FixtureFace.Emissive)return true;
        return face!=FixtureFace.None && mask && mask!=Texture2D.whiteTexture && mask!=Texture2D.blackTexture &&
               mask.width>1 && mask.height>1;
    }
    internal void SelectLods(List<MapLightScene.Slot> candidates){
        var secondaryLevels=new Dictionary<LODGroup,HashSet<Renderer>>();
        foreach(var s in candidates){
            var group=s.renderer.GetComponentInParent<LODGroup>();
            if(!group)continue;
            HashSet<Renderer> secondary;
            if(!secondaryLevels.TryGetValue(group,out secondary)){
                secondary=new HashSet<Renderer>();var primary=new HashSet<Renderer>();
                // Each Unity LOD replaces the entire representation. Keep the highest
                // populated level, including its separate bulbs and any author-owned lights.
                foreach(var level in group.GetLODs()){
                    var dest=primary.Count==0?primary:secondary;
                    foreach(var r in level.renderers)if(r)dest.Add(r);
                }
                secondary.ExceptWith(primary);secondaryLevels.Add(group,secondary);
            }
            if(secondary.Contains(s.renderer))s.face=FixtureFace.None;
        }
    }
}

// An emission atlas on a complete vehicle can include displays, trim and windows.
// Accept only two compact, separated luminous regions on the same end face.
internal static class VehicleLenses {
    sealed class Island {
        internal readonly List<int> patches=new List<int>();
        internal Bounds bounds;
        internal Vector3 normal;
        internal float area;
    }
    static float Extent(Bounds b,Vector3 axis){var e=b.extents;return Mathf.Abs(axis.x)*e.x+Mathf.Abs(axis.y)*e.y+Mathf.Abs(axis.z)*e.z;}
    internal static void Append(MapLightScene.Slot s,List<MapLamp> patches,List<MapLamp> output){
        var side=Vector3.ProjectOnPlane(s.renderer.transform.right,Vector3.up);
        if(side.sqrMagnitude<.5f)return;
        side.Normalize();var front=Vector3.Cross(side,Vector3.up);
        float width=Extent(s.bounds,side),depth=Extent(s.bounds,front);
        if(width<.12f || depth<.08f)return;
        float radius=Mathf.Clamp(width*.22f,.10f,.52f);
        var islands=new List<Island>();
        for(int iPatch=0;iPatch<patches.Count;iPatch++){
            var lamp=patches[iPatch];
            var pos=s.toWorld.MultiplyPoint3x4(lamp.position)-s.bounds.center;
            var q=new Vector3(Vector3.Dot(pos,side),pos.y,Vector3.Dot(pos,front));
            if(Mathf.Abs(q.x)<width*.27f || Mathf.Abs(q.z)<depth*.19f || lamp.area>4*radius*radius)continue;
            var n=s.normalToWorld.MultiplyVector(lamp.normal).normalized;
            var normal=new Vector3(Vector3.Dot(n,side),n.y,Vector3.Dot(n,front));
            Island hit=null;
            for(int i=islands.Count-1;i>=0;i--){
                var test=islands[i];if(test.bounds.SqrDistance(q)>radius*radius)continue;
                if(hit==null)hit=test;
                else{hit.bounds.Encapsulate(test.bounds);hit.patches.AddRange(test.patches);hit.normal+=test.normal;hit.area+=test.area;islands.RemoveAt(i);}
            }
            if(hit==null){hit=new Island{bounds=new Bounds(q,Vector3.zero)};islands.Add(hit);}
            hit.bounds.Encapsulate(q);hit.normal+=normal*lamp.area;hit.area+=lamp.area;
            hit.patches.Add(iPatch);
        }
        var keep=new HashSet<int>();
        foreach(var a in islands){
            var p=a.bounds.center;if(a.bounds.size.magnitude>radius*2.8f || a.normal.z*Mathf.Sign(p.z)<.34f*a.area)continue;
            foreach(var b in islands){
                var q=b.bounds.center;
                if(p.x*q.x>=0 || p.z*q.z<=0 || b.bounds.size.magnitude>radius*2.8f ||
                   b.normal.z*Mathf.Sign(q.z)<.34f*b.area || Mathf.Min(a.area,b.area)<.22f*Mathf.Max(a.area,b.area))continue;
                if(Mathf.Abs(p.x+q.x)>radius*1.35f || Mathf.Abs(p.y-q.y)>radius || Mathf.Abs(p.z-q.z)>radius)continue;
                foreach(int index in a.patches)keep.Add(index);break;
            }
        }
        for(int i=0;i<patches.Count;i++)if(keep.Contains(i))output.Add(patches[i]);
    }
}
