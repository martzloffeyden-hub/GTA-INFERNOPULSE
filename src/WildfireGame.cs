// InfernoPulse V5 "Feu reel": the fire front advances at the real rate of spread of what is
// under it. Grass runs, brush and forest burn slower, asphalt, concrete, sand and water stop it.
// It races uphill and downwind, backs slowly into the wind, dies in the rain and slows at night.
// In strong wind the inferno throws embers that start spot fires far ahead.
using System;
using GTA;
using GTA.Chrono;
using GTA.Math;

public sealed partial class InfernoPulseChaos
{
    private bool realisticFire=true;
    private int fuelBlocked,embersLanded;
    private bool emberNoticeShown;

    private WildFuel FuelAt(Vector3 p)
    {
        RaycastResult r=World.Raycast(p+new Vector3(0f,0f,2.5f),p-new Vector3(0f,0f,3f),IntersectFlags.Map);
        return r.DidHit?WildfireModel.Classify(r.MaterialHash.ToString()):WildFuel.None;
    }

    private void GrowWildfire(Cluster c,int now)
    {
        int hour=GameClock.Hour;
        double windAngle=Math.Atan2(wind.Y,wind.X);
        Flame source=c.Flames[rng.Next(c.Flames.Count)];
        for(int j=0;j<3 && c.Flames.Count>5;j++)
        {   // the front is on the outside edge
            Flame candidate=c.Flames[rng.Next(c.Flames.Count)];
            if(FlatSqDist(candidate.Pos,c.Origin)>FlatSqDist(source.Pos,c.Origin))source=candidate;
        }
        WildFuel here=FuelAt(source.Pos);
        float head=WildfireModel.SpreadRate(here==WildFuel.None?WildFuel.Grass:here,windSpeed,1f,0f,rain,hour);
        c.NextGrow=now+WildfireModel.StepDelayMs(spreadStep,head)+rng.Next(0,600);

        int wanted=c.Stage==FireStage.Inferno?2:1,grown=0;
        for(int attempt=0;attempt<8 && grown<wanted && CanAdd(c);attempt++)
        {
            float step=spreadStep*(0.6f+0.8f*(float)rng.NextDouble());
            double angle=windSpeed>1.5f && rng.Next(100)<60?windAngle+(rng.NextDouble()-0.5)*1.3:rng.NextDouble()*2*Math.PI;
            Vector3 point=source.Pos+new Vector3(step*(float)Math.Cos(angle),step*(float)Math.Sin(angle),0f);
            if(FlatSqDist(point,c.Origin)>maxRadius*maxRadius)continue;
            point=AdjustToGround(point,source.Pos.Z);
            if(AnyFlameNear(point,2.4f) || FireCount(point,2.1f)>8)continue;
            if(SqDist(point,playerPos)>caps.Unload*caps.Unload)continue;
            WildFuel f=FuelAt(point);
            if(f==WildFuel.None){fuelBlocked++;continue;}       // firebreak: road, concrete, rock, water
            float tanSlope=(point.Z-source.Pos.Z)/Math.Max(1f,step);
            float align=(float)Math.Cos(angle-windAngle);
            float r=WildfireModel.SpreadRate(f,windSpeed,align,tanSlope,rain,hour);
            float best=WildfireModel.SpreadRate(f,windSpeed,1f,Math.Max(0f,tanSlope),rain,hour);
            if(best<=0f || rng.NextDouble()>r/best)continue;    // the head outruns the flanks and the back
            if(Add(c,point,now)!=null)grown++;
        }

        if(c.Stage==FireStage.Inferno && rng.NextDouble()<WildfireModel.SpotChance(windSpeed,c.Flames.Count))
            SpotEmber(c,now);
    }

    // An ember lands downwind; it only catches where there is something to burn.
    private void SpotEmber(Cluster c,int now)
    {
        float d=c.Radius+WildfireModel.SpotDistance(windSpeed,rng.NextDouble());
        Vector3 pos=c.Origin+new Vector3(wind.X*d+Jitter(15f),wind.Y*d+Jitter(15f),0f);
        Vector3 ground;
        if(!GroundAt(pos,c.Origin.Z,60f,out ground) || FuelAt(ground)==WildFuel.None)return;
        if(SqDist(ground,playerPos)>caps.Unload*caps.Unload)return;
        if(NewGroundCluster(ground,now,true)==null)return;
        embersLanded++;
        LogInfo("EMBER spot fire "+(int)d+" m downwind wind="+windSpeed.ToString("0.0"));
        if(notifications && !emberNoticeShown)
        {
            emberNoticeShown=true;
            Message("~o~Fire jumps~w~: the wind carries embers, a new blaze started "+(int)d+" m.");
        }
    }
}
