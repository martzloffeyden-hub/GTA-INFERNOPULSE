// Self-check of the pure logic in src\Logic.cs. Built and run by BUILD_AND_CHECK.ps1 (no GTA needed).
using System;

public static class LogicTests
{
    private static int failed, passed;

    private static void Check(bool ok,string name)
    {
        if(ok)passed++;
        else{failed++;Console.WriteLine("FAIL: "+name);}
    }

    public static int Main()
    {
        // --- fire stages
        Check(StageModel.Next(FireStage.Ignition,0.30f,false)==FireStage.Ignition,"ignition holds inside hysteresis band");
        Check(StageModel.Next(FireStage.Ignition,0.34f,false)==FireStage.Growth,"ignition -> growth");
        Check(StageModel.Next(FireStage.Growth,0.60f,false)==FireStage.Growth,"growth holds below inferno band");
        Check(StageModel.Next(FireStage.Growth,0.70f,false)==FireStage.Inferno,"growth -> inferno");
        Check(StageModel.Next(FireStage.Inferno,0.60f,false)==FireStage.Inferno,"inferno does not flap at threshold");
        Check(StageModel.Next(FireStage.Inferno,0.50f,false)==FireStage.Growth,"inferno cools to growth");
        Check(StageModel.Next(FireStage.Inferno,0.90f,true)==FireStage.Decay,"lifetime end -> decay");
        Check(StageModel.Next(FireStage.Decay,0.10f,true)==FireStage.Smolder,"decay -> smolder");
        Check(StageModel.Next(FireStage.Smolder,0.90f,true)==FireStage.Smolder,"smolder never reignites while declining");
        Check(StageModel.Next(FireStage.Smolder,0.80f,false)==FireStage.Inferno,"refuelled smolder reignites");

        float h=0f;
        for(int i=0;i<40;i++)h=StageModel.HeatStep(h,1f,0.25f,0.04f,0.03f);
        Check(Math.Abs(h-0.4f)<0.001f,"heat rises at the configured rate (10s * 0.04)");
        for(int i=0;i<400;i++)h=StageModel.HeatStep(h,1f,0.25f,0.04f,0.03f);
        Check(h==1f,"heat is clamped to 1");
        for(int i=0;i<4000;i++)h=StageModel.HeatStep(h,-5f,0.25f,0.04f,0.03f);
        Check(h==0f,"heat is clamped to 0");

        // A full 240s life must visit the five stages in order, once each.
        FireStage s=FireStage.Ignition; float heat=0f; string path="0";
        for(int t=0;t<240;t++)
        {
            bool declining=t>=180;
            heat=StageModel.HeatStep(heat,declining?0.08f:0.95f,1f,0.035f,0.03f);
            FireStage n=StageModel.Next(s,heat,declining);
            if(n!=s){s=n;path+=">"+(int)n;}
        }
        Check(path=="0>1>2>3>4","life cycle order, got "+path);

        // --- governor
        QualityGovernor g=new QualityGovernor(); g.Level=2;
        int now=100000;
        for(int i=0;i<600;i++){g.Sample(16.6f,now);now+=17;}
        Check(g.Level==2,"60 fps for 10s keeps the level (needs 12s)");
        for(int i=0;i<240;i++){g.Sample(16.6f,now);now+=17;}
        Check(g.Level==3,"stable 60 fps upgrades to ULTRA");
        for(int i=0;i<200;i++){g.Sample(50f,now);now+=50;}
        Check(g.Level<3,"20 fps downgrades");
        Check(g.UpHoldMs>12000,"a failed upgrade lengthens the next upgrade delay");
        for(int i=0;i<2000;i++){g.Sample(50f,now);now+=50;}
        Check(g.Level==0,"sustained 20 fps reaches LOW");
        for(int i=0;i<2000;i++){g.Sample(50f,now);now+=50;}
        Check(g.Level==0,"never goes below MinLevel");

        QualityGovernor sp=new QualityGovernor(); sp.Level=2; now=100000;
        for(int i=0;i<300;i++){sp.Sample(i%20==0?180f:14f,now);now+=16;}
        Check(sp.Level<2,"repeated 180ms freezes downgrade even with a good average");

        QualityGovernor man=new QualityGovernor(); man.Auto=false; man.Level=3; now=100000;
        for(int i=0;i<2000;i++){man.Sample(80f,now);now+=80;}
        Check(man.Level==3,"manual profile is never changed");
        Check(man.Fps<15f,"manual profile still measures fps");

        QualityGovernor pause=new QualityGovernor(); pause.Level=2;
        Check(pause.Sample(0f,5000)==0 && pause.Sample(5000f,6000)==0 && pause.Level==2,"pause/loading frames are ignored");

        // --- fx policy
        Check(FxPolicy.BackoffMs(0)==0 && FxPolicy.BackoffMs(1)==1500 && FxPolicy.BackoffMs(2)==3000,"backoff start");
        Check(FxPolicy.BackoffMs(5)==24000 && FxPolicy.BackoffMs(6)==30000 && FxPolicy.BackoffMs(500)==30000,"backoff is capped at 30s");
        int[] capsOut=new int[4];
        FxPolicy.LayerCaps(10,new float[]{0.5f,0.3f,0.02f,0f},capsOut);
        Check(capsOut[0]==5 && capsOut[1]==3 && capsOut[2]==1 && capsOut[3]==0,"layer caps: shares, minimum 1, disabled layer 0");
        FxPolicy.LayerCaps(0,new float[]{0.5f,0.3f,0.02f,0f},capsOut);
        Check(capsOut[0]==0 && capsOut[2]==0,"zero budget gives zero caps");

        // --- admission
        Check(!Admission.ShouldEvict(100f,10000f,5000,30000),"young fire is never evicted");
        Check(!Admission.ShouldEvict(6000f,10000f,60000,30000),"fire at similar distance is kept");
        Check(Admission.ShouldEvict(100f,10000f,60000,30000),"old far fire gives way to a near one");

        // V4 seeded, three-act director plans
        System.Collections.Generic.List<ScenarioCue> seq1=ScenarioPlanner.Build(20261110,180000,9000);
        System.Collections.Generic.List<ScenarioCue> seq2=ScenarioPlanner.Build(20261110,180000,9000);
        System.Collections.Generic.List<ScenarioCue> seq3=ScenarioPlanner.Build(20261111,180000,9000);
        Check(seq1.Count>10 && seq1.Count<=64,"scenario plan has a bounded cue count");
        bool repeat=seq1.Count==seq2.Count;
        for(int k=0;k<seq1.Count && repeat;k++)
            repeat=seq1[k].AtMs==seq2[k].AtMs && seq1[k].Act==seq2[k].Act &&
                seq1[k].Type==seq2[k].Type && seq1[k].AngleRad==seq2[k].AngleRad &&
                seq1[k].DistanceMeters==seq2[k].DistanceMeters;
        Check(repeat,"same scenario seed recreates exact cue schedule and positions");
        Check(seq1.Count>0 && seq3.Count>0 && seq1[0].AngleRad!=seq3[0].AngleRad,
            "different seed changes scene positions");
        Check(ScenarioPlanner.Act(0,180000)==1 && ScenarioPlanner.Act(60000,180000)==2 &&
            ScenarioPlanner.Act(120000,180000)==3,"story transitions at exactly three acts");
        bool bounded=true,ordered=true;
        for(int k=0;k<seq1.Count;k++)
        {
            if(seq1[k].DistanceMeters<35f || seq1[k].DistanceMeters>85f)bounded=false;
            if(k>0 && seq1[k].AtMs<=seq1[k-1].AtMs)ordered=false;
        }
        Check(bounded && ordered,"safe-distance cues are ascending and bounded");
        Check(ScanPolicy.AdjustMs(500,0,true)==900 && ScanPolicy.AdjustMs(500,1,true)==675 &&
            ScanPolicy.AdjustMs(500,2,true)==500 && ScanPolicy.AdjustMs(500,3,true)==500,
            "low-quality background scans are spaced farther apart");
        Check(ScanPolicy.AdjustMs(1000,0,false)==1000 && ScanPolicy.AdjustMs(10000,0,true)==16000,
            "scan policy disable switch and safety cap");
        Check(ScenarioPlanner.Build(1,0,9000).Count==0 && ScenarioPlanner.Build(1,90000,0).Count==0,
            "invalid planner inputs cannot spin indefinitely");

        // V5 "Feu reel": Rothermel-style wildland spread
        Check(WildfireModel.Classify("GrassLong")==WildFuel.Grass && WildfireModel.Classify("Bushes")==WildFuel.Brush &&
            WildfireModel.Classify("TreeBark")==WildFuel.Timber && WildfireModel.Classify("Tarmac")==WildFuel.None &&
            WildfireModel.Classify("Concrete")==WildFuel.None && WildfireModel.Classify("Water")==WildFuel.None,"fuel from surface material");
        float calm=WildfireModel.SpreadRate(WildFuel.Grass,0f,1f,0f,0f,10);
        float gale=WildfireModel.SpreadRate(WildFuel.Grass,10f,1f,0f,0f,10);
        Check(calm>1f && calm<3f,"calm grass fire ~2 m/min");
        Check(gale>20f && gale<60f,"grass fire in 10 m/s wind ~30 m/min ("+gale.ToString("0")+")");
        Check(WildfireModel.SpreadRate(WildFuel.Grass,10f,-1f,0f,0f,10)<calm,"backing fire into the wind is slow");
        Check(WildfireModel.SpreadRate(WildFuel.Brush,0f,1f,0.58f,0f,10)>WildfireModel.SpreadRate(WildFuel.Brush,0f,1f,0f,0f,10)*2f,"fire runs uphill");
        Check(WildfireModel.SpreadRate(WildFuel.Brush,0f,1f,-0.4f,0f,10)<WildfireModel.SpreadRate(WildFuel.Brush,0f,1f,0f,0f,10),"fire creeps downhill");
        Check(WildfireModel.SpreadRate(WildFuel.Grass,5f,1f,0f,0.8f,10)<WildfireModel.SpreadRate(WildFuel.Grass,5f,1f,0f,0f,10)*0.1f,"rain nearly stops it");
        Check(WildfireModel.SpreadRate(WildFuel.Grass,5f,1f,0f,0f,2)<WildfireModel.SpreadRate(WildFuel.Grass,5f,1f,0f,0f,14),"slower at night");
        Check(WildfireModel.SpreadRate(WildFuel.None,12f,1f,1f,0f,14)==0f,"asphalt never burns");
        Check(WildfireModel.StepDelayMs(6f,30f)==12000 && WildfireModel.StepDelayMs(6f,0f)==120000,"time per step from rate of spread");
        Check(WildfireModel.SpotChance(3f,40)==0f && WildfireModel.SpotChance(12f,40)>0.3f,"embers only in strong wind");
        Check(WildfireModel.SpotDistance(10f,0)==80f && WildfireModel.SpotDistance(10f,1)==300f,"spot fires 80-300 m ahead in 10 m/s");

        Console.WriteLine("LOGIC_TESTS passed="+passed+" failed="+failed);
        return failed==0?0:1;
    }
}
