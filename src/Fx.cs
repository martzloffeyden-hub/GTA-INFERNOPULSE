// InfernoPulse V3 - looped particle (PTFX) layers and fire light.
// Every looped effect is created and destroyed in this file and tracked in fxLive,
// so a full cleanup never depends on the fire clusters being in a sane state.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GTA;
using GTA.Math;
using GTA.Native;

public sealed partial class InfernoPulseChaos
{
    private sealed class FxRef
    {
        public string Asset,Name;
        public int Ok,Fail;
    }

    private sealed class FxSlot
    {
        public int Handle,NextTry,Fails,Chain;
        public float Scale,Shade;
    }

    private const int LFlame=0,LColumn=1,LLow=2,LCrown=3,LEmbers=4,LHaze=5,LWall=6,LStorm=7,LayerCount=8;
    private static readonly string[] LayerNames={"Flame","Column","LowSmoke","Crown","Embers","Haze","FlameWall","Firestorm"};
    // All default effect names were checked against a public GTA V particle dump (asset:name).
    private static readonly string[] DefaultChains=
    {
        "core:ent_amb_fbi_fire_lg, core:ent_ray_heli_aprtmnt_l_fire, core:ent_amb_fire_gaswork",
        "core:ent_amb_smoke_factory, core:ent_amb_smoke_general, core:exp_grd_bzgas_smoke",
        "core:ent_amb_fbi_smoke_land_hvy, core:ent_amb_fbi_smoke_linger_hvy, core:ent_amb_smoke_general",
        "core:ent_amb_smoke_foundry, core:ent_ray_paleto_gas_plume_amb, core:ent_amb_smoke_general",
        "core:ent_ray_heli_aprtmnt_embers, core:ent_amb_fbi_cinder, core:sp_foundry_sparks",
        "core:ent_amb_foundry_heat_haze, core:ent_amb_vent_haze_lg",
        "core:ent_amb_fbi_fire_wall_lg, core:ent_ray_heli_aprtmnt_h_fire",
        "scr_trevor3:scr_trev3_trailer_plume, core:ent_ray_paleto_gas_plume_amb, core:ent_amb_smoke_foundry"
    };
    private static readonly float[] DefaultNormalScale={4.4f,3.2f,3.7f,5.7f,2.5f,3.0f,3.2f,7.0f};
    private static readonly float[] DefaultChaosScale={6.7f,4.6f,5.4f,8.0f,3.5f,4.0f,4.6f,10.0f};
    private static readonly float[] LayerShare={0.25f,0.25f,0.12f,0.12f,0.10f,0.06f,0.10f,0f};
    private static readonly bool[] IsSmoke={false,true,true,true,false,false,false,true};
    private static readonly int[] MinLevel={0,0,0,0,1,2,1,1};
    private static readonly float[] ZGround={0.35f,0.85f,0.5f,5.0f,1.2f,1.5f,0.3f,2.0f};
    private static readonly float[] ZVehicle={0.8f,1.6f,1.2f,5.2f,1.8f,2.2f,0.6f,3.0f};
    private static readonly float[] LayerRange={160f,260f,140f,380f,90f,60f,160f,500f};
    // Scale multiplier per stage and layer; 0 = layer not shown in that stage.
    private static readonly float[,] StageScale=
    {
        {0.45f,0.50f,0f,   0f,   0f,   0f,0f,0f},   // ignition: small flames, thin grey smoke
        {0.75f,0.80f,0.70f,0f,   0.80f,0f,0f,0f},   // growth: ground smoke and first embers
        {1.00f,1.00f,1.00f,1.00f,1.00f,1f,1f,1f},   // inferno: everything
        {0.55f,0.85f,0.80f,0.80f,0.70f,0f,0f,0f},   // decay: flames shrink, smoke lingers
        {0f,   0.45f,0.50f,0f,   0f,   0f,0f,0f}    // smolder: pale smoke only
    };
    private static readonly float[] StageShade={0.30f,0.13f,0.045f,0.16f,0.42f};   // smoke grey level
    private static readonly float[] StageAlpha={0.90f,0.96f,0.98f,0.90f,0.60f};
    private static readonly int[] FxTotal={12,20,30,44};
    private static readonly float[] FxScaleMul={0.62f,0.82f,1f,1.15f};
    private static readonly int[] FxStarts={1,1,2,3};
    private static readonly int[] LightCount={0,3,6,10};
    private static readonly Comparison<Cluster> ByScore=delegate(Cluster a,Cluster b){return a.Score.CompareTo(b.Score);};

