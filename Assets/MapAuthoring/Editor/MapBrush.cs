using System;
using UnityEngine;
namespace KingOrDeath.Mapping.Editor {
    public enum BrushShape { Soft,Hard,Noise,Ridge,Square }
    public enum SculptMode { Raise,Smooth,Flatten,Noise,Terrace }
    [Serializable] public class MapBrush {
        public float radius=9,strength=.55f,hardness=.25f,rotation,noiseScale=.16f,noiseAmount=.35f,heightRate=7,targetHeight=8,terraceStep=2;
        public float minSlope=0,maxSlope=90,minHeight=-100,maxHeight=1000;
        public int seed=329;public BrushShape shape;public SculptMode sculpt;
        public TerrainLayer[] layers=new TerrainLayer[5];public float[] weights={.40f,.25f,.15f,.12f,.08f};
        public float Mask(Vector3 world,Vector3 center){
            var delta=Quaternion.Euler(0,-rotation,0)*(world-center);float x=delta.x/Mathf.Max(.1f,radius),z=delta.z/Mathf.Max(.1f,radius);
            float r=shape==BrushShape.Square?Mathf.Max(Mathf.Abs(x),Mathf.Abs(z)):Mathf.Sqrt(x*x+z*z);if(r>=1)return 0;
            float edge=shape==BrushShape.Hard?.95f:Mathf.Clamp(hardness,0,.95f);
            float t=1-Mathf.InverseLerp(edge,1,r);float value=t*t*(3-2*t);
            float noise=Mathf.PerlinNoise(world.x*noiseScale+seed*.137f,world.z*noiseScale+seed*.731f);
            if(shape==BrushShape.Noise)value*=Mathf.Lerp(.15f,1,noise);
            if(shape==BrushShape.Ridge)value*=Mathf.Exp(-x*x*12);
            return Mathf.Clamp01(value);
        }
        public bool Accept(Terrain terrain,Vector3 p){
            var local=p-terrain.transform.position;var size=terrain.terrainData.size;
            float slope=terrain.terrainData.GetSteepness(Mathf.Clamp01(local.x/size.x),Mathf.Clamp01(local.z/size.z));
            float h=terrain.SampleHeight(p)+terrain.transform.position.y;
            return slope>=minSlope&&slope<=maxSlope&&h>=minHeight&&h<=maxHeight;
        }
        public float SculptHeight(float height,float average,Vector3 world,Vector3 center,float dt,bool lower){
            float mask=Mask(world,center);float gain=1-Mathf.Exp(-strength*5*dt*mask);
            switch(sculpt){
                case SculptMode.Smooth:return Mathf.Lerp(height,average,gain);
                case SculptMode.Flatten:return Mathf.Lerp(height,targetHeight,gain);
                case SculptMode.Terrace:return Mathf.Lerp(height,Mathf.Round(height/Mathf.Max(.1f,terraceStep))*Mathf.Max(.1f,terraceStep),gain);
                case SculptMode.Noise:return height+(Mathf.PerlinNoise(world.x*noiseScale+seed,world.z*noiseScale+seed*.31f)-.5f)*2*heightRate*strength*dt*mask;
                default:return height+(lower?-1:1)*heightRate*strength*dt*mask;
            }
        }
        // Convex blend keeps all channels normalized, including the fifth layer across a URP terrain pass.
        public static void Mix(float[] original,float[] target,float opacity,float[] result){
            if(opacity<=0){Array.Copy(original,result,original.Length);return;}
            float sum=0;for(int i=0;i<target.Length;i++)sum+=Mathf.Max(0,target[i]);
            if(sum<=1e-6f){Array.Copy(original,result,original.Length);return;}
            float total=0;for(int i=0;i<result.Length;i++){result[i]=Mathf.Lerp(original[i],Mathf.Max(0,target[i])/sum,Mathf.Clamp01(opacity));total+=result[i];}
            for(int i=0;i<result.Length;i++)result[i]/=Mathf.Max(1e-6f,total);
        }
        public void Sculpt(Terrain terrain,Vector3 center,float dt,bool lower){
            var data=terrain.terrainData;int res=data.heightmapResolution;var origin=terrain.transform.position;var size=data.size;
            BoundsPatch(center,origin,size,res,true,out int x0,out int z0,out int w,out int h);if(w<1||h<1)return;
            int px=Mathf.Max(0,x0-1),pz=Mathf.Max(0,z0-1),pw=Mathf.Min(res,x0+w+1)-px,ph=Mathf.Min(res,z0+h+1)-pz;
            var source=data.GetHeights(px,pz,pw,ph);var values=new float[h,w];
            for(int z=0;z<h;z++)for(int x=0;x<w;x++){
                int sx=x0+x-px,sz=z0+z-pz;float height=source[sz,sx]*size.y+origin.y;
                var p=new Vector3(origin.x+(x0+x)/(float)(res-1)*size.x,height,origin.z+(z0+z)/(float)(res-1)*size.z);
                float avg=0;for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++)avg+=source[Mathf.Clamp(sz+dz,0,ph-1),Mathf.Clamp(sx+dx,0,pw-1)];avg=avg/9*size.y+origin.y;
                values[z,x]=Mathf.Clamp01(((Accept(terrain,p)?SculptHeight(height,avg,p,center,dt,lower):height)-origin.y)/size.y);
            }data.SetHeightsDelayLOD(x0,z0,values);
        }
        public void Paint(Terrain terrain,Vector3 center,float dt,bool smooth){
            var data=terrain.terrainData;int res=data.alphamapResolution,n=data.alphamapLayers;if(n<1)return;
            BoundsPatch(center,terrain.transform.position,data.size,res,false,out int x0,out int z0,out int w,out int h);if(w<1||h<1)return;
            int px=Mathf.Max(0,x0-1),pz=Mathf.Max(0,z0-1),pw=Mathf.Min(res,x0+w+1)-px,ph=Mathf.Min(res,z0+h+1)-pz;
            var source=data.GetAlphamaps(px,pz,pw,ph);var values=new float[h,w,n];var original=new float[n];var target=new float[n];var mixed=new float[n];
            var ids=new int[5];for(int i=0;i<5;i++)ids[i]=layers[i]?Array.IndexOf(data.terrainLayers,layers[i]):-1;
            if(!smooth){bool any=false;for(int i=0;i<5;i++)if(ids[i]>=0&&weights[i]>0)any=true;if(!any)return;}
            for(int z=0;z<h;z++)for(int x=0;x<w;x++){
                var p=terrain.transform.position+new Vector3((x0+x+.5f)/res*data.size.x,0,(z0+z+.5f)/res*data.size.z);
                int sx=x0+x-px,sz=z0+z-pz;Array.Clear(target,0,n);for(int l=0;l<n;l++)original[l]=source[sz,sx,l];
                if(smooth){for(int l=0;l<n;l++)for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++)target[l]+=source[Mathf.Clamp(sz+dz,0,ph-1),Mathf.Clamp(sx+dx,0,pw-1),l]/9;}
                else for(int i=0;i<5;i++)if(ids[i]>=0){float variation=Mathf.Lerp(1,.25f+1.5f*Mathf.PerlinNoise(p.x*noiseScale+seed+i*17.3f,p.z*noiseScale+i*31.7f),noiseAmount);target[ids[i]]+=Mathf.Max(0,weights[i])*variation;}
                float opacity=Accept(terrain,p)?1-Mathf.Exp(-strength*6*dt*Mask(p,center)):0;Mix(original,target,opacity,mixed);
                for(int l=0;l<n;l++)values[z,x,l]=mixed[l];
            }data.SetAlphamaps(x0,z0,values);
        }
        void BoundsPatch(Vector3 c,Vector3 origin,Vector3 size,int res,bool height,out int x,out int z,out int w,out int h){
            float grid=height?res-1:res;
            float extent=radius;if(shape==BrushShape.Square){float angle=rotation*Mathf.Deg2Rad;extent*=Mathf.Abs(Mathf.Cos(angle))+Mathf.Abs(Mathf.Sin(angle));}
            x=Mathf.Clamp(Mathf.FloorToInt((c.x-extent-origin.x)/size.x*grid),0,res-1);z=Mathf.Clamp(Mathf.FloorToInt((c.z-extent-origin.z)/size.z*grid),0,res-1);
            int right=Mathf.Clamp(Mathf.CeilToInt((c.x+extent-origin.x)/size.x*grid)+1,0,res),top=Mathf.Clamp(Mathf.CeilToInt((c.z+extent-origin.z)/size.z*grid)+1,0,res);w=Mathf.Max(0,right-x);h=Mathf.Max(0,top-z);
        }
    }
}
