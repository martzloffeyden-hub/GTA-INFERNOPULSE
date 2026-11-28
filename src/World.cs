// InfernoPulse V3 - world intelligence: burning vehicles, chain reaction, staged vehicle destruction,
// pedestrians and drivers reacting to heat, traffic stop zones and fire brigade dispatch.
using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

public sealed partial class InfernoPulseChaos
{
    private const int MinEvictAgeMs=30000,MaxZones=8;

    private readonly Dictionary<int,int> vehicleCooldowns=new Dictionary<int,int>();
    private readonly Dictionary<int,int> pedMemo=new Dictionary<int,int>();      // ped handle -> do not task again before
    private readonly Dictionary<int,int> gawkUntil=new Dictionary<int,int>();    // filming bystanders -> release time
    private readonly List<int> scratchKeys=new List<int>();
    private bool detectBurningVehicles,vehicleChainReaction,protectPlayerVehicle,vehicleDamage,vehicleExplosionsOn;
    private bool occupantsBail,pedsReact,gawkers,trafficZones,dispatchFire;
    private float vehicleIgnitionDistance,trafficZoneSpeed;
    private int maxIncidents,worldCursor;
    private int detectedCars,evictions,handovers,refused,nativeDetections,damagedFireDetections,vehicleExplosions,pedsFled,
        gawkersStarted,zoneCount,incidentCount,bigEvents;

    private void ReadWorldConfig(ScriptSettings c)
    {
        detectBurningVehicles=c.GetValue("Vehicles","DetectBurningVehicles",true);
        vehicleChainReaction=c.GetValue("Vehicles","ChainReaction",true);
        protectPlayerVehicle=c.GetValue("Vehicles","ProtectPlayerVehicle",true);
        vehicleIgnitionDistance=Limit(GetFloat(c,"Vehicles","CatchFireNearFlamesMeters",8.5f),3f,28f);
        vehicleDamage=c.GetValue("Vehicles","StagedDamage",true);
        vehicleExplosionsOn=c.GetValue("Vehicles","Explosions",true);
        occupantsBail=c.GetValue("World","OccupantsBailOut",true);
        pedsReact=c.GetValue("World","PedsFlee",true);
        gawkers=c.GetValue("World","Bystanders",true);
        trafficZones=c.GetValue("World","TrafficStopZones",true);
        trafficZoneSpeed=Limit(GetFloat(c,"World","TrafficZoneSpeed",0f),0f,10f);
        dispatchFire=c.GetValue("World","FireBrigadeDispatch",true);
        maxIncidents=Limit(c.GetValue("World","MaxFireBrigadeCalls",2),0,4);
    }

    private bool IsCoolingDown(int handle,int now)
    {
        int until;
        return vehicleCooldowns.TryGetValue(handle,out until) && now<until;
    }

    private bool HasVehicleCluster(int handle)
    {
        for(int i=0;i<clusters.Count;i++)
            if(clusters[i].TargetHandle==handle)return true;
        return false;
    }

    private void Prune(Dictionary<int,int> map,int now)
    {
        if(map.Count<48)return;
        scratchKeys.Clear();
        foreach(KeyValuePair<int,int> pair in map)
            if(pair.Value<=now)scratchKeys.Add(pair.Key);
        for(int i=0;i<scratchKeys.Count;i++)map.Remove(scratchKeys[i]);
    }

    private static void GetVehicleSize(Vehicle vehicle,out float halfWidth,out float halfLength)
    {
        halfWidth=1.25f;halfLength=3f;
        try
        {
            using(OutputArgument min=new OutputArgument())
            using(OutputArgument max=new OutputArgument())
            {
                Function.Call(Hash.GET_MODEL_DIMENSIONS,vehicle.Model.Hash,min,max);
                Vector3 a=min.GetResult<Vector3>(),b=max.GetResult<Vector3>();
                float width=Math.Abs(b.X-a.X)*0.5f;
                float length=Math.Abs(b.Y-a.Y)*0.5f;
                if(width>0.5f && width<8f)halfWidth=Limit(width*0.88f,1f,5f);
                if(length>1f && length<28f)halfLength=Limit(length*0.85f,2.3f,15f);
            }
        }
        catch{}
    }

    private bool IsVehicleOnFire(Vehicle v)
    {
        if(Function.Call<bool>(Hash.IS_ENTITY_ON_FIRE,v.Handle))
        {
            nativeDetections++;
            return true;
        }
        // Some vehicle fire visuals continue after the native 'entity fire' cleared.
        // Require actual fire proximity AND heavy engine damage.
        if(v.EngineHealth>500f)return false;
        float width,length;
        GetVehicleSize(v,out width,out length);
        if(FireCount(v.Position,Limit(length*0.65f+1.7f,3f,10f))==0)return false;
        damagedFireDetections++;
        return true;
    }

