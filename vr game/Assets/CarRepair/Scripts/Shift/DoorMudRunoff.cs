using UnityEngine;

namespace CarRepair
{
    // Each half of the texture holds one flank, in longitudinal and vertical metres.
    // Transport stays on the panel and cannot cross through to the other door.
    internal sealed class DoorMudRunoff
    {
        const int Columns=256, Rows=80;
        const float Step=1f/30f;
        readonly float[] sediment=new float[Columns*Rows*2];
        readonly float[] flow=new float[Columns*2];
        readonly float[] lane=new float[Columns*2];
        readonly Color32[] pixels=new Color32[Columns*Rows*2];
        readonly bool[] active=new bool[Columns*2];
        readonly Bounds volume;
        float pending;
        bool flowing;
        internal Texture2D Map { get; }

        internal DoorMudRunoff(Bounds bounds)
        {
            volume=bounds;
            Map=new Texture2D(Columns,Rows*2,TextureFormat.RGBA32,false,true) {
                name="Door slurry and runoff tracks",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear
            };
            for(int column=0;column<lane.Length;column++)
            {
                float channel=Mathf.PerlinNoise(column*.39f,12.7f)*.72f+
                    Mathf.PerlinNoise(column*.13f,.81f)*.28f;
                lane[column]=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.33f,.65f,channel));
                float metresPerSecond=Mathf.Lerp(.13f,.51f,lane[column]);
                flow[column]=Mathf.Min(.98f,metresPerSecond*Step*Rows/bounds.size.y);
            }
            Upload();
        }

        internal void Loosen(Vector3 point,float radius,SedanMud.SurfaceSample[] surface,int width,int height,int depth,Vector3 cell)
        {
            Vector3 at=point-volume.min;
            int side=point.x>volume.center.x ? 1 : 0;
            int hitX=Mathf.Clamp((int)(at.x*width/volume.size.x),0,width-1);
            int first=Mathf.Clamp(Mathf.FloorToInt((at.z-radius)*Columns/volume.size.z),0,Columns-1);
            int last=Mathf.Clamp(Mathf.CeilToInt((at.z+radius)*Columns/volume.size.z),0,Columns-1);
            int bottom=Mathf.Clamp(Mathf.FloorToInt((at.y-radius)*Rows/volume.size.y),0,Rows-1);
            int top=Mathf.Clamp(Mathf.CeilToInt((at.y+radius)*Rows/volume.size.y),0,Rows-1);
            float radiusSquared=radius*radius;
            for(int col=first;col<=last;col++)
            {
                float dz=((col+.5f)*volume.size.z/Columns-at.z)/radius;
                int channel=side*Columns+col;
                int z=(int)((col+.5f)*depth/Columns);
                for(int row=bottom;row<=top;row++)
                {
                    float dy=((row+.5f)*volume.size.y/Rows-at.y)/radius;
                    float weight=1-dy*dy-dz*dz;
                    if(weight<=0) continue;
                    int y=(int)((row+.5f)*height/Rows);
                    var voxel=new Vector3((hitX+.5f)*cell.x,(y+.5f)*cell.y,(z+.5f)*cell.z);
                    int previous=surface[hitX+width*(y+height*z)].clean;
                    // Only soil lifted by this spray can enter the runoff.
                    float removed=(SedanMud.RinseValue(at-voxel,radiusSquared)-previous)/255f;
                    int i=(side*Rows+row)*Columns+col;
                    float rim=Mathf.Clamp01(1-Mathf.Abs(dy+.60f)*1.7f);
                    float pickup=removed*Mathf.Min(1,weight*4)*(.74f+.72f*rim)*(.34f+.82f*lane[channel]);
                    if(pickup<.008f) continue;
                    sediment[i]=Mathf.Min(1,sediment[i]+pickup);
                    active[channel]=true;
                    flowing=true;
                }
            }
        }

        internal void Advance(float dt)
        {
            if(!flowing) return;
            pending+=dt;
            if(pending<Step) return;
            int steps=Mathf.Min(8,Mathf.FloorToInt(pending/Step));
            pending%=Step;
            for(int tick=0;tick<steps && flowing;tick++)
            {
                flowing=false;
                for(int channel=0;channel<active.Length;channel++)
                {
                    if(!active[channel]) continue;
                    int index=(channel/Columns)*Rows*Columns+channel%Columns;
                    bool moving=false;
                    for(int y=0;y<Rows;y++,index+=Columns)
                    {
                        float above=y+1<Rows ? sediment[index+Columns] : 0;
                        float amount=Mathf.Lerp(sediment[index],above,flow[channel])*.982f-.0009f;
                        if(amount<.003f) amount=0;
                        sediment[index]=amount;
                        pixels[index].r=(byte)Mathf.RoundToInt(amount*255);
                        // The trickle carries a little surface dirt away even below the direct jet.
                        float scour=Mathf.Clamp01(amount*1.8f)*(.16f+.56f*lane[channel]);
                        pixels[index].g=(byte)Mathf.Max(pixels[index].g,Mathf.RoundToInt(scour*255));
                        moving|=amount>0;
                    }
                    active[channel]=moving;
                    flowing|=moving;
                }
            }
            Upload();
        }

        void Upload()
        {
            Map.SetPixelData(pixels,0);
            Map.Apply(false,false);
        }
    }
}