    private readonly FxRef[][] chains=new FxRef[LayerCount][];
    private readonly Dictionary<string,FxRef> fxRefs=new Dictionary<string,FxRef>();
    private readonly Dictionary<string,int> assetState=new Dictionary<string,int>();   // 1 requested, 2 loaded
    private readonly HashSet<int> fxLive=new HashSet<int>();
    private readonly List<Cluster> fxOrder=new List<Cluster>();
    private readonly float[] normalScale=new float[LayerCount],chaosScale=new float[LayerCount];
    private readonly bool[] layerEnabled=new bool[LayerCount];
    private readonly int[] layerCap=new int[LayerCount],layerUse=new int[LayerCount];
    private readonly float[] shareScratch=new float[LayerCount];
    private readonly Cluster[] lightList=new Cluster[10];
    // Creation distance per layer, learned from the game's refusals (never above LayerRange).
    private readonly float[] learnedRange=(float[])LayerRange.Clone();
    private int nextRangeProbe;
    private float fxUserScale,lightIntensity;
    private bool lightsConfigured,lightsEnabled,cameraShake;
    private int fxTotalCap,fxActive,fxStarted,fxFailed,fxLost,fxStopped,fxConsecFails,fxPauseUntil,fxBreakerTrips;
    private int fxFailNear,fxFailMid,fxFailFar,fxFailOffscreen,lightN,evolveCursor;
    private Vector3 camPos;

    private void ReadFxConfig(ScriptSettings c)
    {
        fxUserScale=Limit(GetFloat(c,"FX","ScaleMultiplier",1f),0.3f,2f);
        lightsConfigured=lightsEnabled=c.GetValue("FX","FireLight",true);
        lightIntensity=Limit(GetFloat(c,"FX","FireLightIntensity",1f),0.1f,4f);
        cameraShake=c.GetValue("FX","CameraShake",true);
        for(int l=0;l<LayerCount;l++)
        {
            layerEnabled[l]=c.GetValue("FX",LayerNames[l],true);
            normalScale[l]=Limit(GetFloat(c,"FX","Normal"+LayerNames[l]+"Scale",DefaultNormalScale[l]),0.3f,28f);
            chaosScale[l]=Limit(GetFloat(c,"FX","Chaos"+LayerNames[l]+"Scale",DefaultChaosScale[l]),0.3f,38f);
            chains[l]=ParseChain(c.GetValue("Effects",LayerNames[l],DefaultChains[l]));
            if(chains[l].Length==0)chains[l]=ParseChain(DefaultChains[l]);
        }
    }

    // "asset:effect, asset:effect": the first is tried first, the others are fallbacks.
    private FxRef[] ParseChain(string raw)
    {
        List<FxRef> list=new List<FxRef>();
        foreach(string part in (raw??"").Split(','))
        {
            string t=part.Trim();
            if(t.Length==0)continue;
            int colon=t.IndexOf(':');
            string asset=colon>0?t.Substring(0,colon).Trim():"core";
            string name=colon>0?t.Substring(colon+1).Trim():t;
            if(name.Length==0)continue;
            string key=asset+":"+name;
            FxRef r;
            if(!fxRefs.TryGetValue(key,out r)){r=new FxRef{Asset=asset,Name=name};fxRefs[key]=r;}
            list.Add(r);
        }
        return list.ToArray();
    }

    private void RecomputeBudgets()
    {
        int level=governor.Level;
        fxTotalCap=(int)(FxTotal[level]*(titanFast?(Intense?2.7f:2.0f):(Intense?1.6f:1f)));
        for(int l=0;l<LayerCount;l++)
            shareScratch[l]=layerEnabled[l] && level>=MinLevel[l]?LayerShare[l]:0f;
        FxPolicy.LayerCaps(fxTotalCap,shareScratch,layerCap);
        layerCap[LStorm]=layerEnabled[LStorm] && level>=MinLevel[LStorm]?(titanFast?5:(Intense?2:1)):0;
    }

