using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using TacOps.Contracts;
using TacOps.UI;

namespace TacOps.Combat
{
    // All dimensions are metres from the firing line, +Z downrange, +X to the right.
    public sealed class FiringRange : MonoBehaviour
    {
        Transform line;
        Material steel, rubber, ivory, orange, rail, ink;
        Mesh cube, drum;
        Texture2D paperGrid;
        readonly List<Mesh> fabricated=new();
        Dictionary<Transform,RangeHardware> assembly;
        readonly List<RangePlate> targets = new();
        readonly List<Material> finishes = new();
        readonly Transform[] holes = new Transform[160];
        int cursor, shots, hits;
        float distance;
        bool contact, precision;
        public int Shots => shots;
        public int Hits => hits;
        public float Distance => distance;

        public void Begin()
        {
            if (!line) Build();
            ResetDrill();
            TacOpsEvents.OnWeaponFired -= Fired;
            TacOpsEvents.OnWeaponFired += Fired;
        }

        void OnDestroy()
        {
            TacOpsEvents.OnWeaponFired -= Fired;
            foreach (var m in finishes) if (m) Destroy(m);
            if (paperGrid) Destroy(paperGrid);
            foreach (var mesh in fabricated) if (mesh) Destroy(mesh);
            if (line) Destroy(line.gameObject);
        }

        void ResetDrill()
        {
            contact=precision=false;
            hits=shots=cursor=0;
            distance=0;
            foreach (var hole in holes) if (hole) hole.gameObject.SetActive(false);
            foreach (var target in targets) target.ResetPlate();
            TacOpsHudController.Instance?.PracticeScore(this);
        }

        void Update()
        {
            if (!TacOpsMatchSettings.InRange || TacOpsServices.GameLoop?.CurrentState!=GameState.Playing) return;
            var keyboard=Keyboard.current;
            if (keyboard==null) return;
            var shop=TacOpsArmoryShop.Instance;
            if (keyboard.tabKey.wasPressedThisFrame && shop)
            {
                if (shop.IsShopOpen) shop.CloseShop();
                else shop.OpenShop();
            }
            if (keyboard.backspaceKey.wasPressedThisFrame && (!shop || !shop.IsShopOpen)) ResetDrill();
        }

        // The weapon raises this once, after tracing every pellet. Count trigger
        // rounds, not holes: a shotgun blast can score at most one accuracy hit.
        void Fired(WeaponId id, Vector3 muzzle, Vector3 direction)
        {
            if (!TacOpsMatchSettings.InRange || id is WeaponId.None or WeaponId.Melee or WeaponId.FragM67) return;
            shots++;
            if (contact)
            {
                hits++;
                TacOpsHudController.Instance?.ShowHitmarker(precision,false,false);
                if (TacOpsServices.Audio is TacOps.Audio.TacOpsAudioManager audio)
                    audio.PlayHitFeedbackV10(precision, false, false, -1);
                else
                    TacOpsServices.Audio?.PlayUI(precision ? SoundEventId.HitmarkerHeadshot : SoundEventId.HitmarkerBody,.95f);
            }
            contact=precision=false;
            TacOpsHudController.Instance?.PracticeScore(this);
        }

        internal void Strike(in DamageInfo info,bool center,Transform paper)
        {
            if (!contact) distance=Vector3.Distance(info.SourcePosition,info.Point);
            contact=true;
            precision|=center;
            if (!paper) return;
            // Store the actual point of impact on the board. The pool survives
            // magazine changes and lets the player compare several recoil groups.
            var hole=holes[cursor];
            if (!hole)
            {
                hole=Disc(paper,Vector3.zero,.047f,.003f,orange);
                Box(hole,new Vector3(0,1.25f,0),new Vector3(.51f,.6f,.51f),ink);
                holes[cursor]=hole;
            }
            cursor=(cursor+1)%holes.Length;
            var local=paper.InverseTransformPoint(info.Point);
            local.z=local.z>0 ? .071f : -.071f;
            hole.localPosition=local;
            hole.gameObject.SetActive(true);
        }

