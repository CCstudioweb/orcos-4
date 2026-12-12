using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;

// Surface detailing of SalouAccess parking. All dimensions below are local to
// Kenney's body meshes, transformed into the scene after the vehicles are parked.
public static class SalouParkingDetail
{
    const string Dir = "Assets/SalouDetail/";
    const int Rubber=0, Plate=1, Blue=2, Chrome=3, Mirror=4, Amber=5;
    sealed class Batch
    {
        readonly List<Vector3> vertices = new();
        readonly List<int>[] faces = {new(),new(),new(),new(),new(),new()};
        public Matrix4x4 ToRoot;
        public void Quad(int material, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int k=vertices.Count;
            foreach(var v in new[]{a,b,c,d}) vertices.Add(ToRoot.MultiplyPoint3x4(v));
            faces[material].AddRange(new[]{k,k+1,k+2,k,k+2,k+3});
        }
        public void Panel(int material, Vector3 center, Vector3 right, Vector3 up)
        {
            Quad(material,center-right-up,center-right+up,center+right+up,center+right-up);
        }
        public void Finish(Transform root,string name,Material[] materials)
        {
            if(vertices.Count==0)return;
            string path=Dir+name+".asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!mesh){mesh=new Mesh{name=name};AssetDatabase.CreateAsset(mesh,path);}
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.subMeshCount=faces.Length;
            for(int i=0;i<faces.Length;i++)mesh.SetTriangles(faces[i],i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            var obj=new GameObject(name);
            obj.transform.SetParent(root,false);
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            obj.AddComponent<MeshRenderer>().sharedMaterials=materials;
        }
    }

    // Geometric strokes instead of scene labels: opaque, depth-tested, no
    // dependency on a font atlas. Registrations are fictional, one per car.
    static void Registration(Batch batch,Vector3 center,int side,int code)
    {
        Vector3 u=Vector3.left*side, v=Vector3.up, n=Vector3.forward*side;
        batch.Panel(Rubber,center+n*.002f,u*.174f,v*.045f);
        batch.Panel(Plate,center+n*.004f,u*.168f,v*.039f);
        batch.Panel(Blue,center-u*.151f+n*.006f,u*.017f,v*.039f);
        // segment order: top, upper right, lower right, base, lower left, upper left, middle
        int[] digits={63,6,91,79,102,109,125,7,127,111};
        int[] glyphs={digits[code/1000],digits[code/100%10],digits[code/10%10],digits[code%10],57,118,124};
        for(int i=0;i<glyphs.Length;i++)
        {
            var p=center+u*(-.108f+.038f*i+(i>3?.018f:0))+n*.006f;
            void Bar(int bit,float x,float y,bool vertical)
            {
                if((glyphs[i]&(1<<bit))==0)return;
                batch.Panel(Rubber,p+x*u+y*v,u*(vertical?.0035f:.011f),v*(vertical?.0105f:.0035f));
            }
            Bar(0,0,.022f,false);Bar(1,.011f,.011f,true);Bar(2,.011f,-.011f,true);
            Bar(3,0,-.022f,false);Bar(4,-.011f,-.011f,true);Bar(5,-.011f,.011f,true);Bar(6,0,0,false);
        }
    }