    // V2.4 always made room by evicting the oldest fire: 2027 evictions in one session, the main
    // source of stutter. V3 refuses instead, unless an old and much farther fire can be replaced.
    // In APOCALYPSE 30% of the fire slots stay free for spot fires and fire rain.
    private int VehicleClusterCap(){return apoOn?(int)(EffClusters()*0.7f):EffClusters();}

    private bool AdmitVehicle(Vehicle v,int now)
    {
        if(MakeRoom(v.Position,now,VehicleClusterCap(),false))return true;
        vehicleCooldowns[v.Handle]=now+6000;   // do not re-examine this car on every scan
        refused++;
        return false;
    }

    // True when a new fire at 'position' may be created, replacing an old far one if the scene is full.
    private bool MakeRoom(Vector3 position,int now,int clusterCap,bool spentOnly)
    {
        if(clusters.Count<clusterCap && CountNodes()<=EffNodes()-6)return true;
        // 1) Hand-over: a burned-out fire (smolder, or decay that has cooled) gives its slot to a new one.
        //    This is what lets a fire front travel along a street instead of dying in one generation.
        Cluster spent=null;
        for(int i=0;i<clusters.Count;i++)
        {
            Cluster c=clusters[i];
            if(c.Stage!=FireStage.Smolder && (c.Stage!=FireStage.Decay || c.Heat>=0.6f))continue;
            if(spent==null || c.Heat<spent.Heat)spent=c;
        }
        if(spent!=null)
        {
            if(spent.TargetHandle!=0)vehicleCooldowns[spent.TargetHandle]=now+90000;
            DisposeCluster(spent);
            clusters.Remove(spent);
            handovers++;
            return clusters.Count<clusterCap && CountNodes()<=EffNodes()-6;
        }
        if(spentOnly)return false;
        // 2) Otherwise only an old fire that is much farther than the candidate may be replaced.
        Cluster victim=null;
        float worst=0f;
        for(int i=0;i<clusters.Count;i++)
        {
            Cluster c=clusters[i];
            float d=SqDist(c.Origin,playerPos);
            if(c.Target==null)d*=1.5f;                  // ground patches go first
            if(c.Stage>=FireStage.Decay)d*=4f;          // dying fires go first
            if(d>worst){worst=d;victim=c;}
        }
        if(victim==null || !Admission.ShouldEvict(SqDist(position,playerPos),worst,now-victim.CreatedAt,MinEvictAgeMs))return false;
        if(victim.TargetHandle!=0)vehicleCooldowns[victim.TargetHandle]=now+60000;
        DisposeCluster(victim);
        clusters.Remove(victim);
        evictions++;
        return clusters.Count<clusterCap && CountNodes()<=EffNodes()-6;
    }

    private Cluster NewVehicleCluster(Vehicle v,int now,bool capacityChecked)
    {
        if(!capacityChecked && !AdmitVehicle(v,now))return null;
        Cluster c=new Cluster{Target=v,TargetHandle=v.Handle,Origin=v.Position,CreatedAt=now,
            ExpiresAt=now+lifeMs,NextGrow=now+(titanFast?95:450),StillSince=now,Heat=titanFast?0.6f:0f};
        c.LastTrail=c.Origin;
        GetVehicleSize(v,out c.HalfWidth,out c.HalfLength);
        c.Big=c.HalfLength>4.2f;   // buses, trucks: they also get the flame wall layer
        clusters.Add(c);
        if(v.Speed>2.5f)c.Mobile=true;
        else
        {
            AddBodyFlame(c,now);
            AddBodyFlame(c,now);
            Add(c,AdjustToGround(c.Origin,c.Origin.Z),now);
            if(c.Flames.Count==0){clusters.Remove(c);return null;}
        }
        spawnedClusters++;
        if(sceneOn)sceneOwned.Add(c); // track every newly created vehicle cluster during STORY
        detectedCars++;
        activity=true;
        if(occupantsBail)BailOut(v,now);
        MaybeFunny(now,"~r~InfernoPulse V3 :~w~ vehicle on fire!");
        return c;
    }

    private void BailOut(Vehicle v,int now)
    {
        foreach(Ped p in v.Occupants)
        {
            if(p==null || !p.Exists() || p.IsPlayer)continue;
            if(Function.Call<bool>(Hash.IS_ENTITY_A_MISSION_ENTITY,p.Handle))continue;
            Function.Call(Hash.TASK_LEAVE_VEHICLE,p.Handle,v.Handle,4160);   // 4160 = jump out
            pedMemo[p.Handle]=now+1500;
        }
    }

