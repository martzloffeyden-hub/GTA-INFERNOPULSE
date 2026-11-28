// InfernoPulse CINEMATIC V4.0 "STORY DIRECTOR" - GTA V Legacy, story mode, ScriptHookVDotNet 3.7.
// Core: configuration, time-sliced scheduler, hotkeys, logging and guaranteed cleanup.
// Other parts of this partial class: Fire.cs, Fx.cs, World.cs, Apocalypse.cs, Director.cs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;

public sealed partial class InfernoPulseChaos : Script
{
    private const string VersionName="4.2 STORM";
    private const string IniPath=@"scripts\InfernoPulseChaos.ini";
    private const string LogPath=@"scripts\InfernoPulseChaos.log";

    private struct Caps
    {
        public int Nodes,Clusters,NodesPerCluster,GroundClusters,NodesPerGround,VehicleReserve,Relights,VehicleScanMs,FireScanMs;
        public float Unload,GroundScan,VehicleScan;
    }

    // Quality tables, indexed by governor.Level (LOW, MEDIUM, HIGH, ULTRA).
    private static readonly string[] LevelNames={"LOW","MEDIUM","HIGH","ULTRA"};
    private static readonly float[] NodeMul={0.35f,0.6f,1f,1f};
    private static readonly float[] ClusterMul={0.6f,0.8f,1f,1f};
    private static readonly int[] ChildCap={2,4,8,8};
    private static readonly int[] PedBudget={2,4,6,8};

    // V2.4 did everything in one 250 ms tick. V3 runs every frame but executes at most ONE job per frame.
    private const int JClusters=0,JRenew=1,JFx=2,JVehicles=3,JGround=4,JWorld=5,JApo=6,JStats=7,JScene=8,JobCount=9;
    private static readonly string[] JobNames={"clusters","renew","fx","vehicles","ground","world","apocalypse","stats","story"};
    private readonly int[] jobDue=new int[JobCount],jobErrors=new int[JobCount];
    private readonly double[] jobMaxMs=new double[JobCount];
    private readonly bool[] jobOff=new bool[JobCount];

    private readonly Random rng=new Random();
    private readonly QualityGovernor governor=new QualityGovernor();
    private readonly Stopwatch stopwatch=new Stopwatch();
    private readonly StringBuilder logBuffer=new StringBuilder(2048);

    private Ped player;
    private Vector3 playerPos;
    private Caps normalCaps,chaosCaps,caps;
    private bool enabled,notifications,detectOrdinaryFires,chaosMode,hudOn,activity,adaptiveScans,emergencyHeld;
    private static bool staleHandles;   // true only while cleaning up after a savegame load
    private static readonly object LogLock=new object();
    private Keys keyApocalypse,keyDirector,keyQuality,keyHud,keyScenario,lastKey;
    private int lastNow,lastModeSwitch,lastManual,lastDemo,lastStats,nextQualityNote,errorCount,frameErrors,hudRefreshAt;
    private TextElement hudText;

    private bool Intense{get{return chaosMode||apoOn;}}

    public InfernoPulseChaos()
    {
        ReadConfig();
        RotateLog();
        Interval=0;
        Tick+=OnTick;
        KeyDown+=OnKey;
        KeyUp+=OnKeyUp;
        Aborted+=OnAborted;
        LogInfo("START V"+VersionName+" quality="+QualityLabel()+" smartRenew="+smartRenew+" fxTotal="+fxTotalCap);
        FlushLog();
        if(enabled && notifications)
            Message("~r~InfernoPulse V4 STORY DIRECTOR~w~ | ~y~Shift+N~w~ CHAOS | ~g~N~w~ NORMAL | ~r~Shift+"+keyApocalypse+
                "~w~ APOCALYPSE | ~b~Shift+"+keyDirector+"~w~ CAMERA | ~y~Shift+"+keyScenario+"~w~ STORY | ~y~Shift+L~w~ OFF");
    }

    private static void Message(string s){Notification.PostTicker(s,false);}
    private static int Limit(int v,int lo,int hi){return Math.Max(lo,Math.Min(hi,v));}
    private static float Limit(float v,float lo,float hi){return Math.Max(lo,Math.Min(hi,v));}
    private static float SqDist(Vector3 a,Vector3 b)
    {
        float x=a.X-b.X,y=a.Y-b.Y,z=a.Z-b.Z;
        return x*x+y*y+z*z;
    }
    private static float FlatSqDist(Vector3 a,Vector3 b)
    {
        float x=a.X-b.X,y=a.Y-b.Y;
        return x*x+y*y;
    }
    private float Jitter(float range){return ((float)rng.NextDouble()-0.5f)*2f*range;}

