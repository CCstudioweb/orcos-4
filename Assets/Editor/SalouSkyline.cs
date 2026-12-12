using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

// Distant set dressing, not traversable track. Compress the distance to the park
// along the NE sightline so the silhouettes read from the playable marina.
public static class SalouSkyline
{
    const string Dir="Assets/SalouDetail/";
    enum Finish { Red, White, Blue, Steel }

    sealed class Steelwork
    {
        readonly List<Vector3> v = new();
        readonly List<int>[] indices = {new(),new(),new(),new()};

        // An open tube with a continuous frame along the line. The views are
        // broadside; all three tracks follow vertical profiles with a depth offset.
        void Tube(List<Vector3> path,float radius,Finish finish,int sides)
        {
            var tris=indices[(int)finish];
            for(int j=0;j<path.Count;j++)
            {
                var tangent=(path[Min(j+1,path.Count-1)]-path[Max(0,j-1)]).normalized;
                var side=Vector3.Cross(tangent,Vector3.forward);
                if(side.sqrMagnitude<.0001f) side=Vector3.Cross(tangent,Vector3.right);
                side.Normalize();
                var up=Vector3.Cross(tangent,side);
                int start=v.Count;
                for(int i=0;i<sides;i++)
                {
                    float angle=2*PI*i/sides;
                    v.Add(path[j]+radius*(side*Cos(angle)+up*Sin(angle)));
                    if(j==0) continue;
                    int a=start+i,b=start+(i+1)%sides;
                    tris.AddRange(new[]{a-sides,b-sides,b,a-sides,b,a});
                }
            }
        }

        public void Beam(Vector3 a,Vector3 b,float r,Finish finish)
        {
            if((a-b).sqrMagnitude>.001f) Tube(new List<Vector3>{a,b},r,finish,6);
        }

        public void Track(List<Vector3> path,Finish finish,float radius)
        {
            var inner=new List<Vector3>();
            var outer=new List<Vector3>();
            for(int j=0;j<path.Count;j++)
            {
                var tangent=path[Min(j+1,path.Count-1)]-path[Max(0,j-1)];
                var normal=Vector3.Cross(Vector3.forward,tangent).normalized;
                inner.Add(path[j]-normal*radius*.85f);
                outer.Add(path[j]+normal*radius*.85f);
                if(j%2==0) Beam(inner[j],outer[j],radius*.26f,finish);
            }
            Tube(inner,radius*.79f,finish,8);
            Tube(outer,radius*.52f,finish,8);
        }

        public void Support(Vector3 top,float halfBase,Finish finish)
        {
            foreach(float sign in new[]{-1f,1f})
                Beam(new Vector3(top.x+sign*halfBase,0,top.z+sign*3f),top,.68f,finish);
        }

        public void Save(Transform root,Material[] materials)
        {
            const string path=Dir+"PortAventura.asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!mesh) {
                mesh=new Mesh {name="PortAventura"};
                AssetDatabase.CreateAsset(mesh,path);
            }
            mesh.Clear();
            mesh.SetVertices(v);
            mesh.subMeshCount=indices.Length;
            for(int i=0;i<indices.Length;i++) mesh.SetTriangles(indices[i],i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            var go=new GameObject("PortAventura • NE");
            go.transform.SetParent(root,false);
            go.transform.position=new Vector3(240,1.14f,300);
            go.transform.rotation=Quaternion.Euler(0,32,0);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials=materials;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
        }
    }

    static void Curve(List<Vector3> path,Vector3 b,Vector3 c,Vector3 d,int segments)
    {
        var a=path[path.Count-1];
        for(int i=1;i<=segments;i++)
        {
            float t=(float)i/segments,u=1-t;
            path.Add(u*u*u*a+3*u*u*t*b+3*u*t*t*c+t*t*t*d);
        }
    }