    // Never blocks the game thread: an asset that is not streamed in yet is simply retried later.
    private bool EnsureAsset(string asset)
    {
        int state;
        assetState.TryGetValue(asset,out state);
        if(state==2)return true;
        if(state==0)
        {
            Function.Call(Hash.REQUEST_NAMED_PTFX_ASSET,asset);
            assetState[asset]=1;
            return false;
        }
        if(!Function.Call<bool>(Hash.HAS_NAMED_PTFX_ASSET_LOADED,asset))return false;
        assetState[asset]=2;
        return true;
    }

    private float LayerScale(int layer)
    {
        return (Intense?chaosScale[layer]:normalScale[layer])*FxScaleMul[governor.Level]*fxUserScale;
    }

    private float WantScale(Cluster c,int layer)
    {
        if(layerCap[layer]==0)return 0f;
        float s=StageScale[(int)c.Stage,layer];
        if(titanFast && c.Stage<=FireStage.Growth && layer<=LCrown) s=Math.Max(s,0.65f);
        if(s<=0f)return 0f;
        if(layer==LStorm && !c.Firestorm)return 0f;
        if(layer==LWall && !c.Big && !c.Firestorm && c.Flames.Count<10)return 0f;
        return s*(0.85f+0.3f*c.Heat);
    }

    private void FxStop(FxSlot s)
    {
        int handle=s.Handle;
        s.Handle=0;
        if(handle==0)return;
        fxLive.Remove(handle);
        fxStopped++;
        if(staleHandles)return;
        try{Function.Call(Hash.STOP_PARTICLE_FX_LOOPED,handle,false);}catch{}
    }

    private void FxStopAll(Cluster c)
    {
        for(int l=0;l<LayerCount;l++)FxStop(c.Fx[l]);
    }

    // Safety net: stops whatever is still registered even if a cluster was lost. Returns the orphan count.
    private int FxPurge()
    {
        int n=fxLive.Count;
        foreach(int handle in fxLive)
        {
            if(staleHandles)break;
            try{Function.Call(Hash.STOP_PARTICLE_FX_LOOPED,handle,false);}catch{}
        }
        fxLive.Clear();
        fxActive=0;lightN=0;
        foreach(KeyValuePair<string,int> pair in assetState)
        {
            if(pair.Key=="core" || staleHandles)continue;
            try{Function.Call(Hash.REMOVE_NAMED_PTFX_ASSET,pair.Key);}catch{}
        }
        assetState.Clear();
        return n;
    }

    // The only place that creates a looped effect (BUILD_AND_CHECK.ps1 enforces it).
    private void FxStart(Cluster c,int layer,FxSlot s,float want,int now)
    {
        FxRef[] chain=chains[layer];
        FxRef r=chain[s.Chain%chain.Length];
        if(!EnsureAsset(r.Asset)){s.NextTry=now+1000;return;}
        float scale=LayerScale(layer)*want,dist=(float)Math.Sqrt(c.CamDistSq);
        bool onEntity=c.Target!=null;
        int handle;
        Function.Call(Hash.USE_PARTICLE_FX_ASSET,r.Asset);
        if(onEntity)
        {
            handle=Function.Call<int>(Hash.START_PARTICLE_FX_LOOPED_ON_ENTITY,r.Name,c.Target.Handle,
                0f,0f,ZVehicle[layer],0f,0f,0f,scale,false,false,false);
        }
        else
        {
            Vector3 p=c.Origin;
            if(layer==LCrown || layer==LStorm)
            {   // the high plume leans with the wind
                float lean=Math.Min(9f,windSpeed*0.9f);
                p.X+=wind.X*lean;p.Y+=wind.Y*lean;
            }
            handle=Function.Call<int>(Hash.START_PARTICLE_FX_LOOPED_AT_COORD,r.Name,p.X,p.Y,p.Z+ZGround[layer],
                0f,0f,0f,scale,false,false,false,false);
        }
        if(handle>0)
        {
            s.Handle=handle;s.Fails=0;s.Scale=scale;s.Shade=-1f;s.NextTry=now;
            fxLive.Add(handle);
            r.Ok++;fxStarted++;fxConsecFails=0;
            if(dist*1.05f>learnedRange[layer])learnedRange[layer]=Math.Min(LayerRange[layer],dist*1.05f);
            ApplyLook(c,layer,s,scale);
            return;
        }
        // Refused by the game. V2.4 retried every 3 s forever (5427 refusals); V3 backs off,
        // moves to the next fallback effect and records where the refusal happened.
        r.Fail++;fxFailed++;
        s.Fails++;s.Chain++;
        s.NextTry=now+FxPolicy.BackoffMs(s.Fails);
        if(!c.OnScreen)fxFailOffscreen++;
        if(dist>=60f)
        {   // far refusal = the engine's own distance limit: learn it and stop asking beyond it
            if(dist<150f)fxFailMid++;else fxFailFar++;
            learnedRange[layer]=Math.Max(60f,Math.Min(learnedRange[layer],dist*0.9f));
            return;
        }
        fxFailNear++;
        if(++fxConsecFails>=10)
        {   // circuit breaker: refused right next to the camera = particle system saturated
            fxConsecFails=0;
            fxPauseUntil=now+8000;
            fxBreakerTrips++;
            LogInfo("FX_BREAKER pause=8s active="+fxActive+" quality="+QualityLabel());
            if(governor.Auto && governor.Drop(now)!=0)OnQualityChanged(now,"particle system saturated");
        }
    }