    static void Glazing(Batch batch, Mesh body, Vector3[] vertices)
    {
        // Remove shared triangle edges before tracing the perimeter of each pane.
        var edges=new Dictionary<(int,int),Vector3>();
        var triangles=body.GetTriangles(1);
        for(int i=0;i<triangles.Length;i+=3)
        {
            int a=triangles[i],b=triangles[i+1],c=triangles[i+2];
            var normal=Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]).normalized;
            for(int j=0;j<3;j++)
            {
                int p=triangles[i+j], q=triangles[i+(j+1)%3];
                if(!edges.Remove((q,p)))edges[(p,q)]=normal;
            }
        }
        foreach(var edge in edges)
        {
            var n=edge.Value;
            var a=vertices[edge.Key.Item1]+n*.004f;
            var b=vertices[edge.Key.Item2]+n*.004f;
            var width=Vector3.Cross(n,b-a).normalized;
            if(width.sqrMagnitude<.5f)continue;
            batch.Quad(Rubber,a-width*.013f,b-width*.013f,b+width*.013f,a+width*.013f);
            if(Abs(a.y-b.y)>.001f || (a-b).sqrMagnitude<.09f)continue;
            var strip=n*.002f;
            batch.Quad(Chrome,a+strip,b+strip,b+strip+width*.005f,a+strip+width*.005f);
            if(n.z>.45f && a.y<.8f)
            {
                var up=Vector3.Cross(n,Vector3.right).normalized;
                for(int s=-1;s<=1;s+=2)
                {
                    var p=(a+b)*.5f+up*.041f+Vector3.right*(s*.19f)+n*.003f;
                    batch.Panel(Rubber,p,Vector3.right*.14f+up*.012f,up*.007f);
                }
            }
        }
    }

    static void Car(Batch batch,Mesh body,int code)
    {
        var v=body.vertices;
        var uv=body.uv;
        Glazing(batch,body,v);
        foreach(int sign in new[]{-1,1})
        {
            // The blank factory plate is an octagon in the light trim colour.
            float z=-10;
            for(int i=0;i<v.Length;i++)
                if(Abs(Abs(v[i].x)-.175f)<.001f && v[i].y<.3f)z=Max(z,sign*v[i].z);
            float low=10,high=-10;
            for(int i=0;i<v.Length;i++)
                if(Abs(sign*v[i].z-z)<.001f && Abs(v[i].x)<.18f && v[i].y<.3f)
                {low=Min(low,v[i].y);high=Max(high,v[i].y);}
            if(z>1 && low<high)Registration(batch,new Vector3(0,(low+high)*.5f,z*sign),sign,code);
        }

        // Match the mirror glass to the actual backs of the existing housings.
        string model=body.name;
        bool sport=model.Contains("sports"),van=model.EndsWith("van"),suv=model.EndsWith("suv");
        bool delivery=model.EndsWith("delivery"),flat=model.EndsWith("delivery-flat");
        float mz=van||suv?.4229f:flat?1.125f:delivery?.7979f:model.Contains("hatchback")?.4979f:.3479f;
        float my=delivery?.65f:.6f;
        for(int sign=-1;sign<=1;sign+=2)
        {
            var mirror=new Vector3((sport?.607f:.671f)*sign,my,mz-.003f);
            float hw=sport?.038f:.067f,hh=van||suv?.079f:.039f;
            batch.Panel(Rubber,mirror,Vector3.right*hw,Vector3.up*hh);
            batch.Panel(Mirror,mirror-Vector3.forward*.002f,Vector3.right*(hw-.008f),Vector3.up*(hh-.008f));
        }

        // The atlas's headlamp cell identifies the front plane of every bumper.
        float nose=-10;
        for(int i=0;i<v.Length;i++)
            if(FloorToInt(uv[i].x*8)+8*FloorToInt(uv[i].y*4)==1)nose=Max(nose,v[i].z);
        if(nose<1)return;
        float y=van?.335f:suv?.445f:delivery||flat?.355f:model.Contains("hatchback")?.363f:.413f;
        float half=van?.17f:.24f;
        var center=new Vector3(0,y,nose+.005f);
        batch.Panel(Rubber,center,Vector3.left*half,Vector3.up*.067f);
        for(int i=-1;i<=1;i++)
            batch.Panel(Chrome,center+Vector3.forward*.003f+Vector3.up*(.037f*i),Vector3.left*(half-.009f),Vector3.up*.004f);
        if(!suv&&!van)
            for(int s=-1;s<=1;s+=2)
                batch.Panel(Amber,new Vector3(s*.485f,delivery||flat?.481f:model.Contains("hatchback")?.381f:.472f,nose+.004f),
                    Vector3.left*.034f,Vector3.up*.012f);
    }

    static Mesh BevelStop()
    {
        // Replace the box with the same footprint and two chamfered shoulders.
        var section=new[]{new Vector2(-.5f,-.5f),new Vector2(-.5f,.14f),
            new Vector2(-.31f,.5f),new Vector2(.31f,.5f),new Vector2(.5f,.14f),new Vector2(.5f,-.5f)};
        var points=new List<Vector3>();
        var uvs=new List<Vector2>();
        var triangles=new List<int>();
        Vector3 Point(int i,float x)=>new Vector3(x,section[i].y,section[i].x);
        for(int i=0;i<6;i++)
        {
            int j=(i+1)%6,k=points.Count;
            points.AddRange(new[]{Point(i,-.5f),Point(j,-.5f),Point(j,.5f),Point(i,.5f)});
            uvs.AddRange(new[]{Vector2.zero,Vector2.up*.125f,new Vector2(1,.125f),Vector2.right});
            triangles.AddRange(new[]{k,k+1,k+2,k,k+2,k+3});
        }
        foreach(int s in new[]{-1,1})
        {
            int k=points.Count;
            for(int i=0;i<6;i++){points.Add(Point(i,s*.5f));uvs.Add(section[i]*.125f);}
            for(int i=1;i<5;i++)
                triangles.AddRange(s>0?new[]{k,k+i,k+i+1}:new[]{k,k+i+1,k+i});
        }
        const string path=Dir+"ParkingKerb.asset";
        var m=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(!m){m=new Mesh{name="ParkingKerb"};AssetDatabase.CreateAsset(m,path);}
        m.Clear();m.SetVertices(points);m.SetUVs(0,uvs);m.SetTriangles(triangles,0);
        m.RecalculateNormals();m.RecalculateTangents();EditorUtility.SetDirty(m);
        return m;
    }

    static void Paving(Transform root)
    {
        Mesh stop=BevelStop();
        foreach(Transform t in root)
        {
            if(t.name=="Wheel stop")
            {
                t.GetComponent<MeshFilter>().sharedMesh=stop;
                continue;
            }
            if(t.name!="Asphalt apron")continue;
            // Each apron used a square texture stretched over a 5 x 26-32 m box.
            // Retain the source PBR maps, with equal texel density in both axes.
            var renderer=t.GetComponent<MeshRenderer>();
            var path=Dir+(t.position.z>0?"ParkingJaume":"ParkingClub")+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m){m=new Material(renderer.sharedMaterial);AssetDatabase.CreateAsset(m,path);}
            else if(m!=renderer.sharedMaterial)m.CopyPropertiesFromMaterial(renderer.sharedMaterial);
            Vector2 tile=new Vector2(t.localScale.x,t.localScale.z)/5.5f;
            foreach(string prop in new[]{"_BaseMap","_MainTex","_BumpMap","_OcclusionMap"})
                if(m.HasProperty(prop))m.SetTextureScale(prop,tile);
            EditorUtility.SetDirty(m);
            renderer.sharedMaterial=m;
        }
    }

    public static void Apply(Transform root)
    {
        Paving(root);
        var mats=new[]{
            SalouFinish.Surface("AutoSeal",new Color(.052f,.059f,.063f),.29f),
            SalouFinish.Surface("AutoPlate",new Color(.96f,.96f,.91f),.44f),
            SalouFinish.Surface("AutoBand",new Color(.035f,.19f,.56f),.34f),
            SalouFinish.Surface("AutoAlloy",new Color(.65f,.68f,.70f),.56f,.48f),
            SalouFinish.Surface("AutoMirror",new Color(.57f,.73f,.81f),.89f,.56f),
            SalouFinish.Surface("AutoAmber",new Color(.98f,.39f,.045f),.51f)};
        var batches=new[]{new Batch(),new Batch(),new Batch()};
        foreach(var f in Object.FindObjectsByType<MeshFilter>())
        {
            if(f.name!="body" || !f.transform.parent || !f.sharedMesh || f.sharedMesh.subMeshCount!=3)continue;
            string id=f.transform.parent.name;
            if(!id.StartsWith("JaumeI_Visitant_") && !id.StartsWith("Parked_Car_") &&
               !id.StartsWith("Harbor_Van_") && id!="Harbor_Flatbed_Van" &&
               !id.StartsWith("EastQuay_Van_") && !id.StartsWith("EastQuay_SUV_") && !id.StartsWith("EastQuay_Sedan_"))continue;
            var batch=batches[f.transform.position.z>0?0:f.transform.position.z> -70?1:2];
            batch.ToRoot=root.worldToLocalMatrix*f.transform.localToWorldMatrix;
            int code=37;
            foreach(char c in id)code=(code*31+c)%9000;
            Car(batch,f.sharedMesh,1000+code);
        }
        batches[0].Finish(root,"AutosJaume",mats);
        batches[1].Finish(root,"AutosClub",mats);
        batches[2].Finish(root,"AutosQuay",mats);
    }
}
