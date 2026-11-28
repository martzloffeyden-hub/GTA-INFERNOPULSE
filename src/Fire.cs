// InfernoPulse V3 - fire engine: clusters of native script fires that live through five stages
// (ignition, growth, inferno, decay, smolder). Stage and heat drive spread, PTFX layers and world reactions.
using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

public sealed partial class InfernoPulseChaos
{
    private sealed class Flame
    {
        public Vector3 Pos;
        public int Handle,NextCheck;
        public bool Attached,Trail;
    }

    private sealed class Cluster
    {
        public Vector3 Origin,LastTrail;
        public Vehicle Target;
        public int TargetHandle,CreatedAt,ExpiresAt,NextGrow,StillSince,ExplodeAt,AttachedSlots,Zone,Incident;
        public float Heat,Radius,HalfWidth,HalfLength,CamDistSq,Score;
        public FireStage Stage;
        public bool Mobile,Big,Firestorm,Extended,Exploded,Removed,OnScreen,HasZone,HasIncident,TyresDone,BodyDone;
        public readonly List<Flame> Flames=new List<Flame>();
        public readonly FxSlot[] Fx=new FxSlot[LayerCount];
        public Cluster(){for(int i=0;i<LayerCount;i++)Fx[i]=new FxSlot();}
    }

    private const float RenewRange=260f;   // beyond this, flames are invisible: only PTFX are kept alive
    private static readonly float[] BodyX={-1f,1f,-1f,1f,1f,-1f},BodyY={1f,-1f,0f,0f,1f,-1f};

    private readonly List<Cluster> clusters=new List<Cluster>();
    private bool smartRenew,windSpread,firestormMerge,titanFast;
    private int lifeMs,decayMs,spreadDelayMs,refreshDelayMs,spreadChance,childFlames;
    private float spreadStep,maxRadius,heatRise,heatFall,rain,windSpeed;
    private Vector3 wind;
    private int renewCursor,lastClusterUpdate,nextMergeCheck,nextFunnyMessage;
    private int spawnedClusters,relights,relightFailures,aliveChecks,burnedOut,flameRefused,trailFlames,firestormCount;

    private void ReadFireConfig(ScriptSettings c)
    {
        lifeMs=Limit(c.GetValue("Inferno","LifetimeSeconds",240),30,900)*1000;
        titanFast=c.GetValue("Inferno","TitanFastSpread",false);
        decayMs=Math.Min(45000,lifeMs/4);
        spreadDelayMs=Limit(c.GetValue("Inferno","GrowIntervalMs",1000),90,12000);
        refreshDelayMs=Limit(c.GetValue("Inferno","RenewIntervalMs",5200),2600,20000);
        spreadChance=Limit(c.GetValue("Inferno","SpreadChancePercent",96),0,100);
        spreadStep=Limit(GetFloat(c,"Inferno","SpreadStepMeters",6f),2f,36f);
        maxRadius=Limit(GetFloat(c,"Inferno","MaxSpreadRadiusMeters",46f),8f,340f);
        childFlames=Limit(c.GetValue("Inferno","FireChildren",6),0,8);
        smartRenew=c.GetValue("Inferno","SmartRenew",true);
        heatRise=Limit(GetFloat(c,"Inferno","HeatRisePerSecond",0.035f),0.005f,0.5f);
        heatFall=Limit(GetFloat(c,"Inferno","HeatFallPerSecond",0.03f),0.005f,0.5f);
        windSpread=c.GetValue("Inferno","WindDrivenSpread",true);
        firestormMerge=c.GetValue("Inferno","FirestormMerge",true);
        realisticFire=c.GetValue("Wildfire","Realistic",true);
    }

    private static int FireCount(Vector3 point,float radius)
    {
        return Function.Call<int>(Hash.GET_NUMBER_OF_FIRES_IN_RANGE,point.X,point.Y,point.Z,radius);
    }

    // The only place that creates a native fire (BUILD_AND_CHECK.ps1 enforces it).
    private int StartFlame(Vector3 v)
    {
        int kids=Math.Min(ChildCap[governor.Level],Math.Min(8,childFlames+(chaosMode?1:0)));
        return Function.Call<int>(Hash.START_SCRIPT_FIRE,v.X,v.Y,v.Z,kids,false);
    }

