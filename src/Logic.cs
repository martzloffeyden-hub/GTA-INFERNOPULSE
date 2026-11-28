// InfernoPulse V3 - pure decision logic. NO GTA references on purpose:
// this file is compiled alone with tests\LogicTests.cs and executed by BUILD_AND_CHECK.ps1.
using System;
using System.Collections.Generic;

public enum FireStage { Ignition=0, Growth=1, Inferno=2, Decay=3, Smolder=4 }

public static class StageModel
{
    public const float GrowthAt=0.28f, InfernoAt=0.62f, SmolderAt=0.18f, Band=0.05f;

    // Band = hysteresis, so a fire sitting on a threshold does not flap between two stages.
    public static FireStage Next(FireStage s,float heat,bool declining)
    {
        if(declining)
        {
            if(s==FireStage.Smolder || heat<SmolderAt)return FireStage.Smolder;
            return FireStage.Decay;
        }
        switch(s)
        {
            case FireStage.Ignition:
                return heat>=GrowthAt+Band?FireStage.Growth:s;
            case FireStage.Growth:
                if(heat>=InfernoAt+Band)return FireStage.Inferno;
                return heat<GrowthAt-Band?FireStage.Ignition:s;
            case FireStage.Inferno:
                return heat<InfernoAt-Band?FireStage.Growth:s;
            default: // Decay/Smolder that got new fuel (lifetime extended by a firestorm merge)
                if(heat>=InfernoAt+Band)return FireStage.Inferno;
                return heat>=GrowthAt?FireStage.Growth:FireStage.Ignition;
        }
    }

    public static float HeatStep(float heat,float target,float dtSec,float upPerSec,float downPerSec)
    {
        float d=target-heat;
        float max=(d>0f?upPerSec:downPerSec)*dtSec;
        if(d>max)d=max; else if(d<-max)d=-max;
        float h=heat+d;
        return h<0f?0f:(h>1f?1f:h);
    }
}

// Frame-time driven quality level: 0=LOW 1=MEDIUM 2=HIGH 3=ULTRA.
public sealed class QualityGovernor
{
    public bool Auto=true;
    public int Level=1, MinLevel=0, MaxLevel=3;
    public float LowFps=26f, HighFps=42f, AvgMs=16.7f;
    public int DownHoldMs=2500, UpHoldMs=12000, SpikeMs=140;
    public int Downs, Ups;
    private int belowSince=-1, aboveSince=-1, spikes, spikeWindowStart, lastChange=int.MinValue/2, lastUp=int.MinValue/2;

    public float Fps { get { return 1000f/AvgMs; } }

    // Returns -1 / +1 when the level changed, else 0.
    public int Sample(float frameMs,int nowMs)
    {
        if(frameMs<=0f || frameMs>2000f)return 0;   // pause menu, loading screens
        AvgMs+=(frameMs-AvgMs)*0.05f;
        if(!Auto)return 0;
        if(nowMs-spikeWindowStart>6000){spikeWindowStart=nowMs;spikes=0;}
        if(frameMs>=SpikeMs)spikes++;
        float fps=Fps;
        if(fps<LowFps || spikes>=4)
        {
            aboveSince=-1;
            if(belowSince<0)belowSince=nowMs;
            if((nowMs-belowSince>=DownHoldMs || spikes>=4) && nowMs-lastChange>=DownHoldMs)
                return Drop(nowMs);
        }
        else if(fps>HighFps)
        {
            belowSince=-1;
            if(aboveSince<0)aboveSince=nowMs;
            if(nowMs-aboveSince>=UpHoldMs && nowMs-lastChange>=UpHoldMs && Level<MaxLevel)
            {
                Level++;Ups++;lastChange=nowMs;lastUp=nowMs;aboveSince=-1;
                return 1;
            }
        }
        else{belowSince=-1;aboveSince=-1;}
        return 0;
    }