    // Heat reach of a fire: hotter fires ignite vehicles from farther away.
    private bool HeatReaches(Vector3 p)
    {
        for(int i=0;i<clusters.Count;i++)
        {
            Cluster c=clusters[i];
            // growing and raging fires ignite their surroundings; so does a dying one while it is still hot
            if(c.Stage!=FireStage.Growth && c.Stage!=FireStage.Inferno && (c.Stage!=FireStage.Decay || c.Heat<0.35f))continue;
            float reach=c.Radius+vehicleIgnitionDistance*(0.5f+c.Heat)*(apoOn?1.3f:1f);
            if(SqDist(p,c.Origin)<reach*reach)return true;
        }
        return false;
    }

    private void ScanVehicles(int now)
    {
        if(!detectBurningVehicles && !vehicleChainReaction)return;
        Prune(vehicleCooldowns,now);
        bool wide=Intense;
        // Wide modes: every vehicle in the game's currently loaded entity pool.
        Vehicle[] vehicles=wide?World.GetAllVehicles():World.GetNearbyVehicles(playerPos,caps.VehicleScan);
        int limit=Math.Min(vehicles.Length,wide?2500:135);
        Vehicle mine=player.CurrentVehicle;
        int mineHandle=protectPlayerVehicle && mine!=null?mine.Handle:0;

        // Pass 1: vehicles the game itself set on fire.
        if(detectBurningVehicles)
        {
            for(int i=0;i<limit;i++)
            {
                Vehicle v=vehicles[i];
                if(v==null)continue;
                int h=v.Handle;
                if(h==mineHandle || HasVehicleCluster(h) || IsCoolingDown(h,now))continue;
                if(IsVehicleOnFire(v))NewVehicleCluster(v,now,false);
            }
        }

        // Pass 2: chain reaction, driven by the heat of the fires. It never evicts a living fire
        // (the V2.4 churn): when the scene is full it only takes the slot of a burned-out one.
        if(!vehicleChainReaction)return;
        int ignited=0,maxIgnite=titanFast?(apoOn?10:(chaosMode?7:4)):(apoOn?3:(chaosMode?2:1)),vehicleCap=VehicleClusterCap();
        for(int i=0;i<limit && ignited<maxIgnite;i++)
        {
            Vehicle v=vehicles[i];
            if(v==null)continue;
            int h=v.Handle;
            if(h==mineHandle || HasVehicleCluster(h) || IsCoolingDown(h,now))continue;
            Vector3 at=v.Position;
            if(!HeatReaches(at) || v.IsDead)continue;   // a burned or exploded wreck does not catch fire again
            if(!MakeRoom(at,now,vehicleCap,true))break;
            Function.Call<int>(Hash.START_ENTITY_FIRE,h);
            if(NewVehicleCluster(v,now,true)!=null)ignited++;
        }
    }

    // A burning vehicle falls apart in steps: tyres and alarm, then glass and bonnet, then the tank.
    private void VehicleStageEvents(Cluster c,int now)
    {
        if(!vehicleDamage || c.Stage<FireStage.Growth || c.Stage>FireStage.Decay)return;
        Vehicle v=c.Target;
        int h=c.TargetHandle;
        if(!c.TyresDone)
        {
            c.TyresDone=true;
            Function.Call(Hash.SET_VEHICLE_TYRE_BURST,h,rng.Next(2),false,1000f);        // a front tyre
            Function.Call(Hash.SET_VEHICLE_TYRE_BURST,h,4+rng.Next(2),false,1000f);      // a rear tyre
            Function.Call(Hash.SET_VEHICLE_ALARM,h,true);
            Function.Call(Hash.START_VEHICLE_ALARM,h);
        }
        if(c.Stage!=FireStage.Inferno)return;
        if(!c.BodyDone)
        {
            c.BodyDone=true;
            for(int w=0;w<4;w++)Function.Call(Hash.SMASH_VEHICLE_WINDOW,h,w);
            Function.Call(Hash.SET_VEHICLE_DOOR_OPEN,h,4,false,false);                    // bonnet
            int wait=titanFast?(apoOn?rng.Next(3000,6500):(chaosMode?rng.Next(4500,9500):rng.Next(7000,13500))):(apoOn?rng.Next(8000,20000):(chaosMode?rng.Next(15000,30000):rng.Next(25000,45000)));
            c.ExplodeAt=now+wait;
        }
        if(!vehicleExplosionsOn || c.Exploded || now<c.ExplodeAt)return;
        c.Exploded=true;
        Vehicle mine=player.CurrentVehicle;
        if(v.IsDead || (mine!=null && mine.Handle==h))return;   // already blown up by the game / player climbed in
        v.Explode();
        vehicleExplosions++;
        OnBigEvent(c.Origin,c,now,true);
    }