    private static float GetFloat(ScriptSettings cfg,string section,string key,float standard)
    {
        string value=cfg.GetValue(section,key,standard.ToString(CultureInfo.InvariantCulture));
        float parsed;
        if(float.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out parsed) && !float.IsNaN(parsed) && !float.IsInfinity(parsed))return parsed;
        if(float.TryParse(value,NumberStyles.Float,CultureInfo.CurrentCulture,out parsed) && !float.IsNaN(parsed) && !float.IsInfinity(parsed))return parsed;
        return standard;
    }
    private static Keys ReadKey(ScriptSettings cfg,string name,Keys standard)
    {
        Keys k;
        return Enum.TryParse(cfg.GetValue("Keys",name,standard.ToString()),true,out k)?k:standard;
    }
    private static int LevelFromName(string name,int standard)
    {
        int i=Array.IndexOf(LevelNames,(name??"").Trim().ToUpperInvariant());
        return i>=0?i:standard;
    }

    private void ReadConfig()
    {
        ScriptSettings c=ScriptSettings.Load(IniPath);
        enabled=c.GetValue("General","Enabled",true);
        notifications=c.GetValue("General","Notifications",true);
        detectOrdinaryFires=c.GetValue("General","DetectOrdinaryFires",true);
        hudOn=c.GetValue("General","StatusHud",false);

        // New V3 hotkeys, always combined with Shift. U/O/I are avoided: HumanTrafficAI uses them.
        keyApocalypse=ReadKey(c,"Apocalypse",Keys.P);
        keyDirector=ReadKey(c,"Director",Keys.H);
        keyQuality=ReadKey(c,"Quality",Keys.M);
        keyHud=ReadKey(c,"StatusHud",Keys.O);
        keyScenario=ReadKey(c,"Scenario",Keys.V);
        adaptiveScans=c.GetValue("Quality","AdaptiveScanIntervals",true);

        // NORMAL profile: same keys and clamps as V2.4 so an old ini keeps its meaning.
        normalCaps.Clusters=Limit(c.GetValue("Performance","MaxClusters",10),1,14);
        normalCaps.Nodes=Limit(c.GetValue("Performance","MaxFireNodes",120),20,190);
        normalCaps.NodesPerCluster=Limit(c.GetValue("Performance","MaxNodesPerCluster",24),6,45);
        normalCaps.GroundClusters=Limit(c.GetValue("Performance","MaxGroundClusters",2),0,5);
        normalCaps.NodesPerGround=Limit(c.GetValue("Performance","MaxNodesPerGroundCluster",12),4,24);
        normalCaps.VehicleReserve=Limit(c.GetValue("Performance","VehicleReserveNodes",28),6,60);
        normalCaps.Unload=Limit(GetFloat(c,"Performance","UnloadDistanceMeters",185f),60f,350f);
        normalCaps.Relights=Limit(c.GetValue("Performance","MaxPulseRefreshPerTick",8),1,12);
        normalCaps.GroundScan=Limit(GetFloat(c,"Detection","OrdinaryScanRadiusMeters",58f),15f,90f);
        normalCaps.VehicleScan=Limit(GetFloat(c,"Detection","VehicleScanRadiusMeters",90f),20f,140f);
        normalCaps.FireScanMs=Limit(c.GetValue("Detection","OrdinaryScanIntervalMs",1500),60,8000);
        normalCaps.VehicleScanMs=Limit(c.GetValue("Detection","VehicleScanIntervalMs",1550),90,8000);
        // CHAOS scans GTA's currently STREAMED world, not unloaded map areas.
        chaosCaps.Nodes=Limit(c.GetValue("Chaos","MaxFireNodes",280),180,380);
        chaosCaps.Clusters=Limit(c.GetValue("Chaos","MaxClusters",24),12,32);
        chaosCaps.NodesPerCluster=Limit(c.GetValue("Chaos","MaxNodesPerCluster",36),18,55);
        chaosCaps.GroundClusters=Limit(c.GetValue("Chaos","MaxGroundClusters",5),1,8);
        chaosCaps.NodesPerGround=Limit(c.GetValue("Chaos","MaxNodesPerGroundCluster",18),8,28);
        chaosCaps.VehicleReserve=Limit(c.GetValue("Chaos","VehicleReserveNodes",65),20,120);
        chaosCaps.Relights=Limit(c.GetValue("Chaos","MaxPulseRefreshPerTick",15),8,24);
        chaosCaps.VehicleScanMs=Limit(c.GetValue("Chaos","VehicleScanIntervalMs",2300),90,8000);
        chaosCaps.FireScanMs=Limit(c.GetValue("Chaos","OrdinaryScanIntervalMs",2800),60,8000);
        chaosCaps.Unload=Limit(GetFloat(c,"Chaos","UnloadDistanceMeters",1250f),350f,2400f);
        chaosCaps.GroundScan=Limit(GetFloat(c,"Chaos","GroundScanRadiusMeters",500f),160f,900f);
        chaosCaps.VehicleScan=normalCaps.VehicleScan;
        caps=normalCaps;

        string profile=c.GetValue("Quality","Profile","AUTO");
        int manual=LevelFromName(profile,-1);
        governor.Auto=manual<0;
        governor.MaxLevel=LevelFromName(c.GetValue("Quality","AutoMaxLevel","ULTRA"),3);
        governor.LowFps=Limit(GetFloat(c,"Quality","AutoMinFps",26f),10f,120f);
        governor.HighFps=Math.Max(governor.LowFps+6f,Limit(GetFloat(c,"Quality","AutoGoodFps",42f),15f,240f));
        governor.Level=manual>=0?manual:Math.Min(governor.MaxLevel,LevelFromName(c.GetValue("Quality","AutoStartLevel","MEDIUM"),1));

        ReadFireConfig(c);
        ReadFxConfig(c);
        ReadWorldConfig(c);
        ReadApocalypseConfig(c);
        ReadDirectorConfig(c);
        ReadSceneConfig(c);
        RecomputeBudgets();
    }

    private int EffNodes(){return Math.Max(10,(int)(caps.Nodes*NodeMul[governor.Level]));}
    private int EffClusters(){return Math.Max(2,(int)(caps.Clusters*ClusterMul[governor.Level]+0.5f));}
    private string QualityLabel(){return (governor.Auto?"AUTO>":"")+LevelNames[governor.Level];}
    private string ModeLabel(){return sceneOn?"STORY A"+sceneAct:(apoOn?"APOCALYPSE P"+apoPhase:(chaosMode?"CHAOS":"NORMAL"));}

    private int JobEvery(int job)
    {
        switch(job)
        {
            case JClusters:return titanFast?60:250;
            case JRenew:return 250;
            case JFx:return titanFast?75:ScanPolicy.AdjustMs(300,governor.Level,adaptiveScans);
            case JVehicles:return ScanPolicy.AdjustMs(caps.VehicleScanMs,governor.Level,adaptiveScans);
            case JGround:return ScanPolicy.AdjustMs(caps.FireScanMs,governor.Level,adaptiveScans);
            case JWorld:return ScanPolicy.AdjustMs(500,governor.Level,adaptiveScans);
            case JApo:return 400;
            case JScene:return 350;
            default:return 5000;
        }
    }

    private void OnTick(object sender,EventArgs e)
    {
        if(!enabled)return;
        int now=Game.GameTime;
        // Game time jumping backwards = a save was loaded. Every handle we hold is dead and its number
        // may already belong to something else (another mod's effect): forget them, never stop them.
        if(now+5000<lastNow)
        {
            staleHandles=true;
            Shutdown("savegame load");
            staleHandles=false;
            ResetRuntime(now);
        }
        lastNow=now;
        try
        {
            player=Game.Player.Character;
            if(player==null || !player.Exists())return;
            playerPos=player.Position;
            PerFrame(now);
        }
        catch(Exception ex){Fail(-1,ex);return;}

        int best=-1,late=-1;
        for(int i=0;i<JobCount;i++)
        {
            if(jobOff[i])continue;
            int l=now-jobDue[i];
            if(l>late){late=l;best=i;}
        }
        if(best<0)return;
        jobDue[best]=now+JobEvery(best);
        stopwatch.Restart();
        try{RunJob(best,now);}
        catch(Exception ex){Fail(best,ex);}
        double ms=stopwatch.Elapsed.TotalMilliseconds;
        if(ms>jobMaxMs[best])jobMaxMs[best]=ms;
    }

    // Everything here runs every frame: keep it tiny.
    private void PerFrame(int now)
    {
        if(governor.Sample(Game.LastFrameTime*1000f,now)!=0)OnQualityChanged(now,"fps");
        if(slowMoOn && Environment.TickCount-slowMoEndsAt>=0)EndSlowMo();
        if(meteors.Count>0)MeteorFrame(now);
        ShieldTick(now);
        if(directorOn)DirectorFrame(now);
        if(lightN>0)DrawLights(now);
        if(hudOn && !directorOn)DrawHud(now);
    }

    private void RunJob(int job,int now)
    {
        switch(job)
        {
            case JClusters:UpdateClusters(now);break;
            case JRenew:RenewJob(now);break;
            case JFx:UpdateFx(now);break;
            case JVehicles:ScanVehicles(now);break;
            case JGround:ScanGroundFires(now);break;
            case JWorld:WorldReact(now);break;
            case JApo:ApocalypseJob(now);break;
            case JScene:ScenarioJob(now);break;
            default:StatsJob(now);break;
        }
    }

    // One broken subsystem must not kill the fire engine, and a broken engine must clean up after itself.
    private void Fail(int job,Exception ex)
    {
        errorCount++;
        if(errorCount<=25)LogInfo("ERROR job="+(job<0?"frame":JobNames[job])+" "+ex);
        if(job<0)
        {
            if(directorOn)StopDirector(true);
            if(++frameErrors>=3){lightsEnabled=false;lightN=0;hudOn=false;}
            return;
        }
        if(++jobErrors[job]<3)return;
        if(job==JWorld || job==JApo || job==JStats || job==JScene)
        {
            jobOff[job]=true;
            if(job==JApo)StopApocalypse(true);
            if(job==JScene)StopScenario(true);
            Message("~y~InfernoPulse: module "+JobNames[job]+" disabled after errors. See the log.");
        }
        else
        {
            Shutdown("repeated errors in "+JobNames[job]);
            enabled=false;
            Message("~r~InfernoPulse: safety stop, everything is cleaned up. Shift+L to restart.");
        }
    }

    private void ResetRuntime(int now)
    {
        for(int i=0;i<JobCount;i++){jobDue[i]=now;jobErrors[i]=0;jobOff[i]=false;jobMaxMs[i]=0;}
        frameErrors=0;lastNow=now;
        lightsEnabled=lightsConfigured;
    }

    // The single cleanup path: Shift+L, script abort, safety stop and savegame reload all end here.
    private void Shutdown(string reason)
    {
        try{StopScenario(true);}catch(Exception ex){LogInfo("CLEANUP story "+ex.Message);}
        try{StopDirector(true);}catch(Exception ex){LogInfo("CLEANUP director "+ex.Message);}
        try{StopApocalypse(true);}catch(Exception ex){LogInfo("CLEANUP apocalypse "+ex.Message);}
        try{ClearAll();}catch(Exception ex){LogInfo("CLEANUP fires "+ex.Message);}
        int orphans=0;
        try{orphans=FxPurge();}catch(Exception ex){LogInfo("CLEANUP fx "+ex.Message);}
        try{WorldCleanup();}catch(Exception ex){LogInfo("CLEANUP world "+ex.Message);}
        try{EndSlowMo();}catch{}
        try{if(!staleHandles)Shield(false);else{shielded=false;shieldCar=null;}}catch{}
        LogInfo("SHUTDOWN "+reason+" orphanFxStopped="+orphans);
        FlushLog();
    }

    private void OnAborted(object sender,EventArgs e){Shutdown("script abort");}

    private void OnKeyUp(object sender,KeyEventArgs e)
    {
        if(e.KeyCode==Keys.Delete)emergencyHeld=false;
    }

    private void OnKey(object sender,KeyEventArgs e)
    {
        // Shared emergency STOP with FuelShock. Do not assume other scripts will stop.
        if(!e.Control && !e.Alt && !e.Shift && e.KeyCode==Keys.Delete)
        {
            if(emergencyHeld)return;
            emergencyHeld=true;
            enabled=false;
            Shutdown("EMERGENCY Suppr / Delete");
            Message("~r~INFERNOPULSE STORM STOP~w~ / Shift+L to re-enable");
            e.SuppressKeyPress=true;
            return;
        }
        // Chord isolation: Ctrl/Alt must never trigger Shift-only cinematic controls.
        if(e.Control || e.Alt) return;
        int now=Game.GameTime;
        if(e.KeyCode==Keys.N)
        {
            if(now-lastModeSwitch<650)return;
            lastModeSwitch=now;
            try
            {
                if(sceneOn){StopScenario(true);Message("~g~STORY over.");}
                if(apoOn){StopApocalypse(false);Message("~g~APOCALYPSE over.");}
                ApplyMode(e.Shift,now);
            }
            catch(Exception ex)
            {
                LogInfo("ERROR mode "+ex);
                Message("~r~InfernoPulse: cannot change mode.");
            }
            return;
        }
        if(!e.Shift)return;
        if(e.KeyCode==Keys.L)
        {
            enabled=!enabled;
            if(enabled)ResetRuntime(now);else Shutdown("Shift+L");
            Message(enabled?"~g~InfernoPulse ACTIVE":"~r~InfernoPulse STOPPED~w~: fires, particles, camera and weather cleaned up.");
            return;
        }
        if(!enabled)return;
        try
        {
            if(e.KeyCode==Keys.K || e.KeyCode==Keys.J)
            {
                if(now-lastDemo<1200)return;
                lastDemo=now;
                player=Game.Player.Character;
                if(player==null || !player.Exists())return;
                playerPos=player.Position;
                if(e.KeyCode==Keys.K)DemoInferno(now);else DemoVehicles(now);
                return;
            }
            if(e.KeyCode!=keyApocalypse && e.KeyCode!=keyDirector && e.KeyCode!=keyQuality && e.KeyCode!=keyHud && e.KeyCode!=keyScenario)return;
            if(e.KeyCode==lastKey && now-lastManual<500)return;   // key auto-repeat must not toggle twice
            lastManual=now;lastKey=e.KeyCode;
            if(e.KeyCode==keyScenario)ToggleScenario(now);
            else if(e.KeyCode==keyApocalypse)ToggleApocalypse(now);
            else if(e.KeyCode==keyDirector)ToggleDirector(now);
            else if(e.KeyCode==keyQuality)CycleQuality(now);
            else
            {
                hudOn=!hudOn;
                Message(hudOn?"~b~InfernoPulse:~w~ status banner shown.":"~b~InfernoPulse:~w~ status banner hidden.");
            }
        }
        catch(Exception ex)
        {
            LogInfo("ERROR key "+e.KeyCode+" "+ex);
            Message("~r~InfernoPulse: action impossible, see the log.");
        }
    }

    // Shift+N: streamed-world CHAOS profile. N: guaranteed NORMAL profile (also re-enables the mod, as in V2.4).
    private void ApplyMode(bool chaos,int now)
    {
        if(chaosMode==chaos && enabled)return;
        if(!enabled){enabled=true;ResetRuntime(now);}
        chaosMode=chaos;
        SetCaps(now);
        LogInfo("MODE_SWITCH "+(chaos?"CHAOS_EXTENDED":"NORMAL")+" maxNodes="+EffNodes()+" maxClusters="+EffClusters());
        Message(chaos
            ?"~r~EXTENDED CHAOS:~w~ all loaded vehicles | "+EffNodes()+" fires"
            :"~g~NORMAL MODE:~w~ "+EffNodes()+" fires maximum");
    }

    private void SetCaps(int now)
    {
        caps=Intense?chaosCaps:normalCaps;
        RecomputeBudgets();
        TrimTo(now);
        jobDue[JVehicles]=now;
        jobDue[JGround]=now;
    }

    private void CycleQuality(int now)
    {
        if(governor.Auto){governor.Auto=false;governor.Level=0;}
        else if(governor.Level<3)governor.Level++;
        else{governor.Auto=true;governor.Level=Math.Min(governor.MaxLevel,1);}
        nextQualityNote=0;
        OnQualityChanged(now,"key");
    }

    private void OnQualityChanged(int now,string why)
    {
        RecomputeBudgets();
        TrimTo(now);
        LogInfo("QUALITY "+QualityLabel()+" reason="+why+" fps="+governor.Fps.ToString("0",CultureInfo.InvariantCulture));
        if(notifications && now>=nextQualityNote)
        {
            nextQualityNote=now+20000;
            Message("~b~InfernoPulse quality:~w~ "+QualityLabel());
        }
    }

    private void DrawHud(int now)
    {
        if(hudText==null)
            hudText=new TextElement("",new System.Drawing.PointF(6f,4f),0.27f,
                System.Drawing.Color.FromArgb(235,255,226,190),GTA.UI.Font.ChaletLondon,Alignment.Left,true,true);
        if(now>=hudRefreshAt)
        {
            hudRefreshAt=now+500;
            hudText.Caption="INFERNO V"+VersionName+" | "+ModeLabel()+" | Q:"+QualityLabel()+" | "+clusters.Count+" fires "+
                CountNodes()+" nodes | FX "+fxActive+"/"+fxTotalCap+" (ok "+fxStarted+" ko "+fxFailed+") | "+
                governor.Fps.ToString("0",CultureInfo.InvariantCulture)+" fps";
        }
        hudText.Draw();
    }

    private void StatsJob(int now)
    {
        if(weatherReleaseAt!=0 && now>=weatherReleaseAt)
        {
            weatherReleaseAt=0;
            Function.Call(Hash.CLEAR_WEATHER_TYPE_PERSIST);
        }
        if(now-lastStats>=60000 && (activity || clusters.Count>0))
        {
            lastStats=now;
            activity=false;
            LogInfo(BuildStats());
            for(int i=0;i<JobCount;i++)jobMaxMs[i]=0;
        }
        FlushLog(false);
    }

    private string BuildStats()
    {
        int[] stages=new int[5];
        foreach(Cluster c in clusters)stages[(int)c.Stage]++;
        StringBuilder b=new StringBuilder(640);
        b.Append("V4 mode=").Append(ModeLabel()).Append(" q=").Append(QualityLabel())
         .Append(" fps=").Append(governor.Fps.ToString("0",CultureInfo.InvariantCulture))
         .Append(" qDown=").Append(governor.Downs).Append(" qUp=").Append(governor.Ups)
         .Append(" clusters=").Append(clusters.Count).Append('/').Append(EffClusters())
         .Append(" nodes=").Append(CountNodes()).Append('/').Append(EffNodes())
         .Append(" stages[ign/grow/inferno/decay/smolder]=").Append(stages[0]).Append('/').Append(stages[1]).Append('/')
         .Append(stages[2]).Append('/').Append(stages[3]).Append('/').Append(stages[4])
         .Append(" totalClusters=").Append(spawnedClusters).Append(" detectedCars=").Append(detectedCars)
         .Append(" evictions=").Append(evictions).Append(" handovers=").Append(handovers).Append(" refused=").Append(refused)
         .Append(" relights=").Append(relights).Append(" relightFail=").Append(relightFailures)
         .Append(" aliveChecks=").Append(aliveChecks).Append(" burnedOut=").Append(burnedOut)
         .Append(" flameRefused=").Append(flameRefused).Append(" trail=").Append(trailFlames)
         .Append(" firestorms=").Append(firestormCount).Append(" explosions=").Append(vehicleExplosions)
         .Append(" pedsFled=").Append(pedsFled).Append(" gawkers=").Append(gawkersStarted)
         .Append(" zones=").Append(zoneCount).Append(" incidents=").Append(incidentCount)
         .Append(" spotFires=").Append(spotFires).Append(" meteors=").Append(meteorCount)
         .Append(" dirShots=").Append(dirShots).Append(" storySeed=").Append(sceneSeed).Append(" storySpawned=").Append(sceneCreated).Append(" storySkipped=").Append(sceneSkipped).Append(" errors=").Append(errorCount).Append(' ');
        AppendFxStats(b);
        b.Append(" jobMaxMs[");
        for(int i=0;i<JobCount;i++)
            b.Append(i==0?"":" ").Append(JobNames[i]).Append('=').Append(jobMaxMs[i].ToString("0.0",CultureInfo.InvariantCulture));
        b.Append(']');
        return b.ToString();
    }

    // Log lines are buffered; the periodic write runs on a worker thread so the game thread never
    // waits for the disk (a synchronous write measured 14 ms in the offline simulation).
    private void LogInfo(string msg)
    {
        logBuffer.Append(DateTime.Now.ToString("s")).Append(' ').Append(msg).AppendLine();
    }
    private static void WriteLog(object text)
    {
        lock(LogLock){try{File.AppendAllText(LogPath,(string)text);}catch{}}
    }
    private void FlushLog(bool wait=true)
    {
        if(logBuffer.Length==0)return;
        string text=logBuffer.ToString();
        logBuffer.Length=0;
        if(wait)WriteLog(text);else ThreadPool.QueueUserWorkItem(WriteLog,text);
    }
    private static void RotateLog()
    {
        try
        {
            FileInfo f=new FileInfo(LogPath);
            if(!f.Exists || f.Length<512*1024)return;
            File.Copy(LogPath,LogPath+".old",true);
            File.Delete(LogPath);
        }
        catch{}
    }
}
