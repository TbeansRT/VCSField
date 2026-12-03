using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;

internal struct MapLamp {
    // Legacy files can also contain world-space floor returns with binding -1.
    internal int binding;
    internal Vector3 position,normal;
    internal Color flux;
    internal float area;
}
internal struct MapWindow {
    internal Vector3 anchor,position,outward;
    internal float score;
}

internal static class MapLightCache {
    internal const int Version=2;
    const int Magic=0x52464D4C,RecordBytes=44,WindowBytes=40,HeaderBytes=80;
    internal static string Hex(byte[] hash){return BitConverter.ToString(hash).Replace("-","").ToLowerInvariant();}
    static bool Equal(byte[] a,byte[] b){
        if(a.Length!=b.Length)return false;
        for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;
        return true;
    }
    internal static void Vector(BinaryWriter w,Vector3 v){w.Write(v.x);w.Write(v.y);w.Write(v.z);}
    static Vector3 Vector(BinaryReader r){return new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());}
    static bool Finite(float x){return !float.IsNaN(x) && !float.IsInfinity(x);}
    static bool Finite(Vector3 v){return Finite(v.x) && Finite(v.y) && Finite(v.z);}
    internal static bool Read(string path,byte[] key,int bindingCount,out List<MapLamp> result,out List<MapWindow> windows){
        return Read(path,key,bindingCount,false,out result,out windows);
    }
    internal static bool ReadWindows(string path,byte[] key,out List<MapWindow> windows){
        List<MapLamp> unused;return Read(path,key,0,true,out unused,out windows);
    }
    static bool Read(string path,byte[] key,int bindingCount,bool windowsOnly,out List<MapLamp> result,out List<MapWindow> windows){
        result=null;windows=null;
        if(!File.Exists(path))return false;
        using(var f=File.OpenRead(path))using(var r=new BinaryReader(f))using(var sha=SHA256.Create()){
            if(f.Length<HeaderBytes || r.ReadInt32()!=Magic || r.ReadInt32()!=Version || !Equal(key,r.ReadBytes(32)))return false;
            int count=r.ReadInt32(),openings=r.ReadInt32();
            if(count<0 || openings<0 || f.Length!=HeaderBytes+(long)count*RecordBytes+(long)openings*WindowBytes)return false;
            var checksum=r.ReadBytes(32);long start=f.Position;
            if(!Equal(checksum,sha.ComputeHash(f)))return false;
            f.Position=start+(windowsOnly?(long)count*RecordBytes:0);var data=windowsOnly?null:new List<MapLamp>(count);
            for(int i=0;!windowsOnly && i<count;i++){
                var l=new MapLamp{binding=r.ReadInt32(),position=Vector(r),normal=Vector(r)};
                var rgb=Vector(r);l.flux=new Color(rgb.x,rgb.y,rgb.z,1);l.area=r.ReadSingle();
                if(l.binding < -1 || l.binding>=bindingCount || !Finite(l.position) || !Finite(l.normal) ||
                    !Finite(rgb) || rgb.x<0 || rgb.y<0 || rgb.z<0 || !Finite(l.area) || l.area<=0)return false;
                if(l.binding>=0)data.Add(l);
            }
            var records=new List<MapWindow>(openings);
            for(int i=0;i<openings;i++){
                var aperture=new MapWindow{anchor=Vector(r),position=Vector(r),outward=Vector(r),score=r.ReadSingle()};
                if(!Finite(aperture.anchor) || !Finite(aperture.position) || !Finite(aperture.outward) || !Finite(aperture.score))return false;
                records.Add(aperture);
            }
            result=data;windows=records;return true;
        }
    }
    internal static void Write(string path,byte[] key,List<MapLamp> data,List<MapWindow> windows){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            using(var w=new BinaryWriter(f))using(var sha=SHA256.Create()){
                w.Write(Magic);w.Write(Version);w.Write(key);w.Write(data.Count);w.Write(windows.Count);w.Write(new byte[32]);
                foreach(var l in data){
                    w.Write(l.binding);Vector(w,l.position);Vector(w,l.normal);
                    Vector(w,new Vector3(l.flux.r,l.flux.g,l.flux.b));w.Write(l.area);
                }
                foreach(var a in windows){Vector(w,a.anchor);Vector(w,a.position);Vector(w,a.outward);w.Write(a.score);}
                w.Flush();f.Position=HeaderBytes;var sum=sha.ComputeHash(f);f.Position=HeaderBytes-32;w.Write(sum);w.Flush();f.Flush(true);
            }
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
