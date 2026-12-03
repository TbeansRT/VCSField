using System;
using System.Collections.Generic;
using UnityEngine;

// Celestial lights illuminate a view only if the eye or visible scene geometry has a path to daylight.
// Local lights, material emission and transparent effects continue through the native forward passes.
internal sealed class OccludedDaylight : IDisposable
{
    readonly Bounds world;
    internal float MapReach(Vector3 p){return (world.center-p).magnitude+world.extents.magnitude+1;}
    readonly Light sun;
    sealed class View { public Vector3 eye,look; public float fov,aspect; public int frame=-1; public bool day; }
    struct Scope { public Camera camera; public GameManager game; public bool enabled; public float strength; public Color color; }
    readonly Dictionary<Camera,View> views=new Dictionary<Camera,View>();
    readonly List<Scope> scopes=new List<Scope>();
    bool active;
    public OccludedDaylight(Light main,Bounds geometry){sun=main;world=geometry;Camera.onPreCull+=Before;Camera.onPostRender+=After;}
    internal Vector3 End(Vector3 p,Vector3 d){
        var ext=world.extents;
        float reach=Vector3.Dot(world.center-p,d)+Mathf.Abs(d.x)*ext.x+Mathf.Abs(d.y)*ext.y+Mathf.Abs(d.z)*ext.z+1;
        return p+d*Mathf.Max(1,reach);
    }
    public bool Open(Vector3 p,Vector3 d){
        var end=End(p,d);
        return !Physics.Linecast(p,end,1,QueryTriggerInteraction.Ignore) && !Physics.Linecast(end,p,1,QueryTriggerInteraction.Ignore);
    }
    public void Activate(bool on){if(active!=on)views.Clear();active=on;}
    static readonly Vector2[] viewport=ViewportSamples();
    static Vector2[] ViewportSamples(){
        var points=new List<Vector2>();
        foreach(float y in new[]{.05f,.27f,.50f,.74f,.94f})
            foreach(float x in new[]{.035f,.19f,.35f,.5f,.65f,.81f,.965f})points.Add(new Vector2(x,y));
        return points.ToArray();
    }
    bool DayVisible(Camera cam){
        Vector3 eye=cam.transform.position,look=cam.transform.forward;
        View v;
        if(!views.TryGetValue(cam,out v)){v=new View();views.Add(cam,v);}
        if(v.frame==Time.frameCount && eye==v.eye && look==v.look && cam.fieldOfView==v.fov && cam.aspect==v.aspect)return v.day;
        v.frame=Time.frameCount;v.eye=eye;v.look=look;v.fov=cam.fieldOfView;v.aspect=cam.aspect;
        var toSun=-sun.transform.forward;
        if(Open(eye,toSun) || Open(eye,Vector3.up))return v.day=true;
        foreach(var uv in viewport){
            var ray=cam.ViewportPointToRay(uv);
            RaycastHit hit;
            if(!Physics.Raycast(ray,out hit,cam.farClipPlane,1,QueryTriggerInteraction.Ignore)){
                if(Open(ray.origin,ray.direction))return v.day=true;
                continue;
            }
            var point=hit.point+hit.normal*.11f;
            if(Open(point,toSun) || Open(point,Vector3.up))return v.day=true;
        }
        return v.day=false;
    }
    public bool HasDay(Camera c){return DayVisible(c);}
    void Before(Camera c){
        if(!active || !sun || !GameManager.instance || c.cameraType!=CameraType.Game || c.cullingMask==0)return;
        var gm=GameManager.instance;
        bool requested=scopes.Count>0?scopes[0].enabled:sun.enabled;
        bool day=requested && DayVisible(c);
        if(sun.enabled==day)return;
        scopes.Add(new Scope{camera=c,game=gm,enabled=sun.enabled,color=gm.sceneSunlightColorMultIntensity,strength=gm.sceneSunlightDefaultIntensity});
        sun.enabled=day;
        gm.sceneSunlightDefaultIntensity=day?sun.intensity:0;
        gm.sceneSunlightColorMultIntensity=day?sun.color*sun.intensity:Color.black;
    }
    void After(Camera c){
        int i=scopes.Count-1;
        if(i<0 || scopes[i].camera!=c)return;
        var saved=scopes[i];scopes.RemoveAt(i);if(sun)sun.enabled=saved.enabled;
        var gm=saved.game;if(!gm)return;
        gm.sceneSunlightDefaultIntensity=saved.strength;gm.sceneSunlightColorMultIntensity=saved.color;
    }
    public void Dispose(){Camera.onPreCull-=Before;Camera.onPostRender-=After;while(scopes.Count>0)After(scopes[scopes.Count-1].camera);views.Clear();}
}
