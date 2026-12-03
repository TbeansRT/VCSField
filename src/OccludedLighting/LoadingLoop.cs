using System;
using System.Collections.Generic;
using UnityEngine.LowLevel;

// Pump the map loader while the native game has set up the level but has no player yet.
// Keep graphics, input, UI presentation and GPU readbacks running throughout preparation.
internal sealed class LoadingLoop {
    readonly Dictionary<Type,PlayerLoopSystem> saved=new Dictionary<Type,PlayerLoopSystem>();
    readonly PlayerLoopSystem.UpdateFunction tick;
    static void Suspend(){}
    internal LoadingLoop(PlayerLoopSystem.UpdateFunction update){tick=update;}
    void Replace(ref PlayerLoopSystem node,bool restore){
        if(restore){
            PlayerLoopSystem original;
            if(saved.TryGetValue(node.type??typeof(void),out original) && (node.updateDelegate==tick || node.updateDelegate==Suspend)){
                node.updateDelegate=original.updateDelegate;node.updateFunction=original.updateFunction;return;
            }
        }else if(node.type!=null){
            string n=node.type.Name;
            if(n=="ScriptRunBehaviourUpdate" || n=="ScriptRunBehaviourLateUpdate" || n=="ScriptRunBehaviourFixedUpdate" ||
                n=="ScriptRunDelayedStartupFrame" || n=="ScriptRunDelayedTasks" || n=="ScriptRunDelayedDynamicFrameRate"){
                if(!saved.ContainsKey(node.type))saved.Add(node.type,node);
                node.updateFunction=IntPtr.Zero;node.updateDelegate=n=="ScriptRunBehaviourLateUpdate"?tick:(PlayerLoopSystem.UpdateFunction)Suspend;return;
            }
        }
        var children=node.subSystemList;if(children!=null)for(int i=0;i<children.Length;i++)Replace(ref children[i],restore);
    }
    internal void Start(){if(saved.Count!=0)return;var tree=PlayerLoop.GetCurrentPlayerLoop();Replace(ref tree,false);PlayerLoop.SetPlayerLoop(tree);}
    internal void Stop(){if(saved.Count==0)return;var tree=PlayerLoop.GetCurrentPlayerLoop();Replace(ref tree,true);PlayerLoop.SetPlayerLoop(tree);saved.Clear();}
}