    // Also called by the PTFX circuit breaker when the particle system refuses new effects.
    public int Drop(int nowMs)
    {
        belowSince=-1;spikes=0;
        if(Level<=MinLevel)return 0;
        // An upgrade that had to be undone quickly was a mistake: wait longer before the next try.
        if(nowMs-lastUp<20000)UpHoldMs=Math.Min(60000,UpHoldMs*2);
        Level--;Downs++;lastChange=nowMs;
        return -1;
    }
}

public static class FxPolicy
{
    // 1.5s, 3s, 6s, 12s, 24s, then 30s: a refused effect is never hammered again.
    public static int BackoffMs(int fails)
    {
        if(fails<=0)return 0;
        int shift=fails-1; if(shift>5)shift=5;
        return Math.Min(30000,1500<<shift);
    }

    // Splits a global looped-PTFX budget between layers. Every enabled layer keeps at least one slot.
    public static void LayerCaps(int total,float[] shares,int[] result)
    {
        for(int i=0;i<shares.Length;i++)
            result[i]=shares[i]<=0f||total<=0?0:Math.Max(1,(int)(total*shares[i]+0.5f));
    }
}

public static class Admission
{
    // V2.4 evicted the oldest fire for EVERY new burning car (2027 evictions in 67 minutes).
    // V3 only replaces a fire that is old enough AND clearly farther away than the candidate.
    public static bool ShouldEvict(float candidateDistSq,float victimDistSq,int victimAgeMs,int minAgeMs)
    {
        return victimAgeMs>=minAgeMs && candidateDistSq*2f<victimDistSq;
    }
}

// V4.0 - deterministic STORY cue planner: reproducible timing, positions and cue types.
// It does not promise deterministic GTA physics, pedestrians or particle effects.
public enum ScenarioCueType { GroundFire=0, VehicleFire=1 }
public struct ScenarioCue
{
    public int AtMs, Act;
    public ScenarioCueType Type;
    public float AngleRad, DistanceMeters;
}
public static class ScenarioPlanner
{
    public static int Act(int elapsedMs,int durationMs)
    {
        if(durationMs<=0)return 3;
        if(elapsedMs<durationMs/3)return 1;
        if(elapsedMs<durationMs*2/3)return 2;
        return 3;
    }

    public static List<ScenarioCue> Build(int seed,int durationMs,int spacingMs)
    {
        List<ScenarioCue> result=new List<ScenarioCue>();
        if(durationMs<=0 || spacingMs<=0)return result;
        Random random=new Random(seed);
        int due=2500;
        while(due<durationMs-2500 && result.Count<64)
        {
            int act=Act(due,durationMs);
            // Fixed seed => identical scheduled cues on the same .NET runtime.
            // 35 - 85 m away; no 0 m incident appears directly under the player.
            float angle=(float)(random.NextDouble()*Math.PI*2.0);
            float distance=35f+(float)random.NextDouble()*(act==1?25f:(act==2?38f:50f));
            ScenarioCueType type=act==1 || random.Next(100)<35?ScenarioCueType.GroundFire:ScenarioCueType.VehicleFire;
            result.Add(new ScenarioCue{AtMs=due,Act=act,Type=type,AngleRad=angle,DistanceMeters=distance});
            int variance=(int)(spacingMs*0.2f);
            int step=spacingMs+random.Next(-variance,variance+1);
            due+=Math.Max(2500,step);
        }
        return result;
    }
}

// V4.0 - slower background scans in lower-quality levels. Safety-critical fire renewal
// and the cleanup scheduler are NOT delayed by this policy.
public static class ScanPolicy
{
    public static int AdjustMs(int baseMs,int qualityLevel,bool enabled)
    {
        if(!enabled)return baseMs;
        int level=Math.Max(0,Math.Min(3,qualityLevel));
        float mul=level==0?1.8f:(level==1?1.35f:1f);
        return Math.Min(16000,Math.Max(250,(int)(baseMs*mul+0.5f)));
    }
}