        Material Finish(string label,int color,float metal=0,float sheen=.28f,float glow=0)
        {
            var m=new Material(Shader.Find("Universal Render Pipeline/Lit")) {name=label};
            var c=EncoreUI.RGB(color);
            m.SetColor("_BaseColor",c);
            m.SetFloat("_Metallic",metal);
            m.SetFloat("_Smoothness",sheen);
            m.enableInstancing=true;
            if (glow>0)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor",c.linear*glow);
            }
            finishes.Add(m);
            return m;
        }

        static Mesh PrimitiveMesh(PrimitiveType type)
        {
            var temp=GameObject.CreatePrimitive(type);
            temp.SetActive(false);
            Mesh mesh=temp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(temp);
            return mesh;
        }

        static Transform Node(Transform parent,string label,Vector3 pos)
        {
            var t=new GameObject(label).transform;
            t.gameObject.layer=TacOpsLayers.Environment;
            t.SetParent(parent,false);
            t.localPosition=pos;
            return t;
        }

        static Transform Shape(Transform p, Vector3 pos,Vector3 size, Material mat,Mesh mesh,bool solid)
        {
            var t=Node(p,mat.name,pos);
            t.localScale=size;
            t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial=mat;
            if (solid) t.gameObject.AddComponent<BoxCollider>();
            else r.shadowCastingMode=ShadowCastingMode.Off;
            return t;
        }

        RangeHardware Assembly(Transform p,out Transform root)
        {
            var plate=p.GetComponentInParent<RangePlate>();
            root=plate ? plate.transform : line;
            if (!assembly.TryGetValue(root,out var part)) assembly[root]=part=new RangeHardware();
            return part;
        }

        void Box(Transform p, Vector3 pos,Vector3 size,Material mat,bool solid=false)
        {
            // Keep the live shot groups and the paper texture independent.
            if (assembly==null || mat.name=="Range card")
            {
                Shape(p,pos,size,mat,cube,solid);
                return;
            }
            var part=Assembly(p,out var root);
            part.Box(root,p,pos,size,mat);
            if (solid)
            {
                var stop=Node(p,mat.name,pos);
                stop.gameObject.AddComponent<BoxCollider>().size=size;
            }
        }

        void FitHardware(Shader shader)
        {
            if (assembly==null) return;
            var enamel=new Material(shader){name="Range enamel"};
            finishes.Add(enamel);
            Mesh commonPlate=null;
            foreach (var pair in assembly)
            {
                bool moving=pair.Key.name=="Hinged steel";
                var mesh=moving ? commonPlate : null;
                if (!mesh)
                {
                    mesh=pair.Value.Create();
                    if (moving) commonPlate=mesh;
                    fabricated.Add(mesh);
                }
                var go=pair.Key.gameObject;
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial=enamel;
            }
            assembly=null;
        }

        Transform Disc(Transform p,Vector3 pos,float diameter,float depth,Material mat)
        {
            if (assembly!=null)
            {
                var part=Assembly(p,out var root);
                part.Disc(root,p,pos,diameter,depth,mat);
                return null;
            }
            var t=Shape(p,pos,new Vector3(diameter,depth*.5f,diameter),mat,drum,false);
            t.localRotation=Quaternion.Euler(-90,0,0);
            return t;
        }

        // Narrow painted stencil bars on the steel distance boards.
        void Digit(Transform p,float x,int number,float scale)
        {
            int mask=number switch {0=>63,1=>6,2=>91,3=>79,4=>102,5=>109,6=>125,7=>7,8=>127,_=>111};
            for(int i=0;i<7;i++)
            {
                if((mask & (1<<i))==0) continue;
                bool cross=i==0||i==3||i==6;
                float dx=cross?0:i<=2?.22f:-.22f;
                float dy=i==0?.44f:i==3?-.44f:i==6?0:i==1||i==5?.22f:-.22f;
                Box(p,new Vector3(x+dx*scale,dy*scale,-.063f),
                    new Vector3((cross?.435f:.095f)*scale,(cross?.095f:.385f)*scale,.01f),ivory);
            }
        }

