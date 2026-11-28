// InfernoPulse V3 - Cinematic Director: an optional scripted camera that films the most interesting fire.
// Six shot types, automatic cuts, wall avoidance, letterbox, slow motion on explosions.
// StopDirector always gives the camera, time scale, streaming focus and invincibility back.
using System;
using GTA;
using GTA.Math;
using GTA.Native;

public sealed partial class InfernoPulseChaos
{
    private const int ShotOrbit=0,ShotHero=1,ShotCrane=2,ShotDrone=3,ShotWitness=4,ShotChase=5;

    private bool directorAllowed,directorOn,dirLetterbox,dirSlowMo,dirInvincible,dirPrevInvincible,dirFocusSet,slowMoOn;
    private int dirCam,dirShot=-1,dirShotStart,dirShotMs,dirNextCheck,dirNoTargetSince,dirShots,slowMoEndsAt,nextSlowMoAt;
    private float dirAngle,dirSign,dirPull;
    private Vector3 dirLastPos;
    private Cluster dirTarget;

    private void ReadDirectorConfig(ScriptSettings c)
    {
        directorAllowed=c.GetValue("Director","Enabled",true);
        dirShotMs=Limit(c.GetValue("Director","ShotSeconds",7),3,30)*1000;
        dirLetterbox=c.GetValue("Director","Letterbox",true);
        dirSlowMo=c.GetValue("Director","SlowMotionOnExplosions",true);
        dirInvincible=c.GetValue("Director","PlayerInvincibleWhileFilming",true);
    }

    private Cluster PickDirectorTarget()
    {
        Cluster best=null;
        float bestScore=0f;
        for(int i=0;i<clusters.Count;i++)
        {
            Cluster c=clusters[i];
            float d2=SqDist(c.Origin,playerPos);
            if(d2>250f*250f)continue;
            float score=(0.3f+c.Heat)*(1f+c.Flames.Count*0.05f)/(1f+(float)Math.Sqrt(d2)/120f);
            if(c.Firestorm)score*=1.6f;
            if(c.Stage==FireStage.Smolder)score*=0.2f;
            if(score>bestScore){bestScore=score;best=c;}
        }
        return best;
    }

    private void ToggleDirector(int now)
    {
        if(directorOn)
        {
            StopDirector(false);
            Message("~b~Cinematic camera:~w~ OFF");
            return;
        }
        if(!directorAllowed){Message("~y~Cinematic camera disabled in the ini file.");return;}
        Cluster target=PickDirectorTarget();
        if(target==null){Message("~y~Cinematic camera:~w~ no fire to film within 250 m.");return;}
        dirCam=Function.Call<int>(Hash.CREATE_CAM,"DEFAULT_SCRIPTED_CAMERA",true);
        directorOn=true;
        dirTarget=target;dirShot=-1;dirNoTargetSince=0;dirNextCheck=now+500;
        NextShot(now,-1);
        DirectorFrame(now);   // place the camera before it is shown
        Function.Call(Hash.SET_CAM_ACTIVE,dirCam,true);
        Function.Call(Hash.RENDER_SCRIPT_CAMS,true,true,900,true,false,0);
        if(dirInvincible)
        {
            dirPrevInvincible=Game.Player.IsInvincible;
            Game.Player.IsInvincible=true;
        }
        Message("~b~Cinematic camera:~w~ ON (Shift+"+keyDirector+" to go back to the game)");
    }

    // immediate=true is the cleanup path: hard cut back to the game camera.
    private void StopDirector(bool immediate)
    {
        if(!directorOn)return;
        directorOn=false;
        dirTarget=null;
        EndSlowMo();
        Function.Call(Hash.RENDER_SCRIPT_CAMS,false,!immediate,immediate?0:800,true,false,0);
        if(!staleHandles)Function.Call(Hash.DESTROY_CAM,dirCam,false);
        dirCam=0;
        Function.Call(Hash.CLEAR_FOCUS);
        dirFocusSet=false;
        if(dirInvincible)Game.Player.IsInvincible=dirPrevInvincible;
    }

    private void SlowMo()
    {
        int real=Environment.TickCount;
        if(!dirSlowMo || slowMoOn || real-nextSlowMoAt<0)return;
        slowMoOn=true;
        slowMoEndsAt=real+1700;      // real time: game time is slowed
        nextSlowMoAt=real+9000;
        Game.TimeScale=0.35f;
    }

    private void EndSlowMo()
    {
        if(!slowMoOn)return;
        slowMoOn=false;
        Game.TimeScale=1f;
    }

    // An explosion or a firestorm: cut to it at once, in slow motion.
    private void DirectorOnEvent(Cluster source,int now)
    {
        if(source!=null && !source.Removed && SqDist(source.Origin,playerPos)<250f*250f)
        {
            dirTarget=source;
            NextShot(now,rng.Next(2)==0?ShotHero:ShotOrbit);
        }
        SlowMo();
    }

    private void NextShot(int now,int forced)
    {
        Cluster c=dirTarget;
        int shot=forced;
        if(shot<0)
        {
            if(c.Target!=null && c.Mobile)shot=ShotChase;
            else
            {
                float d2=SqDist(c.Origin,playerPos);
                bool witnessOk=d2>15f*15f && d2<90f*90f;
                do{shot=rng.Next(5);}while(shot==dirShot || (shot==ShotWitness && !witnessOk));
            }
        }
        dirShot=shot;dirShotStart=now;dirPull=1f;
        Vector3 toPlayer=playerPos-c.Origin;
        float spread=shot==ShotHero?0.9f:6.28f;   // the low hero shot stays on the player's side of the fire
        dirAngle=(float)Math.Atan2(toPlayer.Y,toPlayer.X)+((float)rng.NextDouble()-0.5f)*spread;
        dirSign=rng.Next(2)==0?1f:-1f;
        Function.Call(Hash.SHAKE_CAM,dirCam,"HAND_SHAKE",0.25f+0.6f*c.Heat);
        dirShots++;
    }