    // Explosions and firestorms feed the fires around them and give the camera something to react to.
    private void OnBigEvent(Vector3 pos,Cluster source,int now,bool explosion)
    {
        bigEvents++;
        for(int i=0;i<clusters.Count;i++)
        {
            Cluster o=clusters[i];
            if(o!=source && o.Stage<=FireStage.Inferno && SqDist(o.Origin,pos)<(titanFast?55f*55f:28f*28f))o.Heat=Math.Min(1f,o.Heat+(titanFast?0.38f:0.15f));
        }
        if(directorOn){DirectorOnEvent(source,now);return;}
        float d2=SqDist(pos,playerPos);
        if(cameraShake && d2<70f*70f)
            Function.Call(Hash.SHAKE_GAMEPLAY_CAM,explosion?"MEDIUM_EXPLOSION_SHAKE":"SMALL_EXPLOSION_SHAKE",0.15f+0.35f*(1f-d2/4900f));
    }

    private void ReleaseWorld(Cluster c)
    {
        // Released even after a savegame load: a leaked zero-speed zone would freeze traffic there
        // for the rest of the session, which is worse than removing an id that no longer exists.
        if(c.HasZone)
        {
            c.HasZone=false;zoneCount--;
            try{Function.Call(Hash.REMOVE_ROAD_NODE_SPEED_ZONE,c.Zone);}catch{}
        }
        if(c.HasIncident)
        {
            c.HasIncident=false;incidentCount--;
            try{Function.Call(Hash.DELETE_INCIDENT,c.Incident);}catch{}
        }
    }

    private void ReleaseGawker(int handle)
    {
        if(staleHandles)return;
        if(Function.Call<bool>(Hash.DOES_ENTITY_EXIST,handle) && !Function.Call<bool>(Hash.IS_PED_FLEEING,handle))
            Function.Call(Hash.CLEAR_PED_TASKS,handle);
    }

    private void WorldCleanup()
    {
        foreach(int handle in gawkUntil.Keys)
        {
            try{ReleaseGawker(handle);}catch{}
        }
        gawkUntil.Clear();
        pedMemo.Clear();
        vehicleCooldowns.Clear();
        zoneCount=0;incidentCount=0;
    }

