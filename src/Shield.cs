// Part of the InfernoPulseChaos partial class.
// Fires, burning cars and explosions of this mod hurt NPCs only: while a fire of the mod is near,
// the player and his car are fire- and explosion-proof. Proofs are removed only if this mod set them.
using GTA;
using GTA.Math;
using GTA.Native;

public sealed partial class InfernoPulseChaos
{
    private bool shielded;
    private Vehicle shieldCar;
    private int nextShield;

    private bool NearMyFire(Vector3 at)
    {
        if(meteors.Count>0)return true;
        for(int i=0;i<clusters.Count;i++)
        {
            Cluster c=clusters[i];
            float r=c.Radius+40f;
            if(SqDist(at,c.Origin)<r*r)return true;
        }
        return false;
    }

    private void ShieldTick(int now)
    {
        if(now<nextShield)return;
        nextShield=now+250;
        Shield(NearMyFire(playerPos));
    }

    private void Shield(bool near)
    {
        Ped me=Game.Player.Character;
        if(me==null || !me.Exists())return;
        Vehicle car=me.CurrentVehicle;
        if(shieldCar!=null && (!near || car==null || shieldCar.Handle!=car.Handle)){Proof(shieldCar,false);shieldCar=null;}
        if(near)
        {
            Proof(me,true);
            if(car!=null){Proof(car,true);shieldCar=car;}
            if(me.IsOnFire)Function.Call(Hash.STOP_ENTITY_FIRE,me.Handle);
            shielded=true;
        }
        else if(shielded){Proof(me,false);shielded=false;}
    }

    private static void Proof(Entity e,bool on)
    {
        if(e==null || !e.Exists())return;
        e.IsFireProof=on;
        e.IsExplosionProof=on;
    }
}
