// InfernoPulse V3 - APOCALYPSE mode: a four-phase escalation on top of the fire engine.
// 1 EMBERS (wind-carried spot fires, darkening sky) -> 2 SPREAD (vehicles ignite, firestorms)
// -> 3 FIRE RAIN (fire falls from the sky) -> 4 APOCALYPSE (city blackout, maximum intensity).
// Everything it changes in the world (weather, sky tint, city lights) is restored by StopApocalypse.
using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

public sealed partial class InfernoPulseChaos
{
    private struct Meteor
    {
        public Vector3 Target;
        public int ImpactAt;
    }

    private static readonly string[] PhaseNames={"","BRAISES","PROPAGATION","FIRE RAIN","APOCALYPSE"};
    // Apocalypse fires live a short, complete life so their reserved slots recycle without evictions.
    private const int ApoFireLifeMs=100000;
    private readonly List<Meteor> meteors=new List<Meteor>();
    private bool apoAllowed,apoOn,apoWeather,apoTint,apoBlackout,apoMeteors;
    private bool apoWeatherOn,apoTintOn,apoBlackoutOn,rocketRequested;
    private int apoStart,apoPhase,apoPhaseMs,apoNextSpot,apoNextMeteor,meteorExplosionType,weatherReleaseAt,rocketHash;
    private int spotFires,meteorCount;
    private float apoSafeRadius,apoTintMax,apoTintStrength;
    private string apoTintName;
    private Weather apoPrevWeather;

    private void ReadApocalypseConfig(ScriptSettings c)
    {
        apoAllowed=c.GetValue("Apocalypse","Enabled",true);
        apoPhaseMs=Limit(c.GetValue("Apocalypse","PhaseSeconds",60),15,600)*1000;
        apoSafeRadius=Limit(GetFloat(c,"Apocalypse","PlayerSafeRadiusMeters",18f),8f,60f);
        apoWeather=c.GetValue("Apocalypse","DarkSky",true);
        apoTint=c.GetValue("Apocalypse","SkyTint",true);
        apoTintName=c.GetValue("Apocalypse","SkyTintModifier","REDMIST");
        apoTintMax=Limit(GetFloat(c,"Apocalypse","SkyTintStrength",0.55f),0f,1f);
        apoBlackout=c.GetValue("Apocalypse","Blackout",true);
        apoMeteors=c.GetValue("Apocalypse","FireRain",true);
        meteorExplosionType=Limit(c.GetValue("Apocalypse","FireRainExplosionType",9),0,40);
        rocketHash=unchecked((int)StringHash.AtStringHash("WEAPON_AIRSTRIKE_ROCKET",0));
    }

    private void ToggleApocalypse(int now)
    {
        if(sceneOn)StopScenario(true);
        if(apoOn)
        {
            StopApocalypse(false);
            Message("~g~APOCALYPSE over:~w~ sky, lights and weather restored.");
            return;
        }
        if(!apoAllowed){Message("~y~APOCALYPSE mode disabled in the ini file.");return;}
        apoOn=true;apoStart=now;apoPhase=0;
        apoNextSpot=now+2500;apoNextMeteor=now;
        jobOff[JApo]=false;jobErrors[JApo]=0;jobDue[JApo]=now;
        SetCaps(now);
        if(apoWeather)
        {
            if(weatherReleaseAt==0)apoPrevWeather=World.Weather;   // else a restore is still running: keep the original
            weatherReleaseAt=0;
            apoWeatherOn=true;
            World.TransitionToWeather(Weather.Overcast,25f);       // dark sky, no rain (rain would put the fires out)
        }
        LogInfo("APOCALYPSE_START phaseSeconds="+apoPhaseMs/1000);
    }