    private static void RemoveFire(int handle)
    {
        if(handle<0 || staleHandles)return;
        try{Function.Call(Hash.REMOVE_SCRIPT_FIRE,handle);}catch{}
    }

    private static bool GroundAt(Vector3 p,float referenceZ,float tolerance,out Vector3 ground)
    {
        ground=p;
        using(OutputArgument z=new OutputArgument())
        {
            if(!Function.Call<bool>(Hash.GET_GROUND_Z_FOR_3D_COORD,p.X,p.Y,referenceZ+tolerance+11f,z,false,false))return false;
            float height=z.GetResult<float>();
            if(Math.Abs(height-referenceZ)>tolerance)return false;
            ground=new Vector3(p.X,p.Y,height+0.12f);
            return true;
        }
    }

    private static Vector3 AdjustToGround(Vector3 p,float fallbackZ)
    {
        Vector3 g;
        return GroundAt(p,fallbackZ,6f,out g)?g:new Vector3(p.X,p.Y,fallbackZ);
    }

    private int CountNodes()
    {
        int n=0;
        for(int i=0;i<clusters.Count;i++)n+=clusters[i].Flames.Count;
        return n;
    }

    private int GroundClusters()
    {
        int n=0;
        for(int i=0;i<clusters.Count;i++)if(clusters[i].Target==null)n++;
        return n;
    }

    private bool CanAdd(Cluster c)
    {
        int perCluster=c.Target==null?caps.NodesPerGround:caps.NodesPerCluster;
        return c.Flames.Count<perCluster && CountNodes()<EffNodes();
    }

    private Flame Add(Cluster c,Vector3 p,int now)
    {
        if(!CanAdd(c))return null;
        int handle=StartFlame(p);
        if(handle<0){flameRefused++;return null;}
        Flame f=new Flame{Pos=p,Handle=handle,NextCheck=now+(smartRenew?2500:refreshDelayMs)};
        c.Flames.Add(f);
        if(!c.Mobile)
        {
            float d=FlatSqDist(p,c.Origin);
            if(d>c.Radius*c.Radius)c.Radius=Math.Min(maxRadius,(float)Math.Sqrt(d));
        }
        return f;
    }

    private void DisposeCluster(Cluster c)
    {
        c.Removed=true;
        FxStopAll(c);
        for(int i=0;i<c.Flames.Count;i++)RemoveFire(c.Flames[i].Handle);
        c.Flames.Clear();
        ReleaseWorld(c);
    }

    private void ClearAll()
    {
        for(int i=0;i<clusters.Count;i++)DisposeCluster(clusters[i]);
        clusters.Clear();
        lightN=0;
    }

    private bool AnyFlameNear(Vector3 point,float distance)
    {
        float d=distance*distance;
        for(int i=0;i<clusters.Count;i++)
        {
            List<Flame> flames=clusters[i].Flames;
            for(int j=0;j<flames.Count;j++)
                if(SqDist(point,flames[j].Pos)<d)return true;
        }
        return false;
    }

    // Counts the area a fire already covers, so its own child flames are not re-detected as a new fire.
    private bool AnyClusterNear(Vector3 point,float distance)
    {
        for(int i=0;i<clusters.Count;i++)
        {
            float reach=distance+clusters[i].Radius;
            if(SqDist(point,clusters[i].Origin)<reach*reach)return true;
        }
        return false;
    }

    private void MaybeFunny(int now,string message)
    {
        if(!notifications || now<nextFunnyMessage)return;
        nextFunnyMessage=now+14500;
        Message(message);
    }