    static void Force(Steelwork s)
    {
        Vector3 P(float x,float y,float z=0) => new Vector3(x-86,y,z-15);
        var track=new List<Vector3>{P(-57,4)};
        Curve(track,P(-18,4),P(-13,26),P(-13,52),18);
        Curve(track,P(-13,87),P(-13,112),P(0,112),23);
        Curve(track,P(13,112),P(13,87),P(13,52),23);
        Curve(track,P(13,26),P(18,4),P(57,4),18);
        s.Track(track,Finish.Red,1.42f);
        foreach(float sign in new[]{-1f,1f})
        {
            foreach(float z in new[]{-3f,3f}) s.Beam(P(16*sign,0,z),P(8*sign,99,z*.55f),1.02f,Finish.Steel);
            s.Beam(P(8*sign,99),P(0,111),.87f,Finish.Steel);
            s.Beam(P(8*sign,99,-1.65f),P(8*sign,99,1.65f),1f,Finish.Steel);
            for(int j=0;j<=7;j++)
            {
                float y=11+12*j,x=16-8*y/99;
                s.Beam(P(sign*x,y,-3),P(sign*x,y,3),.52f,Finish.Steel);
                if(j>=3) s.Beam(P(sign*x,y),P(sign*13,y),.6f,Finish.Steel);
            }
        }
        for(int j=0;j<8;j++)
        {
            float y=3+j*12,x=16-8*y/99;
            s.Beam(P(-x,y),P(x,y),.71f,Finish.Steel);
            float sign=j%2==0?1:-1;
            s.Beam(P(sign*x,y),P(-sign*(x-1),y+12),.53f,Finish.Steel);
        }
        s.Beam(P(-8,99),P(8,99),.9f,Finish.Steel);
    }

    static void Shambhala(Steelwork s)
    {
        Vector3 P(float x,float y) => new Vector3(x,y,26);
        var track=new List<Vector3>{P(-133,5)};
        Curve(track,P(-115,5),P(-36,91),P(-13,91),34);
        Curve(track,P(10,91),P(6,7),P(31,7),30);
        Curve(track,P(52,7),P(57,63),P(76,63),20);
        Curve(track,P(96,63),P(96,9),P(118,9),20);
        Curve(track,P(135,9),P(135,40),P(151,40),14);
        Curve(track,P(167,40),P(167,5),P(185,5),14);
        s.Track(track,Finish.White,1.33f);
        for(int j=3;j<track.Count;j+=5)
        {
            Vector3 p=track[j];
            if(p.y<23) s.Beam(new Vector3(p.x,0,p.z),p,.65f,Finish.Steel);
            else s.Support(p,Min(7,p.y*.1f),Finish.Steel);
        }
    }

    static void Dragon(Steelwork s)
    {
        var track=new List<Vector3>{new Vector3(-23,6,-5)};
        Curve(track,new Vector3(-12,6,-5),new Vector3(5,59,-5),new Vector3(20,59,-5),20);
        Curve(track,new Vector3(40,59,-5),new Vector3(36,16,-5),new Vector3(56,16,-5),18);
        for(int i=4;i<38;i+=5) s.Support(track[i],4,Finish.Blue);
        void Loop(float center,float radius,float z)
        {
            for(int j=1;j<=44;j++)
            {
                float t=j/44f,a=t*PI*2;
                float width=radius*(.86f+.14f*Cos(a));
                var p=new Vector3(center+Sin(a)*width+10*t,16+radius*(1-Cos(a)),z+7*t);
                track.Add(p);
                if(j==12 || j==32) s.Support(p,radius*.4f,Finish.Blue);
            }
        }
        Loop(56,22,-5);
        Curve(track,new Vector3(78,16,2),new Vector3(89,16,2),new Vector3(101,16,2),10);
        Loop(101,17,2);
        Curve(track,new Vector3(131,16,9),new Vector3(138,6,9),new Vector3(153,6,9),12);
        s.Track(track,Finish.Red,1.17f);
    }

    public static void Apply(Transform root)
    {
        var previous=GameObject.Find("PortAventura_Skyline_Silhouettes");
        if(previous) previous.SetActive(false);
        var s=new Steelwork();
        Force(s);
        Shambhala(s);
        Dragon(s);
        Material Mat(string id) => AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/SalouSurroundings/M_"+id+".mat");
        s.Save(root,new[]{Mat("Skyline_RedForce"),Mat("Skyline_ShambhalaWhite"),Mat("Skyline_DragonKhanBlue"),Mat("Surr_BrushedMetal")});
    }
}