        void Sign(float x,float y,int metres,float scale)
        {
            // Mount the long-distance plate to the trap. Keep the smaller
            // numbers on the front of each base, clear of the sliding axle.
            float depth = metres == 40 ? 42.82f : metres - .21f;
            var p=Node(line,"Distance "+metres,new Vector3(x,y,depth));
            if (metres < 40)
                Box(p,new Vector3(0,-y*.5f,.06f),new Vector3(.08f,y,.075f),steel,true);
            Box(p,Vector3.zero,new Vector3(scale*1.72f,scale*1.26f,.11f),rubber,true);
            Box(p,new Vector3(-.83f*scale,0,-.065f),new Vector3(.07f*scale,scale*1.26f,.018f),orange);
            Digit(p,-.295f*scale,metres/10,scale);
            Digit(p,.32f*scale,metres%10,scale);
        }

        void Target(float x,float z,float travel=0,float speed=0)
        {
            var mount=Node(line,travel>0?"Moving rail":"Plate base",new Vector3(x,0,z));
            float width=travel*2+.84f;
            Box(mount,new Vector3(0,.1f,0),new Vector3(width,.19f,.57f),rubber,true);
            Box(mount,new Vector3(0,.197f,0),new Vector3(width,.045f,.16f),rail);
            Box(mount,new Vector3(0,.115f,-.289f),new Vector3(width-.08f,.047f,.01f),travel>0?orange:ivory);
            foreach(int side in new[]{-1,1})
                Box(mount,new Vector3(side*(width*.5f-.065f),.156f,0),new Vector3(.13f,.3f,.595f),steel);
            for (int side=-1;side<=1;side+=2)
            {
                float end=side*(width*.5f-.065f);
                Box(mount,new Vector3(end,.315f,0),new Vector3(.144f,.025f,.62f),rail);
                Disc(mount,new Vector3(end,.221f,-.307f),.053f,.02f,rail);
                Disc(mount,new Vector3(end,.221f,-.32f),.026f,.01f,rubber);
            }
            Box(mount,new Vector3(0,.205f,-.108f),new Vector3(width-.24f,.024f,.056f),rail);
            Box(mount,new Vector3(0,.205f,.108f),new Vector3(width-.24f,.024f,.056f),rail);
            if (z == 4) Sign(x,.43f,4,.31f);
            var axle=Node(mount,"Hinged steel",new Vector3(0,.24f,0));
            var plate=axle.gameObject.AddComponent<RangePlate>();
            targets.Add(plate);
            plate.Setup(this,travel,speed);
            Box(axle,Vector3.zero,new Vector3(.36f,.061f,.262f),steel);
            Box(axle,new Vector3(0,.033f,-.033f),new Vector3(.264f,.09f,.154f),rail);
            for(int sign=-1;sign<=1;sign+=2)
            {
                Disc(axle,new Vector3(.094f*sign,.034f,-.112f),.041f,.017f,steel);
                Disc(axle,new Vector3(.094f*sign,.034f,-.122f),.018f,.008f,rubber);
                Box(axle,new Vector3(.114f*sign,.974f,.051f),new Vector3(.048f,.705f,.025f),steel);
                Disc(axle,new Vector3(.085f*sign,1.553f,-.052f),.022f,.011f,steel);
            }
            Box(axle,new Vector3(0,.31f,0),new Vector3(.124f,.68f,.09f),steel,true);
            // Painted two-part torso and head. Only the actual steel stops a bullet.
            Box(axle,new Vector3(0,.97f,0),new Vector3(.576f,.793f,.085f),ivory,true);
            Box(axle,new Vector3(0,1.49f,0),new Vector3(.284f,.286f,.084f),ivory,true);
            Box(axle,new Vector3(0,.97f,-.044f),new Vector3(.521f,.733f,.008f),rubber);
            Box(axle,new Vector3(0,1.49f,-.045f),new Vector3(.239f,.238f,.008f),orange);
            Disc(axle,new Vector3(0,1.065f,-.052f),.392f,.008f,ivory);
            Disc(axle,new Vector3(0,1.065f,-.059f),.346f,.008f,rubber);
            Disc(axle,new Vector3(0,1.065f,-.065f),.183f,.008f,orange);
            foreach (int side in new[]{-1,1})
            {
                Disc(axle,new Vector3(side*.206f,1.268f,-.053f),.025f,.007f,rail);
                Disc(axle,new Vector3(side*.206f,.668f,-.053f),.025f,.007f,rail);
            }
            Box(axle,new Vector3(0,.724f,-.054f),new Vector3(.135f,.035f,.017f),ivory);
        }

