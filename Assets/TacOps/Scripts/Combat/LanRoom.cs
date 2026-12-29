using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using UnityEngine;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using TacOps.AI;
using TacOps.Combat;
using TacOps.Contracts;
using TacOps.Core;
using TacOps.Player;
using TacOps.Weapons;
using Match = TacOps.Contracts.TacOpsMatchSettings;
using static TacOps.UI.EncoreUI;

namespace TacOps
{
    internal enum LanMode : byte { Duel, Mixed, Coop }
    internal enum LanPhase { Connecting, Lobby, Loading, Live, Results }
    internal sealed partial class LanRoom : MonoBehaviour
    {
        internal const int Humans=4, MaxBots=12, Limit=Humans+MaxBots, Rate=30;
        internal const ushort Port=27941;
        const ushort Protocol=2118;
        internal static LanRoom Current {get; private set;}
        internal static bool Playing => Current && Current.Phase==LanPhase.Live;
        internal static bool InRound => Current && Current.Phase>=LanPhase.Live;
        internal static bool Teams => InRound && Current.Mode==LanMode.Coop;
        internal static bool Menu => Playing && Current.menu;
        internal static string Notice;
        internal bool Host {get; private set;}
        internal int Local {get; private set;}
        internal LanPhase Phase {get; private set;}
        internal LanMode Mode {get; private set;}
        internal int Map, Bots, Sky, Goal, Seconds, Code;
        internal int WeatherPlan { get; private set; }
        internal float WeatherSeconds => Phase>=LanPhase.Live && net && net.IsListening
            ? Mathf.Max(0f,(float)(net.ServerTime.Time-weatherEpoch)) : 0f;
        internal BotDifficulty Difficulty;
        internal string Address;
        internal int Count { get {int n=0;for(int i=0;i<Humans;i++)if(Here(i))n++;return n;} }
        internal bool Here(int i)=> i>=0 && i<Humans && (mask & (1<<i))!=0;
        internal bool menu;
        internal string Label(int i) => i<Humans ? "P"+(i+1) : "AI-"+(i-Humans+1).ToString("00");
        internal string JoinText => Address+":"+Code.ToString("D4")+"@"+Application.version;

        // Keep the NGO transport compatible so approval can explain a build mismatch.
        internal static byte[] Handshake(int code, string version)
        {
            byte[] tag=System.Text.Encoding.UTF8.GetBytes(version);
            var packet=new byte[4+tag.Length];
            BitConverter.GetBytes(code).CopyTo(packet,0);
            tag.CopyTo(packet,4);
            return packet;
        }
        internal static string CheckGuest(byte[] data, int code, string version)
        {
            if(data==null || data.Length<=4 || data.Length>48 ||
               System.Text.Encoding.UTF8.GetString(data,4,data.Length-4)!=version)return "version";
            return BitConverter.ToInt32(data,0)==code?null:"wrong-pin";
        }
        internal float Elapsed;
        internal Vector3 LocalSpawn => units[Local].frame.pos;
        internal Quaternion LocalFacing => Quaternion.Euler(0,units[Local].frame.yaw,0);

        enum Kind : byte { Lobby, Load, Ready, Start, Frame, Input, Attack, Shot, Hurt, Elimination,
            Spawn, Confirm, Frag, Blast, End, Wall, Prop, Glass, Departure, MapCheck, Recover, Push }
        struct Packet : INetworkSerializeByMemcpy
        {
            public Kind kind;
            public byte actor, other, flags;
            public int a,b,c;
            public float value,extra;
            public Vector3 point,dir,normal;
        }
        NetworkManager net;
        readonly ulong[] owners=new ulong[Humans];
        readonly float[] mapDeadline=new float[Humans];
        // Reuse Ready/Start fields so an older build can still share the lobby's fixed sky.
        const byte WeatherSync=1;
        int mask,ready,weatherReady;
        float weatherEpoch;
        bool loading, sentReady, deploy, closing;
        float deadline, nextSend;
        string stop;
        GameModeType oldMode;
        BotDifficulty oldLevel;
        int oldBots,oldGoal,oldSeconds;
        WeaponProgressionMode oldWeapons;
        bool changed;
        TacOpsGameLoop loop;
        TacOpsWaveDirector director;
        TacOpsPlayerMotor motor;
        TacOpsWeaponController weapon;
        EncoreDistrict district;