    // V2.4 lit 5 fires at once; V3 starts small (3) and lets the stage machine grow it.
    private Cluster NewGroundCluster(Vector3 position,int now,bool force)
    {
        if(force)MakeRoom(position,now,EffClusters(),false);   // demo, spot fires, fire rain: may replace a spent or far fire
        if((!force && GroundClusters()>=caps.GroundClusters) || clusters.Count>=EffClusters() ||
           CountNodes()>=EffNodes()-(force?4:caps.VehicleReserve) ||
           AnyClusterNear(position,14f) || AnyFlameNear(position,6f))
            return null;
        Cluster c=new Cluster{Origin=position,CreatedAt=now,ExpiresAt=now+lifeMs,NextGrow=now+(titanFast?75:400),Heat=titanFast?0.58f:0f};
        clusters.Add(c);
        Add(c,position,now);
        double start=rng.NextDouble()*Math.PI*2;
        for(int i=0;i<(titanFast?10:2);i++)
        {
            double angle=start+(Math.PI*2*i)/(titanFast?10:2);
            float radius=2.4f+(float)rng.NextDouble()*2.3f;
            Vector3 pt=position+new Vector3((float)Math.Cos(angle)*radius,(float)Math.Sin(angle)*radius,0f);
            Add(c,AdjustToGround(pt,position.Z),now);
        }
        if(c.Flames.Count==0){clusters.Remove(c);return null;}
        spawnedClusters++;
        if(sceneOn)sceneOwned.Add(c); // includes secondary fires spawned while STORY is active
        activity=true;
        return c;
    }

    // Body panels catch fire one after the other (2 at ignition, up to 6).
    private void AddBodyFlame(Cluster c,int now)
    {
        int i=c.AttachedSlots++;
        Vector3 at=c.Target.GetOffsetPosition(new Vector3(BodyX[i]*c.HalfWidth*0.48f,BodyY[i]*c.HalfLength*0.82f,0.28f));
        Flame f=Add(c,at,now);
        if(f!=null)f.Attached=true;
    }

    // V2.4 deleted and recreated 6 native fires every 1.35 s to chase a moving vehicle.
    // V3: a moving vehicle keeps its entity fire + attached PTFX and drops a trail of fire behind it;
    // body flames come back once it has stopped.
    private void FollowVehicle(Cluster c,int now)
    {
        Vehicle v=c.Target;
        if(v==null)return;
        if(!v.Exists())
        {   // vehicle despawned: keep burning as a ground fire; attached PTFX died with the entity
            c.Target=null;c.TargetHandle=0;c.Mobile=false;
            FxStopAll(c);
            for(int i=0;i<c.Flames.Count;i++)c.Flames[i].Attached=false;
            return;
        }
        c.Origin=v.Position;
        if(v.Speed>2.5f)
        {
            c.StillSince=now;
            if(!c.Mobile)
            {
                c.Mobile=true;c.AttachedSlots=0;
                for(int i=c.Flames.Count-1;i>=0;i--)
                {
                    if(!c.Flames[i].Attached)continue;
                    RemoveFire(c.Flames[i].Handle);
                    c.Flames.RemoveAt(i);
                }
            }
            if(SqDist(c.Origin,c.LastTrail)>7f*7f)
            {
                c.LastTrail=c.Origin;
                Flame f=Add(c,AdjustToGround(c.Origin,c.Origin.Z),now);
                if(f!=null){f.Trail=true;trailFlames++;}
            }
        }
        else if(c.Mobile && now-c.StillSince>1500)
        {
            c.Mobile=false;
            AddBodyFlame(c,now);
            AddBodyFlame(c,now);
        }
    }