    // immediate=true is the cleanup path (Shift+L, abort, errors): no transitions, everything back at once.
    private void StopApocalypse(bool immediate)
    {
        if(!apoOn && !apoTintOn && !apoBlackoutOn && !apoWeatherOn && weatherReleaseAt==0)return;
        bool wasOn=apoOn;
        apoOn=false;apoPhase=0;
        meteors.Clear();
        if(apoTintOn)
        {
            apoTintOn=false;
            Function.Call(Hash.CLEAR_TIMECYCLE_MODIFIER);
        }
        if(apoBlackoutOn)
        {
            apoBlackoutOn=false;
            Function.Call(Hash.SET_ARTIFICIAL_LIGHTS_STATE,false);
        }
        if(apoWeatherOn || weatherReleaseAt!=0)
        {
            apoWeatherOn=false;
            if(immediate)
            {
                weatherReleaseAt=0;
                World.Weather=apoPrevWeather;
                Function.Call(Hash.CLEAR_WEATHER_TYPE_PERSIST);
            }
            else if(weatherReleaseAt==0)
            {   // fade back, then StatsJob releases the weather lock
                World.TransitionToWeather(apoPrevWeather,15f);
                weatherReleaseAt=Game.GameTime+17000;
            }
        }
        if(rocketRequested)
        {
            rocketRequested=false;
            Function.Call(Hash.REMOVE_WEAPON_ASSET,rocketHash);
        }
        if(!wasOn)return;
        SetCaps(Game.GameTime);
        LogInfo("APOCALYPSE_STOP spotFires="+spotFires+" meteors="+meteorCount+" firestorms="+firestormCount);
    }

    private void ApocalypseJob(int now)
    {
        if(!apoOn)return;
        int phase=Math.Min(4,1+(now-apoStart)/apoPhaseMs);
        if(phase!=apoPhase){apoPhase=phase;EnterPhase(now);}
        if(apoTint)
        {
            float progress=Math.Min(1f,(now-apoStart)/(apoPhaseMs*3f));
            float strength=apoTintMax*(0.25f+0.75f*progress);
            if(!apoTintOn)
            {
                apoTintOn=true;apoTintStrength=-1f;
                Function.Call(Hash.SET_TIMECYCLE_MODIFIER,apoTintName);
            }
            if(Math.Abs(strength-apoTintStrength)>0.02f)
            {
                apoTintStrength=strength;
                Function.Call(Hash.SET_TIMECYCLE_MODIFIER_STRENGTH,strength);
            }
        }
        bool indoors=Function.Call<int>(Hash.GET_INTERIOR_FROM_ENTITY,player.Handle)!=0;
        if(now>=apoNextSpot)
        {
            apoNextSpot=now+rng.Next(9000,14000)/phase;   // phase 1: 9-14 s ... phase 4: 2.2-3.5 s
            if(!indoors)SpotFire(now);
        }
        if(apoMeteors && phase>=3 && now>=apoNextMeteor)
        {
            apoNextMeteor=now+(phase==3?rng.Next(4500,8000):rng.Next(2200,5000));
            if(!indoors)LaunchMeteor(now);
        }
    }

    private void EnterPhase(int now)
    {
        LogInfo("APOCALYPSE_PHASE "+apoPhase+" "+PhaseNames[apoPhase]+" clusters="+clusters.Count);
        Message("~r~APOCALYPSE - PHASE "+apoPhase+"/4 :~w~ "+PhaseNames[apoPhase]);
        if(apoPhase>=3 && apoMeteors && !rocketRequested)
        {
            rocketRequested=true;
            Function.Call(Hash.REQUEST_WEAPON_ASSET,rocketHash,31,0);
        }
        if(apoPhase>=3)TriggerAlarms(apoPhase==3?8:16);
        if(apoPhase==4)
        {
            if(apoBlackout)
            {   // city lights die, vehicle lights stay on
                apoBlackoutOn=true;
                Function.Call(Hash.SET_ARTIFICIAL_LIGHTS_STATE,true);
                Function.Call(Hash.SET_ARTIFICIAL_VEHICLE_LIGHTS_STATE,false);
            }
            if(cameraShake && !directorOn)Function.Call(Hash.SHAKE_GAMEPLAY_CAM,"LARGE_EXPLOSION_SHAKE",0.35f);
        }
    }

    private void TriggerAlarms(int max)
    {
        int n=0;
        foreach(Vehicle v in World.GetNearbyVehicles(playerPos,85f))
        {
            if(v==null || n>=max)break;
            if(!Function.Call<bool>(Hash.IS_VEHICLE_SEAT_FREE,v.Handle,-1,false))continue;   // parked cars only
            Function.Call(Hash.SET_VEHICLE_ALARM,v.Handle,true);
            Function.Call(Hash.START_VEHICLE_ALARM,v.Handle);
            n++;
        }
    }

    private Cluster HottestCluster(float maxDistance)
    {
        Cluster best=null;
        for(int i=0;i<clusters.Count;i++)
        {
            Cluster c=clusters[i];
            if(c.Stage!=FireStage.Inferno || SqDist(c.Origin,playerPos)>maxDistance*maxDistance)continue;
            if(best==null || c.Heat>best.Heat)best=c;
        }
        return best;
    }