        internal static bool IsLocalIP(string value)
        {
            if(!IPAddress.TryParse(value,out var ip) || ip.AddressFamily!=AddressFamily.InterNetwork ||
                ip.ToString()!=value) return false;
            var b=ip.GetAddressBytes();
            return b[0]==10 || (b[0]==192 && b[1]==168) || (b[0]==172 && b[1]>=16 && b[1]<=31)
                || (b[0]==169 && b[1]==254) || (b[0]==100 && b[1]>=64 && b[1]<=127) || value=="127.0.0.1";
        }

        internal static List<string> Addresses()
        {
            var result=new List<string>();
            try
            {
                foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if(adapter.OperationalStatus!=OperationalStatus.Up || adapter.NetworkInterfaceType==NetworkInterfaceType.Loopback)continue;
                    var info=adapter.GetIPProperties();
                    foreach(var unicast in info.UnicastAddresses)
                    {
                        string ip=unicast.Address.ToString();
                        if(!IsLocalIP(ip)||result.Contains(ip))continue;
                        if(info.GatewayAddresses.Count!=0)result.Insert(0,ip);else result.Add(ip);
                    }
                }
            }
            catch(Exception) { }
            if(result.Count==0)
            {
                try{foreach(var ip in Dns.GetHostAddresses(Dns.GetHostName()))
                    if(IsLocalIP(ip.ToString()))result.Add(ip.ToString());}catch(SocketException){ }
            }
            if(result.Count==0)result.Add("127.0.0.1");
            return result;
        }

        // Original packets used 0 for Breach House, 1 for Harbor, 2 for the
        // old Killhouse and 3..5 for the districts. Never recycle retired IDs.
        static int WireMap(int menu) => menu + 1;
        static int MenuMap(int wire) => wire is 1 or 3 or 4 or 5 ? wire - 1 : -1;
        static bool HasMap(int map) => map>=0 && map<TacOpsMapCatalog.AllMaps.Length &&
            !TacOpsMapCatalog.IsRange(TacOpsMapCatalog.AllMaps[map].SceneName) &&
            TacOpsMapCatalog.IsSceneLoadable(TacOpsMapCatalog.AllMaps[map].SceneName);
        static string MapMissing => L("缺少房间地图，请确认双方已安装相同的地图","Missing map. Install the same maps on both PCs.");

        internal static bool Open(bool host,string ip,int pin,LanMode mode,int map,int sky,int bots)
        {
            if(Current || NetworkManager.Singleton) {Notice=L("正在关闭上一个房间，请稍候","Closing previous room");return false;}
            if(!IsLocalIP(ip) || pin<1000 || pin>9999)
            {Notice=L("请检查局域网地址和四位房间码","Check the LAN IP and 4-digit code");return false;}
            if(host && !HasMap(map)){Notice=MapMissing;return false;}
            var room=new GameObject("LAN").AddComponent<LanRoom>();
            DontDestroyOnLoad(room.gameObject);
            Current=room;
            room.Host=host;room.Address=ip;room.Code=pin;room.Local=0;
            room.Map=map;room.Sky=Mathf.Clamp(sky,0,2);room.Mode=mode;
            room.Bots=mode==LanMode.Duel?0:Mathf.Clamp(bots,1,MaxBots);
            room.Difficulty=Match.Difficulty;
            room.Goal=Match.FfaKillTarget; room.Seconds=Match.FfaTimeLimitSeconds;
            if(room.Goal==0 && room.Seconds==0)room.Goal=25;
            Notice=null;
            try
            {
                if(room.Connect())return true;
            }
            catch(Exception e) { Debug.LogWarning("LAN: "+e.Message); }
            room.Leave(L("无法建立连接，请检查网卡或端口占用","Check network adapter and port"));
            return false;
        }