    // One fire per run (round-robin): traffic zone, fire brigade, then the people around it.
    private void WorldReact(int now)
    {
        Prune(pedMemo,now);
        if(gawkUntil.Count>0)
        {
            scratchKeys.Clear();
            foreach(KeyValuePair<int,int> pair in gawkUntil)
                if(pair.Value<=now)scratchKeys.Add(pair.Key);
            for(int i=0;i<scratchKeys.Count;i++){ReleaseGawker(scratchKeys[i]);gawkUntil.Remove(scratchKeys[i]);}
        }
        if(clusters.Count==0)return;
        Cluster c=null;
        for(int tries=0;tries<clusters.Count;tries++)
        {
            Cluster candidate=clusters[worldCursor++%clusters.Count];
            if(candidate.Stage==FireStage.Ignition || SqDist(candidate.Origin,playerPos)>160f*160f)continue;
            c=candidate;
            break;
        }
        if(c==null)return;
        bool burning=c.Stage==FireStage.Growth || c.Stage==FireStage.Inferno;

        if(c.HasZone && (!burning || c.Mobile))ReleaseWorld(c);
        if(trafficZones && burning && !c.Mobile && !c.HasZone && zoneCount<MaxZones)
        {   // oncoming AI traffic stops before the fire instead of driving into it
            c.Zone=Function.Call<int>(Hash.ADD_ROAD_NODE_SPEED_ZONE,c.Origin.X,c.Origin.Y,c.Origin.Z,
                c.Radius+14f+10f*c.Heat,trafficZoneSpeed,false);
            c.HasZone=true;zoneCount++;
        }
        if(dispatchFire && c.Stage==FireStage.Inferno && !c.HasIncident && incidentCount<maxIncidents)
        {   // 3 = fire department; the game sends real fire trucks
            using(OutputArgument id=new OutputArgument())
            {
                if(Function.Call<bool>(Hash.CREATE_INCIDENT,3,c.Origin.X,c.Origin.Y,c.Origin.Z,2,30f,id,0,0))
                {
                    c.Incident=id.GetResult<int>();
                    c.HasIncident=true;incidentCount++;
                }
            }
        }
        if(!pedsReact || c.Stage==FireStage.Smolder)return;

        float reach=c.Radius+16f+34f*c.Heat;
        float fleeSq=reach*0.62f*reach*0.62f,abandonSq=reach*0.4f*reach*0.4f;
        int budget=PedBudget[governor.Level];
        Ped[] peds=World.GetNearbyPeds(c.Origin,reach);
        for(int i=0;i<peds.Length && budget>0;i++)
        {
            Ped p=peds[i];
            if(p==null)continue;
            int h=p.Handle;
            int until;
            if(pedMemo.TryGetValue(h,out until) && now<until)continue;
            pedMemo[h]=now+12000;
            int type=Function.Call<int>(Hash.GET_PED_TYPE,h);
            // skip players (0-3), cops 6, medics 20, firemen 21, swat 27, animals 28, army 29
            if(type<=3 || type==6 || type==20 || type==21 || type>=27)continue;
            // mission peds and peds spawned/kept by other mods are never touched
            if(p.IsDead || Function.Call<bool>(Hash.IS_ENTITY_A_MISSION_ENTITY,h))continue;
            float d2=SqDist(p.Position,c.Origin);
            if(Function.Call<bool>(Hash.IS_PED_IN_ANY_VEHICLE,h,false))
            {
                int veh=Function.Call<int>(Hash.GET_VEHICLE_PED_IS_IN,h,false);
                if(Function.Call<int>(Hash.GET_PED_IN_VEHICLE_SEAT,veh,-1,0)!=h)continue;   // drivers decide
                if(d2<abandonSq)
                {   // too close: abandon the car and run (handled as a pedestrian on the next visit)
                    Function.Call(Hash.TASK_LEAVE_VEHICLE,h,veh,4160);
                    pedMemo[h]=now+2000;
                }
                else if(d2<fleeSq)Function.Call(Hash.TASK_SMART_FLEE_COORD,h,c.Origin.X,c.Origin.Y,c.Origin.Z,120f,15000,false,false);
                else continue;
                pedsFled++;budget--;
            }
            else if(d2<fleeSq)
            {
                gawkUntil.Remove(h);
                if(Function.Call<bool>(Hash.IS_PED_FLEEING,h))continue;
                Function.Call(Hash.TASK_SMART_FLEE_COORD,h,c.Origin.X,c.Origin.Y,c.Origin.Z,90f,15000,false,false);
                pedsFled++;budget--;
            }
            else if(gawkers && burning && gawkUntil.Count<12 && rng.Next(100)<30 && !gawkUntil.ContainsKey(h))
            {   // at a safe distance some people stop, turn to the fire and film it
                using(OutputArgument seq=new OutputArgument())
                {
                    Function.Call(Hash.OPEN_SEQUENCE_TASK,seq);
                    int s=seq.GetResult<int>();
                    Function.Call(Hash.TASK_TURN_PED_TO_FACE_COORD,0,c.Origin.X,c.Origin.Y,c.Origin.Z,1500);
                    Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE,0,"WORLD_HUMAN_MOBILE_FILM_SHOCKING",0,true);
                    Function.Call(Hash.CLOSE_SEQUENCE_TASK,s);
                    Function.Call(Hash.TASK_PERFORM_SEQUENCE,h,s);
                    Function.Call(Hash.CLEAR_SEQUENCE_TASK,seq);
                }
                gawkUntil[h]=now+rng.Next(14000,26000);
                pedMemo[h]=now+30000;
                gawkersStarted++;budget--;
            }
        }
    }

    // Shift+J: demo, sets nearby vehicles on fire (kept from V2.4).
    private void DemoVehicles(int now)
    {
        int count=0;
        Vehicle mine=player.CurrentVehicle;
        foreach(Vehicle v in World.GetNearbyVehicles(playerPos,45f))
        {
            if(v==null || !v.Exists())continue;
            if(protectPlayerVehicle && mine!=null && v.Handle==mine.Handle)continue;
            if(HasVehicleCluster(v.Handle))continue;
            if(clusters.Count>=EffClusters() || CountNodes()>=EffNodes()-8)break;
            Function.Call<int>(Hash.START_ENTITY_FIRE,v.Handle);
            if(NewVehicleCluster(v,now,true)!=null)count++;
            if(count>=7)break;
        }
        Message(count==0?"~y~No vehicle to set on fire nearby (or scene full).":
            "~r~GTA BARBECUE MODE:~w~ "+count+" vehicles on fire!");
    }
}
