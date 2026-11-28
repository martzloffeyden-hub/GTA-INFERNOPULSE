// InfernoPulse V5 "Feu reel" - wildland fire spread after Rothermel, simplified.
// NO GTA references: compiled with tests\LogicTests.cs by BUILD_AND_CHECK.ps1.
using System;

public enum WildFuel { None=0, Grass=1, Brush=2, Timber=3, Urban=4 }

public static class WildfireModel
{
    // What burns under a flame, from the GTA surface material name (MaterialHash enum).
    public static WildFuel Classify(string material)
    {
        string m=(material??"").ToLowerInvariant();
        if(m.Contains("grass")||m.Contains("hay"))return WildFuel.Grass;
        if(m.Contains("bush")||m.Contains("twig")||m.Contains("leaves"))return WildFuel.Brush;
        if(m.Contains("bark")||m.Contains("wood"))return WildFuel.Timber;
        if(m.Contains("paper")||m.Contains("cardboard")||m.Contains("carpet")||m.Contains("plastic")||m.Contains("fibreglass")||
           m.Contains("tarpaulin")||m.Contains("foam")||m.Contains("leather")||m.Contains("linoleum")||m.Contains("rubber"))return WildFuel.Urban;
        return WildFuel.None; // tarmac, concrete, rock, sand, dirt, water, metal, glass...
    }

    // Rate of spread with no wind on flat dry ground (m/min).
    public static float BaseRate(WildFuel f)
    {
        switch(f)
        {
            case WildFuel.Grass: return 1.8f;
            case WildFuel.Brush: return 0.9f;
            case WildFuel.Timber: return 0.4f;
            case WildFuel.Urban: return 0.25f;
            default: return 0f;
        }
    }

    private static float WindCoeff(WildFuel f)
    {
        switch(f)
        {
            case WildFuel.Grass: return 0.55f;
            case WildFuel.Brush: return 0.4f;
            case WildFuel.Timber: return 0.25f;
            default: return 0.1f;
        }
    }

    // R = R0 (1 + phiW + phiS) x moisture. align = cos(angle between spread and wind), tanSlope > 0 uphill.
    public static float SpreadRate(WildFuel f,float windMs,float align,float tanSlope,float rain,int hour)
    {
        float r0=BaseRate(f);
        if(r0<=0f)return 0f;
        float phiW=align>0f?WindCoeff(f)*(float)Math.Pow(Math.Max(0f,windMs),1.5)*align:0f;
        float phiS=tanSlope>0f?5f*tanSlope*tanSlope:0f;
        float r=r0*(1f+phiW+phiS);
        if(tanSlope<0f)r*=Math.Max(0.4f,1f+2f*tanSlope);   // fire runs uphill, creeps downhill
        if(align<-0.3f)r*=0.5f;                             // backing fire into the wind
        float wet=1f-Math.Min(1f,Math.Max(0f,rain)*1.4f);
        r*=wet*wet;
        if(hour>=21||hour<6)r*=0.6f;                        // night dew
        else if(hour>=12&&hour<17)r*=1.15f;                 // hot dry afternoon
        return r;
    }

    // Time for the head of the fire to cover one step.
    public static int StepDelayMs(float stepMeters,float rateMPerMin)
    {
        if(rateMPerMin<=0.01f)return 120000;
        int ms=(int)(stepMeters/rateMPerMin*60000f);
        return ms<800?800:(ms>120000?120000:ms);
    }

    // Burning embers carried by the wind start spot fires ahead of the front.
    public static float SpotChance(float windMs,int flames)
    {
        if(windMs<5f)return 0f;
        float p=(windMs-5f)/20f*Math.Min(1f,flames/20f);
        return p>0.35f?0.35f:p;
    }

    public static float SpotDistance(float windMs,double roll)
    {
        return windMs*(8f+22f*(float)roll);
    }
}