        bool Connect()
        {
            for(int i=0;i<Limit;i++)units[i]=new Unit();
            for(int i=0;i<Humans;i++)owners[i]=ulong.MaxValue;
            var go=new GameObject("LAN Session");
            DontDestroyOnLoad(go);
            net=go.AddComponent<NetworkManager>();
            var transport=go.AddComponent<UnityTransport>();
            transport.SetConnectionData(Address,Port,Host?Address:null);
            transport.ConnectTimeoutMS=750;
            transport.MaxConnectAttempts=9;
            transport.DisconnectTimeoutMS=12000;
            net.NetworkConfig=new NetworkConfig {
                ProtocolVersion=Protocol,NetworkTransport=transport,TickRate=Rate,EnableSceneManagement=false,
                ConnectionApproval=true,ConnectionData=Handshake(Code,Application.version),ForceSamePrefabs=false
            };
            if(Host)net.ConnectionApprovalCallback=Approve;
            net.OnClientConnectedCallback+=Connected;
            net.OnClientDisconnectCallback+=Disconnected;
            net.OnTransportFailure+=Failed;
            Phase=Host?LanPhase.Lobby:LanPhase.Connecting;
            if(Host){mask=1;owners[0]=NetworkManager.ServerClientId;}
            deadline=Time.realtimeSinceStartup+12f;
            if(!(Host?net.StartHost():net.StartClient()))return false;
            net.CustomMessagingManager.OnUnnamedMessage+=Receive;
            return true;
        }

        void Approve(NetworkManager.ConnectionApprovalRequest req,NetworkManager.ConnectionApprovalResponse res)
        {
            res.Pending=false;
            res.CreatePlayerObject=false;
            if(req.ClientNetworkId==NetworkManager.ServerClientId){res.Approved=true;return;}
            if(Phase!=LanPhase.Lobby){res.Reason="started";return;}
            string refusal=CheckGuest(req.Payload,Code,Application.version);
            if(refusal!=null){res.Reason=refusal;return;}
            for(int i=1;i<Humans;i++)
            {
                if(owners[i]!=ulong.MaxValue)continue;
                owners[i]=req.ClientNetworkId;
                res.Approved=true;
                return;
            }
            res.Reason="full";
        }

        void Connected(ulong id)
        {
            if(!Host || id==NetworkManager.ServerClientId || closing)return;
            int i=Array.IndexOf(owners,id);
            if(i<1 || Phase!=LanPhase.Lobby){net.DisconnectClient(id,"started");return;}
            // A matching version alone cannot guarantee that a build contains every map.
            // Check the selected district before counting a guest or sending lobby state.
            if(TacOpsMapCatalog.IsDistrict(TacOpsMapCatalog.AllMaps[Map].SceneName))
            {
                mapDeadline[i]=Time.realtimeSinceStartup+4;
                Send(id,new Packet{kind=Kind.MapCheck,a=WireMap(Map)});
                return;
            }
            mask|=1<<i;
            Lobby();
        }
        void Disconnected(ulong id)
        {
            if(closing || Phase==LanPhase.Results)return;
            if(!Host)
            {
                stop=net.DisconnectReason switch {
                    "started"=>L("对局已开始","Round already started"),
                    "wrong-pin"=>L("房间码不正确","Incorrect room code"),
                    "version" or "code"=>L("版本不同，请双方在主菜单检查更新","Different versions. Check for updates on both PCs."),
                    "full"=>L("房间已满","Room full"),
                    _=>Phase==LanPhase.Connecting?L("连接失败，请检查房主地址和房间码","Check address and code"):
                       L("与房主的连接已断开","Host disconnected")};
                return;
            }
            int i=Array.IndexOf(owners,id);
            if(i<1)return;
            owners[i]=ulong.MaxValue;
            mapDeadline[i]=0;
            if(!Here(i))return;
            mask&=~(1<<i);
            if(Phase==LanPhase.Lobby)Lobby();
            else
            {
                RemoveUnit(i);
                Broadcast(new Packet{kind=Kind.Departure, actor=(byte)i});
                if(Count<2 && Mode==LanMode.Duel && Phase!=LanPhase.Results)
                    stop=L("对方已离开对局","Opponent left");
            }
        }
        void Failed()=>stop=L("网络连接失败，请检查端口和网卡","Network transport failed");
        void Lobby()
        {
            for(int i=1;i<Humans;i++)if(Here(i))
                Send(owners[i],new Packet{kind=Kind.Lobby,actor=(byte)i,other=(byte)Mode,flags=(byte)mask,
                    a=WireMap(Map),b=Bots,c=Goal,value=Seconds,extra=Sky,point=new Vector3((int)Difficulty,0,0)});
        }

        void Send(ulong id,Packet p)
        {
            if(!net || !net.IsListening || closing)return;
            using var w=new FastBufferWriter(96,Allocator.Temp);
            w.WriteValueSafe((byte)p.kind);
            w.WriteValueSafe(p);
            net.CustomMessagingManager.SendUnnamedMessage(id,w);
        }
        void Broadcast(Packet p)
        {
            for(int i=1;i<Humans;i++)if(Here(i))Send(owners[i],p);
        }