    // Never film from inside a wall: pull the camera in front of whatever blocks the view.
    private Vector3 KeepInSight(Vector3 look,Vector3 pos)
    {
        RaycastResult ray=World.Raycast(look,pos,IntersectFlags.Map,null);
        float k=1f;
        if(ray.DidHit)
        {
            float full=look.DistanceTo(pos);
            if(full>1f)k=Math.Max(0.15f,(look.DistanceTo(ray.HitPosition)-0.8f)/full);
        }
        dirPull=k<dirPull?k:dirPull+(k-dirPull)*0.04f;   // snap in, ease back out
        return look+(pos-look)*dirPull;
    }

    private void DirectorFrame(int now)
    {
        if(now>=dirNextCheck)
        {
            dirNextCheck=now+500;
            if(player.IsDead || Game.IsCutsceneActive){StopDirector(true);return;}
            if(dirTarget==null || dirTarget.Removed || SqDist(dirTarget.Origin,playerPos)>300f*300f)
            {
                Cluster next=PickDirectorTarget();
                if(next!=null){dirNoTargetSince=0;dirTarget=next;NextShot(now,-1);}
                else
                {
                    if(dirNoTargetSince==0)dirNoTargetSince=now;
                    if(now-dirNoTargetSince>4000)
                    {
                        StopDirector(false);
                        Message("~b~Cinematic camera:~w~ no more fires, back to the game.");
                        return;
                    }
                }
            }
            // far shots need the world streamed around the camera, not around the player
            if(SqDist(dirLastPos,playerPos)>80f*80f)
            {
                dirFocusSet=true;
                Function.Call(Hash.SET_FOCUS_POS_AND_VEL,dirLastPos.X,dirLastPos.Y,dirLastPos.Z,0f,0f,0f);
            }
            else if(dirFocusSet)
            {
                dirFocusSet=false;
                Function.Call(Hash.CLEAR_FOCUS);
            }
        }
        Function.Call(Hash.HIDE_HUD_AND_RADAR_THIS_FRAME);
        if(dirLetterbox)
        {
            Function.Call(Hash.DRAW_RECT,0.5f,0.055f,1f,0.11f,0,0,0,255,false);
            Function.Call(Hash.DRAW_RECT,0.5f,0.945f,1f,0.11f,0,0,0,255,false);
        }
        Cluster c=dirTarget;
        if(c==null || c.Removed)return;   // hold the last frame until a new target is found
        if(now-dirShotStart>=dirShotMs)
        {
            Cluster next=PickDirectorTarget();
            if(next!=null)c=dirTarget=next;
            NextShot(now,-1);
        }

        float t=(now-dirShotStart)*0.001f,u=Math.Min(1f,t/(dirShotMs*0.001f)),heat=c.Heat;
        Vector3 fire=c.Origin,look,pos;
        float fov;
        switch(dirShot)
        {
            case ShotHero:   // low angle, looking up at the flames, slow push-in
            {
                float r=10f+6f*heat;
                pos=fire+new Vector3((float)Math.Cos(dirAngle)*r,(float)Math.Sin(dirAngle)*r,0.6f);
                look=fire+new Vector3(0f,0f,4f+5f*heat);
                fov=52f-12f*u;
                break;
            }
            case ShotCrane:  // rises from the ground to above the smoke
            {
                float a=dirAngle+dirSign*0.1f*t,r=18f+10f*heat,rise=u*u*(3f-2f*u);
                pos=fire+new Vector3((float)Math.Cos(a)*r,(float)Math.Sin(a)*r,1.5f+(26f+10f*heat)*rise);
                look=fire+new Vector3(0f,0f,3f);
                fov=55f;
                break;
            }
            case ShotDrone:  // high above, drifting with the wind over the smoke column
            {
                float drift=-18f+3f*t;
                pos=fire+new Vector3(wind.X*drift+2f,wind.Y*drift+2f,48f+14f*heat);
                look=fire;
                fov=60f;
                break;
            }
            case ShotWitness:   // telephoto from behind the player, fire compressed in the background
            {
                Vector3 dir=fire-playerPos;
                dir.Z=0f;
                dir.Normalize();
                pos=playerPos-dir*4.5f+new Vector3(-dir.Y*1.2f,dir.X*1.2f,1.9f);
                look=fire+new Vector3(0f,0f,3f+3f*heat);
                fov=34f-4f*u;
                break;
            }
            case ShotChase:  // follows a burning vehicle that is still driving
            {
                if(c.Target==null || !c.Mobile){NextShot(now,-1);return;}
                pos=c.Target.GetOffsetPosition(new Vector3(-2.8f,-8.5f,2.6f));
                look=fire+new Vector3(0f,0f,1f);
                fov=50f;
                break;
            }
            default:         // orbit around the fire
            {
                float a=dirAngle+dirSign*0.22f*t,r=16f+20f*heat;
                pos=fire+new Vector3((float)Math.Cos(a)*r,(float)Math.Sin(a)*r,5f+7f*heat);
                look=fire+new Vector3(0f,0f,2.5f+4f*heat);
                fov=46f;
                break;
            }
        }
        pos=KeepInSight(look,pos);
        dirLastPos=pos;
        Function.Call(Hash.SET_CAM_COORD,dirCam,pos.X,pos.Y,pos.Z);
        Function.Call(Hash.POINT_CAM_AT_COORD,dirCam,look.X,look.Y,look.Z);
        Function.Call(Hash.SET_CAM_FOV,dirCam,fov);
    }
}