    private void StepHeat(Cluster c,int now,float dt)
    {
        bool declining=c.ExpiresAt-now<decayMs;
        float target;
        if(declining)target=0.08f;
        else if(c.Mobile)target=0.6f;
        else if(c.Flames.Count==0)target=0.1f;   // put out (rain, firefighters) and not relit yet
        else
        {
            int cap=c.Target==null?caps.NodesPerGround:caps.NodesPerCluster;
            target=0.35f+0.65f*Math.Min(1f,c.Flames.Count/(cap*0.6f));
            if(c.Target!=null)target+=0.15f;
            if(c.Firestorm)target+=0.2f;
            if(apoOn)target+=0.08f*apoPhase;
            target-=rain*0.45f;
        }
        c.Heat=StageModel.HeatStep(c.Heat,Limit(target,0f,1f),dt,heatRise*(apoOn?1.5f:1f),heatFall);
        FireStage next=StageModel.Next(c.Stage,c.Heat,declining);
        if(next==c.Stage)return;
        c.Stage=next;
        if(next==FireStage.Inferno)MaybeFunny(now,"~r~InfernoPulse :~w~ widespread blaze!");
        if(next!=FireStage.Inferno)c.Firestorm=false;
        if(next==FireStage.Smolder)
        {   // burned out: embers and grey smoke only, no more damaging fire
            for(int i=0;i<c.Flames.Count;i++)RemoveFire(c.Flames[i].Handle);
            burnedOut+=c.Flames.Count;
            c.Flames.Clear();
            // Child fires spawned by the game would otherwise be re-detected and restart the cycle forever.
            if(c.Target==null)
                Function.Call(Hash.STOP_FIRE_IN_RANGE,c.Origin.X,c.Origin.Y,c.Origin.Z,Math.Max(6f,c.Radius+3f));
        }
    }

    private void GrowCluster(Cluster c,int now)
    {
        if(now<c.NextGrow)return;
        float pace=c.Stage==FireStage.Ignition?0.55f:(c.Stage==FireStage.Inferno?1.25f:1f);
        c.NextGrow=now+(int)(spreadDelayMs/pace)+rng.Next(0,titanFast?30:350);
        if(c.Mobile || !CanAdd(c) || rng.Next(100)>=spreadChance)return;
        // Keep capacity for burning vehicles: large ground fires must not starve the others.
        if(CountNodes()>=EffNodes()-caps.VehicleReserve && (c.Target==null || c.Flames.Count>=12))return;
        if(c.Target!=null && c.AttachedSlots<6 && rng.Next(100)<60){AddBodyFlame(c,now);return;}
        if(c.Flames.Count==0)return;
        if(realisticFire && c.Target==null){GrowWildfire(c,now);return;}
        int grown=0,wanted=titanFast?(c.Stage==FireStage.Inferno?7:4):(c.Stage==FireStage.Inferno?2:1);
        for(int attempt=0;attempt<(titanFast?20:6) && grown<wanted && CanAdd(c);attempt++)
        {
            Flame source=c.Flames[rng.Next(c.Flames.Count)];
            if(attempt<4 && c.Flames.Count>5)
            {   // prefer growing from the outside edge
                for(int j=0;j<3;j++)
                {
                    Flame candidate=c.Flames[rng.Next(c.Flames.Count)];
                    if(FlatSqDist(candidate.Pos,c.Origin)>FlatSqDist(source.Pos,c.Origin))source=candidate;
                }
            }
            float step=spreadStep*(0.5f+(float)rng.NextDouble());
            double angle=rng.NextDouble()*2*Math.PI;
            if(windSpread && windSpeed>1.5f && rng.Next(100)<60)
                angle=Math.Atan2(wind.Y,wind.X)+(rng.NextDouble()-0.5)*1.3;   // downwind cone
            Vector3 point=source.Pos+new Vector3(step*(float)Math.Cos(angle),step*(float)Math.Sin(angle),0f);
            if(FlatSqDist(point,c.Origin)>maxRadius*maxRadius)continue;
            point=AdjustToGround(point,source.Pos.Z);
            if(AnyFlameNear(point,2.4f) || FireCount(point,2.1f)>8)continue;
            if(SqDist(point,playerPos)>caps.Unload*caps.Unload)continue;
            if(Add(c,point,now)!=null)grown++;
        }
    }