        void Receive(ulong sender,FastBufferReader r)
        {
            if(closing || r.Length==0 || (!Host && sender!=0))return;
            int from=Host?Array.IndexOf(owners,sender):0;
            if(Host && from<1)return;
            try
            {
                r.ReadValueSafe(out byte type);
                if(Host && !Here(from) && type!=(byte)Kind.MapCheck)return;
                if(type==(byte)Kind.Frame || type==(byte)Kind.Input)
                {
                    if(Phase==LanPhase.Live && Host==(type==(byte)Kind.Input))ReadFrames(from,r);
                    return;
                }
                r.ReadValueSafe(out Packet p);
                if(type!=(byte)p.kind)return;
                if(Host)
                {
                    if(!Here(from))
                    {
                        if(Phase==LanPhase.Lobby && mapDeadline[from]>0 && p.a==WireMap(Map))
                        {
                            mapDeadline[from]=0;
                            mask|=1<<from;
                            Lobby();
                        }
                        return;
                    }
                    if(p.kind==Kind.Ready && Phase==LanPhase.Loading)
                    {
                        ready|=1<<from;
                        if((p.flags&WeatherSync)!=0)weatherReady|=1<<from;
                    }
                    if(Phase==LanPhase.Live && p.kind==Kind.Attack) ResolveAttack(from,p);
                    if(Phase==LanPhase.Live && p.kind==Kind.Frag) ThrowFrag(from,p);
                    if(Phase==LanPhase.Live && p.kind==Kind.Glass) ValidateGlass(from,p);
                    if(Phase==LanPhase.Live && p.kind==Kind.Push) ValidatePush(from,p);
                    return;
                }
                if(p.kind==Kind.MapCheck && Phase==LanPhase.Connecting)
                {
                    if(!HasMap(MenuMap(p.a))){stop=MapMissing;return;}
                    Send(0,new Packet{kind=Kind.MapCheck,a=p.a});
                }
                else if(p.kind==Kind.Lobby && Phase<=LanPhase.Lobby)
                {
                    if(p.actor<1||p.actor>=Humans||p.other>2||p.b<0||p.b>MaxBots)return;
                    if(!HasMap(MenuMap(p.a))){stop=MapMissing;return;}
                    Local=p.actor;mask=p.flags;Mode=(LanMode)p.other;Map=MenuMap(p.a);Bots=p.b;
                    Goal=p.c;Seconds=Mathf.Clamp((int)p.value,0,3600);Sky=Mathf.Clamp((int)p.extra,0,2);
                    Difficulty=(BotDifficulty)Mathf.Clamp((int)p.point.x,0,3);
                    Phase=LanPhase.Lobby;
                }
                else if(p.kind==Kind.Departure && p.actor<Humans)
                {mask&=~(1<<p.actor);RemoveUnit(p.actor);}
                else if(p.kind==Kind.Load && Phase==LanPhase.Lobby)BeginLoading();
                else if(p.kind==Kind.Start && Phase==LanPhase.Loading)
                {
                    bool synced=(p.flags&WeatherSync)!=0 && ((uint)p.a<=7 || p.a>=1000)
                        && p.value>=0f && !float.IsInfinity(p.value);
                    WeatherPlan=synced?p.a:Sky;
                    weatherEpoch=synced?p.value:0f;
                    deploy=true;
                }
                else if(p.kind==Kind.Spawn && p.actor<Humans && (Phase==LanPhase.Loading || Phase==LanPhase.Live))ApplySpawn(p);
                else if(p.kind==Kind.Recover && Phase==LanPhase.Live && district && Here(p.actor))ApplyRecovery(p);
                else if(Phase==LanPhase.Live && p.actor<Limit && p.other<Limit)ApplyEvent(p);
            }
            catch(OverflowException) { if(Host)net.DisconnectClient(sender);else Failed(); }
        }