    private bool IgniteRandomVehicle(int now)
    {
        if(clusters.Count>=EffClusters() || CountNodes()>EffNodes()-6)return false;
        Vehicle[] near=World.GetNearbyVehicles(playerPos,75f);
        Vehicle mine=player.CurrentVehicle;
        for(int tries=0;tries<6 && near.Length>0;tries++)
        {
            Vehicle v=near[rng.Next(near.Length)];
            if(v==null || !v.Exists() || v.IsDead)continue;
            int h=v.Handle;
            if((mine!=null && mine.Handle==h) || HasVehicleCluster(h) || IsCoolingDown(h,now))continue;
            if(SqDist(v.Position,playerPos)<apoSafeRadius*apoSafeRadius)continue;
            Function.Call<int>(Hash.START_ENTITY_FIRE,h);
            return NewVehicleCluster(v,now,true)!=null;
        }
        return false;
    }

    // A new fire appears where an ember would land: downwind of the hottest inferno, else around the player.
    private void SpotFire(int now)
    {
        if(apoPhase>=2 && rng.Next(100)<35 && IgniteRandomVehicle(now)){spotFires++;return;}
        Vector3 pos;
        Cluster source=HottestCluster(120f);
        if(source!=null && windSpeed>0.5f && rng.Next(100)<65)
        {
            float d=source.Radius+18f+(float)rng.NextDouble()*30f;
            pos=source.Origin+new Vector3(wind.X*d+Jitter(8f),wind.Y*d+Jitter(8f),0f);
        }
        else
        {
            double a=rng.NextDouble()*Math.PI*2;
            float d=apoSafeRadius+8f+(float)rng.NextDouble()*(30f+12f*apoPhase);
            pos=playerPos+new Vector3((float)Math.Cos(a)*d,(float)Math.Sin(a)*d,0f);
        }
        Vector3 ground;
        if(SqDist(pos,playerPos)<apoSafeRadius*apoSafeRadius || !GroundAt(pos,playerPos.Z,25f,out ground))return;
        Cluster c=NewGroundCluster(ground,now,true);
        if(c==null)return;
        c.ExpiresAt=now+ApoFireLifeMs;
        spotFires++;
    }

    // Fire rain: a rocket dives from the sky, mostly in front of the camera so the player sees it land.
    private void LaunchMeteor(int now)
    {
        // V5 "Feu reel": no rockets from the sky; in a fire storm the danger is wind-borne embers.
        if(realisticFire){SpotFire(now);return;}
        Vector3 view=GameplayCamera.Direction;
        double a=rng.Next(100)<65?Math.Atan2(view.Y,view.X)+(rng.NextDouble()-0.5)*1.9:rng.NextDouble()*Math.PI*2;
        float d=apoSafeRadius+10f+(float)rng.NextDouble()*95f;
        Vector3 ground;
        if(!GroundAt(playerPos+new Vector3((float)Math.Cos(a)*d,(float)Math.Sin(a)*d,0f),playerPos.Z,40f,out ground))return;
        if(rocketRequested && Function.Call<bool>(Hash.HAS_WEAPON_ASSET_LOADED,rocketHash))
        {
            Vector3 sky=ground+new Vector3(Jitter(22f),Jitter(22f),95f);
            // owner 0: nobody is blamed, so no wanted level for the player
            Function.Call(Hash.SHOOT_SINGLE_BULLET_BETWEEN_COORDS,sky.X,sky.Y,sky.Z,ground.X,ground.Y,ground.Z,
                200,true,rocketHash,0,true,false,110f);
        }
        meteors.Add(new Meteor{Target=ground,ImpactAt=now+900});
        meteorCount++;
    }

    // Per-frame while something is falling, so the ground fire starts exactly on impact.
    private void MeteorFrame(int now)
    {
        for(int i=meteors.Count-1;i>=0;i--)
        {
            if(now<meteors[i].ImpactAt)continue;
            Vector3 t=meteors[i].Target;
            meteors.RemoveAt(i);
            Function.Call(Hash.ADD_EXPLOSION,t.X,t.Y,t.Z,meteorExplosionType,1f,true,false,1f,false);
            Cluster c=NewGroundCluster(t,now,true);
            if(c!=null){c.Heat=0.45f;c.ExpiresAt=now+ApoFireLifeMs;}
            OnBigEvent(t,c,now,true);
        }
    }
}