    private void ApplyLook(Cluster c,int layer,FxSlot s,float scale)
    {
        if(Math.Abs(scale-s.Scale)>s.Scale*0.04f)
        {
            s.Scale+=(scale-s.Scale)*0.5f;   // grow/shrink smoothly over a few updates
            Function.Call(Hash.SET_PARTICLE_FX_LOOPED_SCALE,s.Handle,s.Scale);
        }
        if(!IsSmoke[layer])return;
        float shade=StageShade[(int)c.Stage];
        if(Math.Abs(shade-s.Shade)<0.02f)return;
        s.Shade=shade;
        Function.Call(Hash.SET_PARTICLE_FX_LOOPED_COLOUR,s.Handle,shade,shade,shade,false);
        Function.Call(Hash.SET_PARTICLE_FX_LOOPED_ALPHA,s.Handle,StageAlpha[(int)c.Stage]);
    }

    private void UpdateFx(int now)
    {
        if(clusters.Count==0){fxActive=0;lightN=0;return;}
        if(!EnsureAsset("core"))return;
        camPos=Function.Call<Vector3>(Hash.GET_FINAL_RENDERED_CAM_COORD);
        if(now>=nextRangeProbe)
        {   // a learned limit may have been a temporary refusal: probe a little farther every 30 s
            nextRangeProbe=now+30000;
            for(int l=0;l<LayerCount;l++)learnedRange[l]=Math.Min(LayerRange[l],learnedRange[l]*1.1f);
        }

        // 1) Priority: near, on screen, hot. Fires that already show effects keep a bonus so the
        //    budget edge does not flicker.
        fxOrder.Clear();
        for(int i=0;i<clusters.Count;i++)
        {
            Cluster c=clusters[i];
            c.CamDistSq=SqDist(c.Origin,camPos);
            c.OnScreen=Function.Call<bool>(Hash.IS_SPHERE_VISIBLE,c.Origin.X,c.Origin.Y,c.Origin.Z+2f,6f+10f*c.Heat);
            float score=(c.CamDistSq+25f)/(0.4f+c.Heat);
            if(!c.OnScreen)score*=3f;
            if(c.Target!=null)score*=0.8f;
            if(c.Firestorm)score*=0.5f;
            if(c.Fx[LColumn].Handle!=0 || c.Fx[LFlame].Handle!=0)score*=0.7f;
            c.Score=score;
            fxOrder.Add(c);
        }
        fxOrder.Sort(ByScore);

        // 2) Walk the fires best-first, spend the per-layer and global budgets.
        Array.Clear(layerUse,0,LayerCount);
        int total=0,starts=0,startBudget=now>=fxPauseUntil?FxStarts[governor.Level]*(titanFast?5:1):0,evolveBudget=titanFast?24:8;
        int evolveFrom=evolveCursor,slotIndex=0;
        for(int i=0;i<fxOrder.Count;i++)
        {
            Cluster c=fxOrder[i];
            if(c.Target!=null && !c.Target.Exists())continue;   // the cluster job converts it next tick
            bool startable=c.OnScreen || c.CamDistSq<45f*45f;
            for(int l=0;l<LayerCount;l++,slotIndex++)
            {
                FxSlot s=c.Fx[l];
                float want=WantScale(c,l);
                bool within=want>0f && layerUse[l]<layerCap[l] && total<fxTotalCap;
                if(s.Handle!=0)
                {
                    if(!within || c.CamDistSq>LayerRange[l]*LayerRange[l]){FxStop(s);continue;}
                    layerUse[l]++;total++;
                    if(evolveBudget>0 && slotIndex>=evolveFrom)
                    {   // round-robin: check the handle is still alive, then follow stage and heat
                        evolveBudget--;evolveCursor=slotIndex+1;
                        if(!Function.Call<bool>(Hash.DOES_PARTICLE_FX_LOOPED_EXIST,s.Handle))
                        {
                            fxLive.Remove(s.Handle);s.Handle=0;fxLost++;
                            s.NextTry=now+1500;
                            layerUse[l]--;total--;
                            continue;
                        }
                        float target=LayerScale(l)*want;
                        if(l==LFlame || l==LWall)target*=0.94f+(float)rng.NextDouble()*0.12f;   // breathing flames
                        ApplyLook(c,l,s,target);
                    }
                }
                else if(within && startable && c.CamDistSq<learnedRange[l]*learnedRange[l])
                {
                    layerUse[l]++;total++;
                    if(starts<startBudget && now>=s.NextTry)
                    {
                        starts++;
                        FxStart(c,l,s,want,now);
                        if(s.Handle==0){layerUse[l]--;total--;}
                    }
                }
            }
        }
        if(evolveCursor>=slotIndex || evolveBudget>0)evolveCursor=0;
        fxActive=fxLive.Count;

        // 3) Fire light for the nearest fires (drawn every frame by DrawLights).
        int wantLights=lightsEnabled?LightCount[governor.Level]:0;
        int hour=Function.Call<int>(Hash.GET_CLOCK_HOURS);
        if(!apoOn && hour>=8 && hour<17)wantLights=0;   // invisible in full daylight: do not pay for it
        int n=0;
        for(int i=0;i<fxOrder.Count && n<wantLights;i++)
        {
            Cluster c=fxOrder[i];
            if(c.Stage==FireStage.Smolder || c.CamDistSq>130f*130f)continue;
            lightList[n++]=c;
        }
        lightN=n;
    }