        internal void Begin()
        {
            if(!Host || Phase!=LanPhase.Lobby || Count<2)return;
            Broadcast(new Packet{kind=Kind.Load});BeginLoading();
        }
        void BeginLoading()
        {
            Phase=LanPhase.Loading;
            deadline=Time.realtimeSinceStartup+55;
            oldMode=Match.GameMode;oldBots=Match.BotCount;oldLevel=Match.Difficulty;
            oldGoal=Match.FfaKillTarget;oldSeconds=Match.FfaTimeLimitSeconds;oldWeapons=Match.WeaponMode;
            changed=true;
        }
        void Prepare()
        {
            string target=TacOpsMapCatalog.AllMaps[Map].SceneName;
            loop=TacOpsGameLoop.Instance;
            if(!loop)return;
            if(loop.CurrentMapSceneName!=target)
            {
                if(!loading){loading=true;loop.LoadMap(target,false);}
                return;
            }
            if(!sentReady)
            {
                director=FindAnyObjectByType<TacOpsWaveDirector>();
                motor=FindAnyObjectByType<TacOpsPlayerMotor>();
                weapon=FindAnyObjectByType<TacOpsWeaponController>();
                if(!director || !motor || !weapon || loop.CurrentState!=GameState.Title)return;
                district=FindAnyObjectByType<EncoreDistrict>();
                Match.GameMode=GameModeType.FreeForAll;
                Match.WeaponMode=WeaponProgressionMode.FullArsenalUnlocked;
                Match.FfaTimeLimitSeconds=Seconds;Match.FfaKillTarget=Goal;
                Match.BotCount=Bots;Match.Difficulty=Difficulty;
                IndexScene();
                if(Host){ready|=1;weatherReady|=1;}
                else Send(0,new Packet{kind=Kind.Ready,flags=WeatherSync});
                sentReady=true;
            }
            if(Host && (ready&mask)==mask)
            {
                for(int i=0;i<Humans;i++)if(Here(i))Spawn(i);
                WeatherPlan=(weatherReady&mask)==mask?EncoreWeather.NewPlan():Sky;
                weatherEpoch=(float)net.ServerTime.Time;
                Broadcast(new Packet{kind=Kind.Start,flags=WeatherSync,a=WeatherPlan,value=weatherEpoch});
                deploy=true;
            }
            if(!deploy)return;
            Phase=LanPhase.Live;
            loop.StartMatch();
            for(int i=0;i<Humans;i++)if(Here(i) && i!=Local) Show(i,true);
            Time.timeScale=1;
        }
        void Update()
        {
            if(closing)return;
            if(stop!=null){Leave(stop);return;}
            if(Host)
                for(int i=1;i<Humans;i++)
                    if(mapDeadline[i]>0 && (Phase!=LanPhase.Lobby || Time.realtimeSinceStartup>=mapDeadline[i]))
                    {
                        mapDeadline[i]=0;
                        net.DisconnectClient(owners[i],Phase==LanPhase.Lobby?"version":"started");
                    }
            if((Phase==LanPhase.Loading || Phase==LanPhase.Connecting) && Time.realtimeSinceStartup>deadline)
            {Leave(L("连接或地图加载超时","Connection timed out"));return;}
            if(Phase==LanPhase.Loading)Prepare();
            if(Phase!=LanPhase.Live || !loop)return;
            if(Host)TickRound();
            if(Phase!=LanPhase.Live)return;
            UpdateActors();
            if(Time.unscaledTime>=nextSend)
            {
                nextSend=Time.unscaledTime+1f/Rate;
                SendFrames();
            }
        }
        int lastEsc=-1;
        internal void ToggleMenu()
        {
            if(lastEsc==Time.frameCount || Phase!=LanPhase.Live)return;
            lastEsc=Time.frameCount;
            menu=!menu;
            Cursor.lockState=menu?CursorLockMode.None:CursorLockMode.Locked;
            Cursor.visible=menu;
        }
        internal void Leave(string message=null)
        {
            if(closing)return;
            closing=true; Notice=message; Current=null;
            if(net)
            {
                net.OnClientConnectedCallback-=Connected;
                net.OnClientDisconnectCallback-=Disconnected;
                net.OnTransportFailure-=Failed;
                if(net.CustomMessagingManager!=null)net.CustomMessagingManager.OnUnnamedMessage-=Receive;
                net.Shutdown();
                Destroy(net.gameObject,.2f);
            }
            if(changed)
            {
                Match.GameMode=oldMode;Match.WeaponMode=oldWeapons;Match.BotCount=oldBots;Match.Difficulty=oldLevel;
                Match.FfaKillTarget=oldGoal;Match.FfaTimeLimitSeconds=oldSeconds;
            }
            for(int i=0;i<Limit;i++)RemoveUnit(i);
            Destroy(gameObject);
            if(Phase>=LanPhase.Live && loop)loop.ReturnToTitle();
        }
        void OnApplicationQuit(){closing=true;if(net)net.Shutdown();}
    }
}
