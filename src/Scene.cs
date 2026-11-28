// InfernoPulse CINEMATIC V4.0 - STORY DIRECTOR. ScriptHookVDotNet 3.7 / GTA V Legacy.
// A seeded, 3-act, finite sequence; all fires go through the V3 engine and its budgets.
// Shift+V toggles the scenario. Nothing is written into GTA save files.
using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

public sealed partial class InfernoPulseChaos
{
    private readonly List<Cluster> sceneOwned=new List<Cluster>();
    private List<ScenarioCue> sceneCues=new List<ScenarioCue>();
    private bool sceneEnabled,sceneOn,sceneVehicles,sceneStopClean;
    private int sceneSeedConfig,sceneSeed,sceneDurationMs,sceneSpacingMs;
    private int sceneStartMs,sceneIndex,sceneAct,sceneCreated,sceneSkipped,sceneVehicleCount;

    private void ReadSceneConfig(ScriptSettings c)
    {
        sceneEnabled=c.GetValue("Scenario","Enabled",true);
        sceneSeedConfig=c.GetValue("Scenario","Seed",0);
        sceneDurationMs=Limit(c.GetValue("Scenario","DurationSeconds",180),90,600)*1000;
        sceneSpacingMs=Limit(c.GetValue("Scenario","CueIntervalSeconds",9),5,30)*1000;
        sceneVehicles=c.GetValue("Scenario","VehicleEvents",true);
        sceneStopClean=c.GetValue("Scenario","CleanupOnStop",true);
    }

    private void ToggleScenario(int now)
    {
        if(sceneOn)
        {
            StopScenario(false);
            Message("~g~STORY over, scenario resources cleaned up.");
            return;
        }
        if(!sceneEnabled){Message("~y~STORY disabled in the ini file.");return;}
        // STORY and the independently scripted APOCALYPSE don't run concurrently.
        if(apoOn)StopApocalypse(false);
        sceneSeed=sceneSeedConfig!=0?sceneSeedConfig:unchecked((int)(DateTime.UtcNow.Ticks & 0x7fffffff));
        sceneCues=ScenarioPlanner.Build(sceneSeed,sceneDurationMs,sceneSpacingMs);
        sceneStartMs=now;sceneIndex=0;sceneAct=0;sceneCreated=0;sceneSkipped=0;sceneVehicleCount=0;
        sceneOwned.Clear();sceneOn=true;
        jobOff[JScene]=false;jobErrors[JScene]=0;jobDue[JScene]=now;
        activity=true;
        LogInfo("STORY_START seed="+sceneSeed+" durationMs="+sceneDurationMs+" cues="+sceneCues.Count);
        Message("~r~STORY DIRECTOR ~w~ started | seed "+sceneSeed+" | Shift+"+keyScenario+" to stop");
    }

    private void ScenarioJob(int now)
    {
        if(!sceneOn)return;
        int elapsed=Math.Max(0,now-sceneStartMs);
        if(elapsed>=sceneDurationMs)
        {
            StopScenario(false);
            Message("~g~STORY DIRECTOR: scene complete.");
            return;
        }
        int act=ScenarioPlanner.Act(elapsed,sceneDurationMs);
        if(act!=sceneAct)
        {
            sceneAct=act;
            LogInfo("STORY_ACT "+act+" elapsedMs="+elapsed);
            if(notifications)Message("~r~STORY: ACT "+act+"/3");
        }
        // A long pause or loading hiccup never causes a massive burst of overdue cues.
        int executed=0;
        while(sceneIndex<sceneCues.Count && sceneCues[sceneIndex].AtMs<=elapsed && executed<2)
        {
            ScenarioCue cue=sceneCues[sceneIndex++];
            executed++;
            if(!SpawnScenarioCue(cue,now))sceneSkipped++;
        }
        // If the game jumped forward, expire very old missed cues instead of replaying them.
        while(sceneIndex<sceneCues.Count && sceneCues[sceneIndex].AtMs<elapsed-2500)
        {sceneIndex++;sceneSkipped++;}
    }

    private bool SpawnScenarioCue(ScenarioCue cue,int now)
    {
        if(player==null || !player.Exists() ||
           Function.Call<int>(Hash.GET_INTERIOR_FROM_ENTITY,player.Handle)!=0)return false;
        if(cue.Type==ScenarioCueType.VehicleFire && sceneVehicles)
        {
            if(IgniteRandomVehicle(now))
            {
                // NewVehicleCluster tracks the ownership, including after capacity evictions.
                sceneVehicleCount++;sceneCreated++;activity=true;
                return true;
            }
            // Vehicle spawning failed (e.g. empty road): fall back to a ground event.
        }
        Vector3 offset=new Vector3((float)Math.Cos(cue.AngleRad)*cue.DistanceMeters,
            (float)Math.Sin(cue.AngleRad)*cue.DistanceMeters,0f);
        Vector3 target=playerPos+offset,ground;
        // Do not generate fire on top of the player or far above/below the terrain.
        if(FlatSqDist(target,playerPos)<30f*30f ||
           !GroundAt(target,playerPos.Z,25f,out ground))return false;
        Cluster spawned=NewGroundCluster(ground,now,true);
        if(spawned==null)return false;
        spawned.ExpiresAt=Math.Min(spawned.ExpiresAt,now+90000);
        // NewGroundCluster already registered this cluster and any other STORY-period fires.
        sceneCreated++;activity=true;
        return true;
    }

    private void StopScenario(bool forceClean)
    {
        if(!sceneOn && sceneOwned.Count==0)return;
        bool active=sceneOn;sceneOn=false;
        if(forceClean || sceneStopClean)
        {
            foreach(Cluster c in sceneOwned)
            {
                if(!c.Removed && clusters.Remove(c))
                {
                    // Vehicle fires started by the scenario must not outlive the scenario.
                    if(!staleHandles && c.Target!=null && c.Target.Exists())
                        Function.Call(Hash.STOP_ENTITY_FIRE,c.Target.Handle);
                    DisposeCluster(c);
                }
            }
        }
        sceneOwned.Clear();sceneCues.Clear();sceneAct=0;
        lightN=0; // light shortlist is regenerated on next FX job
        if(active)LogInfo("STORY_STOP seed="+sceneSeed+" spawned="+sceneCreated+
            " vehicles="+sceneVehicleCount+" skipped="+sceneSkipped);
    }
}