    // Two infernos close to each other merge into a firestorm: more heat, longer life, one giant plume.
    private void MergeCheck(int now)
    {
        if(!firestormMerge)return;
        for(int i=0;i<clusters.Count;i++)
        {
            Cluster a=clusters[i];
            if(a.Stage!=FireStage.Inferno)continue;
            for(int j=i+1;j<clusters.Count;j++)
            {
                Cluster b=clusters[j];
                if(b.Stage!=FireStage.Inferno || (a.Firestorm && b.Firestorm))continue;
                float reach=30f+a.Radius+b.Radius;
                if(FlatSqDist(a.Origin,b.Origin)>reach*reach)continue;
                bool born=!a.Firestorm && !b.Firestorm;
                a.Firestorm=b.Firestorm=true;
                if(!a.Extended){a.Extended=true;a.ExpiresAt+=30000;}
                if(!b.Extended){b.Extended=true;b.ExpiresAt+=30000;}
                if(!born)continue;   // a fire joining an existing firestorm is silent
                Vector3 mid=(a.Origin+b.Origin)*0.5f;
                Add(a.Heat>=b.Heat?a:b,AdjustToGround(mid,a.Origin.Z),now);
                firestormCount++;
                LogInfo("FIRESTORM clusters="+i+"+"+j+" dist="+Math.Sqrt(FlatSqDist(a.Origin,b.Origin)).ToString("0"));
                MaybeFunny(now,"~r~FIRESTORM:~w~ two blazes merge!");
                OnBigEvent(mid,a.Heat>=b.Heat?a:b,now,false);
            }
        }
    }

    private void UpdateClusters(int now)
    {
        float dt=Math.Min(1f,(now-lastClusterUpdate)*0.001f);
        lastClusterUpdate=now;
        if(clusters.Count==0)return;
        rain=Function.Call<float>(Hash.GET_RAIN_LEVEL);
        wind=Function.Call<Vector3>(Hash.GET_WIND_DIRECTION);
        windSpeed=Function.Call<float>(Hash.GET_WIND_SPEED);
        float unloadSq=caps.Unload*caps.Unload;
        for(int i=clusters.Count-1;i>=0;i--)
        {
            Cluster c=clusters[i];
            if(now>=c.ExpiresAt || SqDist(playerPos,c.Origin)>unloadSq)
            {
                // a wreck that still smoulders natively must not be adopted again right away
                if(c.TargetHandle!=0)vehicleCooldowns[c.TargetHandle]=now+90000;
                DisposeCluster(c);
                clusters.RemoveAt(i);
                continue;
            }
            FollowVehicle(c,now);
            StepHeat(c,now,dt);
            if(c.Target!=null)VehicleStageEvents(c,now);
            if(c.Stage<=FireStage.Inferno)GrowCluster(c,now);
        }
        if(now>=nextMergeCheck){nextMergeCheck=now+2000;MergeCheck(now);}
    }

    // V2.4 blindly deleted and recreated every native fire every 5.2 s (41 707 recreations in one session).
    // V3 asks the game whether the flame is still burning and only relights the dead ones.
    // SmartRenew=false in the ini restores the V2.4 timer behaviour.
    private void RenewJob(int now)
    {
        int visits=clusters.Count>12?2:1;
        for(int v=0;v<visits && clusters.Count>0;v++)
        {
            Cluster c=clusters[renewCursor++%clusters.Count];
            if(c.Flames.Count==0 || SqDist(c.Origin,playerPos)>RenewRange*RenewRange)continue;
            if(c.Stage==FireStage.Decay)
            {   // a dying fire shrinks from its edge (last flames added) instead of being relit
                for(int k=0;k<3 && c.Flames.Count>1;k++)
                {
                    RemoveFire(c.Flames[c.Flames.Count-1].Handle);
                    c.Flames.RemoveAt(c.Flames.Count-1);
                    burnedOut++;
                }
                continue;
            }
            int budget=caps.Relights;
            for(int i=c.Flames.Count-1;i>=0;i--)
            {
                Flame f=c.Flames[i];
                if(now<f.NextCheck)continue;
                if(smartRenew)
                {
                    aliveChecks++;
                    if(FireCount(f.Pos,1.3f)>0){f.NextCheck=now+2500;continue;}
                }
                if(f.Trail)
                {   // fire trails burn out instead of being relit
                    RemoveFire(f.Handle);
                    c.Flames.RemoveAt(i);
                    burnedOut++;
                    continue;
                }
                if(budget<=0)continue;
                budget--;
                RemoveFire(f.Handle);
                f.Handle=StartFlame(f.Pos);
                f.NextCheck=now+(smartRenew?2500:refreshDelayMs);
                if(f.Handle>=0)relights++;else relightFailures++;
            }
        }
    }

