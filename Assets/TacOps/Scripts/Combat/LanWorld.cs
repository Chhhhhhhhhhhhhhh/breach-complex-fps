using System.Collections.Generic;
using TacOps.Combat;
using TacOps.Destruction;
using UnityEngine;

namespace TacOps
{
    internal sealed partial class LanRoom
    {
        // Index authored props once, before any are moved or broken. Dynamic debris stays cosmetic.
        readonly List<Component> props=new List<Component>();
        readonly Dictionary<Component,int> propIds=new Dictionary<Component,int>();
        void IndexScene()
        {
            Add<TacOpsDestructibleDoor>();
            Add<TacOpsBreakableGlass>();
            Add<TacOpsBreakableCrate>();
            Add<TacOpsExplosiveBarrel>();
            Add<TacOpsPropaneTank>();
            Add<TacOpsFireExtinguisher>();

            void Add<T>() where T:Component
            {
                var items=new List<T>(FindObjectsByType<T>(FindObjectsInactive.Include));
                items.RemoveAll(item=>item.gameObject.scene!=motor.gameObject.scene);
                items.Sort((a,b)=>ComparePaths(a.transform,b.transform));
                foreach(var item in items){propIds[item]=props.Count;props.Add(item);}
            }
        }
        static int ComparePaths(Transform a,Transform b)
        {
            if(a==b)return 0;
            if(!a)return -1;
            if(!b)return 1;
            int c=ComparePaths(a.parent,b.parent);
            return c==0?a.GetSiblingIndex().CompareTo(b.GetSiblingIndex()):c;
        }
        internal void Prop(Component obj,Vector3 direction,float impulse=1)
        {
            if(!Host || !propIds.TryGetValue(obj,out int id))return;
            Broadcast(new Packet{kind=Kind.Prop,a=id,point=obj.transform.position,dir=direction,value=impulse});
        }
        internal void SlideGlass(TacOpsBreakableGlass glass,Vector3 dir)
        {
            if(!propIds.TryGetValue(glass,out int id))return;
            Send(0,new Packet{kind=Kind.Glass,a=id,dir=dir});
        }
        void ValidateGlass(int id,Packet p)
        {
            if(p.a<0 || p.a>=props.Count || !Finite(p.dir) || units[id].frame.hp<=0)return;
            if(props[p.a] is TacOpsBreakableGlass glass && glass && glass.IsAlive &&
               (glass.transform.position-units[id].frame.pos).sqrMagnitude<16)
                glass.Shatter(p.dir.normalized,units[id].frame.pos+Vector3.up,10.5f);
        }
        void BreakProp(Packet p)
        {
            if(p.a<0 || p.a>=props.Count || !props[p.a])return;
            var obj=props[p.a];
            obj.transform.position=p.point;
            switch(obj)
            {
                case TacOpsDestructibleDoor door: door.BreachSplinter(p.dir,p.point,p.value,null,false);break;
                case TacOpsBreakableGlass glass: glass.Shatter(p.dir,p.point,p.value);break;
                case TacOpsBreakableCrate crate: crate.Shatter(p.dir,p.point,p.value);break;
                case TacOpsExplosiveBarrel barrel: barrel.DetonateNow(null,false);break;
                case TacOpsPropaneTank tank: tank.DetonateNow(null,false);break;
                case TacOpsFireExtinguisher ext: ext.TriggerPressurizedRelease(p.dir);break;
            }
        }
    }
}