    // Flickering orange light on the surroundings. Per-frame native: the list is capped by quality level.
    private void DrawLights(int now)
    {
        float t=now*0.001f;
        for(int i=0;i<lightN;i++)
        {
            Cluster c=lightList[i];
            if(c.Removed)continue;
            float flicker=0.78f+0.14f*(float)Math.Sin(t*11.3f+i*2.1f)+0.08f*(float)Math.Sin(t*27.7f+i);
            Function.Call(Hash.DRAW_LIGHT_WITH_RANGE,c.Origin.X,c.Origin.Y,c.Origin.Z+1.6f+2f*c.Heat,
                255,120+(int)(50f*c.Heat),30,12f+26f*c.Heat,(2.5f+7f*c.Heat)*flicker*lightIntensity);
        }
    }

    private void AppendFxStats(StringBuilder b)
    {
        b.Append("fx[active=").Append(fxActive).Append('/').Append(fxTotalCap)
         .Append(" started=").Append(fxStarted).Append(" refused=").Append(fxFailed)
         .Append(" lost=").Append(fxLost).Append(" stopped=").Append(fxStopped)
         .Append(" breaker=").Append(fxBreakerTrips)
         .Append(" refusedNear/Mid/Far=").Append(fxFailNear).Append('/').Append(fxFailMid).Append('/').Append(fxFailFar)
         .Append(" refusedOffscreen=").Append(fxFailOffscreen).Append(']');
        for(int l=0;l<LayerCount;l++)
            if(learnedRange[l]<LayerRange[l])
                b.Append(" range").Append(LayerNames[l]).Append('=').Append(learnedRange[l].ToString("0",CultureInfo.InvariantCulture)).Append('m');
        foreach(FxRef r in fxRefs.Values)
        {
            if(r.Ok==0 && r.Fail==0)continue;
            b.Append(' ').Append(r.Name).Append('=').Append(r.Ok).Append("ok/").Append(r.Fail).Append("ko");
        }
    }
}