    // Brings the scene back under the current caps (N key, quality downgrade, end of apocalypse).
    private void TrimTo(int now)
    {
        int removed=0;
        while(clusters.Count>EffClusters() || CountNodes()>EffNodes())
        {
            Cluster victim=null;
            foreach(Cluster c in clusters)
            {   // ground patches first, then the fire farthest from the player
                if(victim==null){victim=c;continue;}
                bool cGround=c.Target==null,vGround=victim.Target==null;
                if(cGround!=vGround){if(cGround)victim=c;continue;}
                if(SqDist(c.Origin,playerPos)>SqDist(victim.Origin,playerPos))victim=c;
            }
            if(victim==null)break;
            if(victim.TargetHandle!=0)vehicleCooldowns[victim.TargetHandle]=now+25000;
            DisposeCluster(victim);
            clusters.Remove(victim);
            removed++;
        }
        foreach(Cluster c in clusters)
        {
            int cap=c.Target==null?caps.NodesPerGround:caps.NodesPerCluster;
            while(c.Flames.Count>cap)
            {
                RemoveFire(c.Flames[c.Flames.Count-1].Handle);
                c.Flames.RemoveAt(c.Flames.Count-1);
            }
        }
        if(removed>0)LogInfo("TRIM removedClusters="+removed+" remainingNodes="+CountNodes());
    }

    private static bool FindFire(Vector3 probe,out Vector3 fire)
    {
        fire=Vector3.Zero;
        using(OutputArgument result=new OutputArgument())
        {
            if(!Function.Call<bool>(Hash.GET_CLOSEST_FIRE_POS,result,probe.X,probe.Y,probe.Z))return false;
            fire=result.GetResult<Vector3>();
            return SqDist(probe,fire)<12f*12f;
        }
    }

    // Detects fires started by the game itself (molotov, explosions, petrol) and adopts them.
    private void ScanGroundFires(int now)
    {
        if(!detectOrdinaryFires || clusters.Count>=EffClusters() || GroundClusters()>=caps.GroundClusters ||
           CountNodes()>=EffNodes()-caps.VehicleReserve)return;
        float scanRadius=caps.GroundScan;
        if(FireCount(playerPos,scanRadius)==0)return;
        bool wide=Intense;
        for(int i=0;i<(titanFast?(wide?95:33):(wide?53:17));i++)
        {
            Vector3 probe=playerPos;
            if(i!=0)
            {
                float radius=wide?Math.Min(scanRadius,45f+(i%7)*72f):((i%2==0)?14f:31f);
                double a=(i-1)*Math.PI/8+now*0.00012;
                probe.X+=(float)Math.Cos(a)*radius;
                probe.Y+=(float)Math.Sin(a)*radius;
            }
            if(FireCount(probe,10f)==0)continue;
            Vector3 position;
            if(!FindFire(probe,out position))continue;
            if(SqDist(playerPos,position)>scanRadius*scanRadius)continue;
            if(NewGroundCluster(position,now,false)!=null && GroundClusters()>=caps.GroundClusters)break;
        }
    }

    // Shift+K: demo ground fire in front of the player (kept from V2.4, starts hot so it shows off quickly).
    private void DemoInferno(int now)
    {
        Vector3 ahead=AdjustToGround(player.GetOffsetPosition(new Vector3(0f,12f,0f)),playerPos.Z);
        Cluster c=NewGroundCluster(ahead,now,true);
        if(c==null)
        {
            Message("~y~InfernoPulse: too many active fires, or a blaze is already nearby.");
            return;
        }
        c.Heat=0.5f;
        for(int i=0;i<8 && CanAdd(c);i++)
        {
            double a=(Math.PI*2*i)/8;
            float r=6f+(float)rng.NextDouble()*3.5f;
            Vector3 p=ahead+new Vector3((float)Math.Cos(a)*r,(float)Math.Sin(a)*r,0f);
            if(!AnyFlameNear(p,2.6f))Add(c,AdjustToGround(p,ahead.Z),now);
        }
        Message("~r~INFERNOPULSE V3: ~w~the ground asked for a holiday!");
    }
}