        Material Grid()
        {
            // A single mipmapped paper surface keeps the lines visible under
            // recoil and at low resolutions without overlapping thin meshes.
            const int size = 512;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int dx = Mathf.Abs(x - size/2), dy = Mathf.Abs(y - size/2);
                byte value = dx < 2 || dy < 2 ? (byte)94 :
                    dx % 46 < 2 || dy % 40 < 2 ? (byte)161 : (byte)255;
                pixels[y*size + x] = new Color32(value,value,value,255);
            }
            paperGrid = new Texture2D(size,size,TextureFormat.RGBA32,true) {
                name = "Pattern grid", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear
            };
            paperGrid.SetPixels32(pixels);
            paperGrid.Apply(true,true);
            var paper = Finish("Range card",0xe0ded0,0,.13f,.1f);
            paper.SetTexture("_BaseMap",paperGrid);
            return paper;
        }

        void Board()
        {
            var panel=Node(line,"Pattern board",new Vector3(-5.65f,1.58f,10));
            panel.localRotation=Quaternion.Euler(0,-26,0);
            var plate=panel.gameObject.AddComponent<RangePlate>();
            plate.Setup(this,0,0,true);
            targets.Add(plate);
            Box(panel,Vector3.zero,new Vector3(2.34f,2.73f,.081f),steel,true);
            Box(panel,new Vector3(0,0,-.043f),new Vector3(2.205f,2.59f,.01f),Grid());
            for(int i=0;i<4;i++)
                Disc(panel,new Vector3(0,-.32f,-.053f-.003f*i),new[]{.65f,.53f,.37f,.17f}[i],.003f,i==3?orange:i==1?ivory:ink);
            foreach(int sign in new[]{-1,1})
            {
                Box(panel,new Vector3(.85f*sign,-1.425f,.087f),new Vector3(.111f,.31f,.18f),steel,true);
                Box(panel,new Vector3(.85f*sign,-1.552f,0),new Vector3(.331f,.056f,.78f),rubber);
                Box(panel,new Vector3(.85f*sign,1.29f,-.056f),new Vector3(.22f,.086f,.027f),rail);
                Disc(panel,new Vector3(.85f*sign,1.29f,-.074f),.045f,.017f,steel);
            }
        }

        void Build()
        {
            line=Node(null,"Live firing line",new Vector3(-20.5f,0,0));
            line.localRotation=Quaternion.Euler(0,90,0);
            // Keep the perimeter, side routes, catwalk and both equipment stations.
            // The central freight props previously blocked every sightline past 15 m.
            var yard=GameObject.Find("Environment_Killhouse").transform;
            // The old freight contact pads are in a separate scene hierarchy.
            // Retire only pads named after props removed from the firing lanes.
            var removed = new HashSet<string>();
            void Unload(Transform item)
            {
                if (!item) return;
                removed.Add(item.name);
                item.gameObject.SetActive(false);
            }
            foreach(Transform child in yard.Find("Center_Killbox_Courtyard"))
                if(Mathf.Abs(child.position.z)<8 && !child.name.StartsWith("Floodlight")) Unload(child);
            Unload(yard.Find("West_Staging_Bay/SpawnBaffle_CenterForward_Jersey"));
            var pads = GameObject.Find("TacOps_V14_ContactShadows");
            if (pads) foreach (Transform pad in pads.transform)
            {
                string id = pad.name;
                if (!id.StartsWith("CS_")) continue;
                int start = id.IndexOf('_', 3);
                if (start > 3 && removed.Contains(id.Substring(start + 1)))
                    pad.gameObject.SetActive(false);
            }
            var props=GameObject.Find("Combat_Props").transform;
            foreach(Transform child in props)
                if (child.name.StartsWith("PF_ExplosiveBarrel")) child.gameObject.SetActive(false);
            foreach(Transform child in props.Find("Destructibles_Breachables"))
                if(Mathf.Abs(child.position.z)<8)child.gameObject.SetActive(false);

            var hardware=Resources.Load<Shader>("Encore/RangeHardware");
            if (hardware && hardware.isSupported) assembly=new Dictionary<Transform,RangeHardware>();
            cube=PrimitiveMesh(PrimitiveType.Cube);
            drum=PrimitiveMesh(PrimitiveType.Cylinder);
            steel=Finish("Gunmetal",0x414a51,.49f,.35f);
            rail=Finish("Brushed steel",0x808b8c,.47f);
            rubber=Finish("Ballistic rubber",0x182025);
            ink=Finish("Ink",0x111416);
            ivory=Finish("Chalk",0xf2eee1,0,.23f,.24f);
            orange=Finish("Safety orange",0xff5717,.08f,.28f,.61f);

            var stop=Node(line,"Bullet trap",new Vector3(0,0,43));
            Box(stop,new Vector3(0,2.36f,.22f),new Vector3(18.48f,4.72f,.4f),rubber,true);
            for(int i=-6;i<=6;i++)
            {
                Box(stop,new Vector3(i*1.52f,2.38f,0),new Vector3(.096f,4.76f,.1f),steel);
                Box(stop,new Vector3(i*1.52f,4.28f,-.075f),new Vector3(1.4f,.13f,.065f),orange);
            }
            for(int course=1;course<10;course++)
            {
                float h=course*.465f;
                Box(stop,new Vector3(0,h,.012f),new Vector3(18.22f,.021f,.057f),steel);
                for(int stud=-6;stud<=6;stud++)
                    Disc(stop,new Vector3(stud*1.52f,h,-.058f),.062f,.023f,rail);
            }
            Box(stop,new Vector3(0,4.73f,.08f),new Vector3(18.64f,.185f,.66f),steel,true);
            foreach(int side in new[]{-1,1})
            {
                Box(line,new Vector3(side*8.7f,.018f,21),new Vector3(.086f,.01f,42),ivory);
                for(int i=1;i<9;i++)
                    Box(line,new Vector3(side*8.2f,.019f,i*5),new Vector3(1,.012f,.09f),orange);
                Box(line,new Vector3(side*3.65f,.016f,.03f),new Vector3(1.12f,.013f,.12f),orange);
                Box(line,new Vector3(side*2.065f,.018f,12),new Vector3(.055f,.009f,23),ivory);
            }
            Box(line,new Vector3(0,.018f,.03f),new Vector3(6.14f,.01f,.088f),orange);
            Board();
            Target(-3.32f,4);
            Target(3.32f,4);
            Target(5.13f,10,1.03f,1.72f);
            Target(-4.24f,15);Target(4.24f,15);
            Target(0,25,3.29f,.88f);
            Target(-6.85f,40);Target(0,40);Target(6.85f,40);
            Sign(0,3.30f,40,1.05f);
            Sign(-4.24f,.43f,15,.33f);
            Sign(4.24f,.43f,15,.33f);
            Sign(0,.44f,25,.375f);
            Sign(5.13f,.43f,10,.322f);
            FitHardware(hardware);
        }
    }
}
