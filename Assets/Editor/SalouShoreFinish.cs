using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;

// Final pass over the existing surroundings. All positions are in port-local metres.
// Shore anchors from Assets/Resources/SalouPortMapData.json (landPolygon).
public static class SalouShoreFinish
{
    const string Dir = "Assets/SalouDetail/";
    static Material Port(string id) =>
        AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/SalouPort/M_" + id + ".mat");

    // One saved asset per repeated shape. Do not write over the original generator's meshes.
    sealed class Geometry
    {
        readonly List<Vector3> vertices = new();
        readonly List<Vector2> uv = new();
        readonly List<int>[] faces = { new(), new() };

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int slot = 0, float tile = 1f)
        {
            int k = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            Vector3 right = (b-a).normalized;
            Vector3 forward = Vector3.Cross(Vector3.Cross(right,d-a).normalized,right);
            Vector2 Tex(Vector3 p) => new Vector2(Vector3.Dot(p,right),Vector3.Dot(p,forward))/tile;
            if(tile>1f) {
                foreach(var p in new[]{a,b,c,d}) uv.Add(new Vector2(p.x,p.z)/tile);
            } else {
                uv.Add(Tex(a)); uv.Add(Tex(b)); uv.Add(Tex(c)); uv.Add(Tex(d));
            }
            faces[slot].AddRange(new[]{k,k+1,k+2,k,k+2,k+3});
        }

        public Mesh Save(string id)
        {
            string path = Dir + id + ".asset";
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!m) {
                m = new Mesh { name = id };
                AssetDatabase.CreateAsset(m,path);
            }
            m.Clear();
            m.SetVertices(vertices);
            m.SetUVs(0,uv);
            m.subMeshCount = faces[1].Count > 0 ? 2 : 1;
            for (int i=0; i<m.subMeshCount; i++) m.SetTriangles(faces[i],i);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            EditorUtility.SetDirty(m);
            return m;
        }
    }

    static void Disable(Transform t)
    {
        if (!t) return;
        if (t.TryGetComponent<Renderer>(out var r)) r.enabled = false;
        if (t.TryGetComponent<Collider>(out var c)) c.enabled = false;
    }

    static void Put(Transform root,string name,Mesh mesh,params Material[] materials)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root,false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = materials;
    }

    static float Edge(bool east,float x) => east ? -38f - (x-106f)*.105f : 25f;

    // The port landmass has a vertical face at y=1.4. Cover it with the first
    // metre of the foreshore, then descend continuously into the sea.
    static void Beach(Transform root,bool east)
    {
        string id = east ? "Llevant" : "Ponent";
        string prefix = "Platja_" + id + "_";
        var sand = GameObject.Find(prefix+"Sculpted_GoldenSand");
        if (!sand) return;
        var wet = GameObject.Find(prefix+"WetShoreSand");
        var foam = GameObject.Find(prefix+"SeaFoam_Primary");
        var legacy = GameObject.Find("Platja_de_"+id+"_Sand");
        if (legacy) Disable(legacy.transform);
        var coast = east
            ? new [] { new Vector2(106,-184.44f), new Vector2(121.9f,-178.08f),
                new Vector2(163.59f,-174.72f), new Vector2(205.39f,-171.94f),
                new Vector2(249.14f,-173.3f), new Vector2(289.56f,-174.13f),
                new Vector2(347.7f,-173.3f), new Vector2(450,-176.5f) }
            : new [] { new Vector2(-385,-14.5f), new Vector2(-376.42f,-14.07f),
                new Vector2(-324.9f,-12.88f), new Vector2(-230.83f,-15.01f),
                new Vector2(-114.94f,-49.4f), new Vector2(-77.34f,-77.82f),
                new Vector2(-69.09f,-89), new Vector2(-52,-56) };

        var beach = new Geometry();
        var surf = new Geometry();
        Vector3 Point(Vector2 p,int row)
        {
            float x=p.x, z=p.y;
            float wave=.35f*Sin(.41f*x)+.13f*Sin(.89f*x);
            float slope = east ? 1f : Clamp01((-x-70f)/7.34f);
            float height = east ? 1.60f : 1.58f;
            if (row==0) return new Vector3(x,height,Edge(east,x));
            if (row==1) return new Vector3(x,1.505f,z);
            if (row==2) return new Vector3(x,Lerp(1.48f,.65f,slope),z-4f-wave);
            if (row==3) return new Vector3(x,Lerp(1.455f,0f,slope),z-8.5f-wave);
            return new Vector3(x,Lerp(1.43f,-.45f,slope),z-11f-wave);
        }
        for (int s=1;s<coast.Length;s++)
        {
            int n=CeilToInt((coast[s].x-coast[s-1].x)/1.15f);
            for (int i=0;i<n;i++)
            {
                var a=Vector2.Lerp(coast[s-1],coast[s],(float)i/n);
                var b=Vector2.Lerp(coast[s-1],coast[s],(float)(i+1)/n);
                for (int j=0;j<4;j++)
                    beach.Quad(Point(a,j),Point(b,j),Point(b,j+1),Point(a,j+1),
                        j>=2 && (east || b.x<=-77.34f) ? 1 : 0, 7f);
                if (!east && b.x > -77.34f) continue;
                // Scalloped edges and gaps instead of two continuous white strips.
                Vector3 Lip(Vector2 p,float t)
                {
                    float w=.32f+.22f*Sin(.47f*p.x)+.13f*Sin(1.87f*p.x);
                    return Point(p,3)+new Vector3(0,.045f,-.06f-t*w);
                }
                if (Sin(a.x*.64f)+Sin(a.x*.33f)>-1.2f)
                    surf.Quad(Lip(a,0),Lip(b,0),Lip(b,1),Lip(a,1));
            }
        }
        var mesh = beach.Save("Shore"+id);
        sand.GetComponent<MeshFilter>().sharedMesh = mesh;
        sand.GetComponent<MeshCollider>().sharedMesh = mesh;
        sand.GetComponent<Renderer>().sharedMaterials = new[]{Port("SalouSand"),wet.GetComponent<Renderer>().sharedMaterial};
        Put(root,id+" surf",surf.Save("Surf"+id),foam.GetComponent<Renderer>().sharedMaterial);
        Disable(wet.transform);
        Disable(foam.transform);
        Disable(GameObject.Find(prefix+"SeaFoam_Secondary").transform);
    }

    static Mesh Boulder(int variant)
    {
        var g = new Geometry();
        Vector3 Ring(int j,int k)
        {
            float a = PI*(k%8)*.25f + j*.09f;
            float r = (j==1 ? .52f : j==2 ? .46f : .31f) * (1f+.14f*Sin(5*a+variant*17+j));
            float y = j==0 ? -.57f : j==1 ? -.22f : j==2 ? .21f : .44f;
            return new Vector3(r*Cos(a),y+.052f*Sin(a*3+variant+j),r*Sin(a));
        }
        for(int i=0;i<8;i++)
        {
            for(int j=0;j<3;j++)
                g.Quad(Ring(j,i),Ring(j+1,i),Ring(j+1,i+1),Ring(j,i+1));
            if(i%2==0) g.Quad(new Vector3(0,.50f,0),Ring(3,i+2),Ring(3,i+1),Ring(3,i));
        }
        return g.Save("ShoreRock"+variant);
    }

    static Mesh Parasol()
    {
        var g = new Geometry();
        for(int i=0;i<12;i++)
        {
            Vector3 Rim(float u,float r,float y)
            {
                float a = (i+u)*PI/6;
                return new Vector3(r*Cos(a),y,r*Sin(a));
            }
            for(int j=0;j<2;j++)
            {
                float a=j*.5f,b=a+.5f;
                Vector3 EdgePoint(float t) => Rim(t,1.56f-.055f*Sin(t*PI),2.18f+.06f*Sin(t*PI));
                Vector3 Fringe(float t) => Rim(t,1.55f-.055f*Sin(t*PI),2.05f-.045f*Sin(t*PI));
                void Cloth(Vector3 p,Vector3 q,Vector3 r,Vector3 s)
                {
                    g.Quad(p,q,r,s,i%2);
                    g.Quad(s,r,q,p,i%2);
                }
                Cloth(Rim(a,.014f,2.77f),Rim(b,.014f,2.77f),Rim(b,.82f,2.57f),Rim(a,.82f,2.57f));
                Cloth(Rim(a,.82f,2.57f),Rim(b,.82f,2.57f),EdgePoint(b),EdgePoint(a));
                Cloth(EdgePoint(a),EdgePoint(b),Fringe(b),Fringe(a));
            }
        }
        return g.Save("StripedParasol");
    }

    // Fit each approach to the actual deck centre instead of rounding its opening
    // to the nearest 9-10 m section of wall. Keep the two original side curbs.
    static void Walks(Transform root,bool east)
    {
        string id=east ? "Llevant" : "Ponent";
        string prefix=east ? "JaumeI" : "Miramar";
        var wall=GameObject.Find(prefix+"_Seawall_Balustrade").transform;
        var decks=GameObject.Find(id+"_Wooden_Boardwalks").transform;
        var seams=new Geometry();
        foreach(Transform walk in decks)
        {
            var deck=walk.Find("Timber_Deck");
            float x=deck.position.x, z=Edge(east,x);
            float top=east ? 1.62f : 1.60f;
            foreach(Transform part in wall)
            {
                if(part.name.Contains("_Stairs_")) {
                    if(Abs(part.position.x-x)<6f) {
                        part.position=new Vector3(x,top-.084f,z-.55f);
                        part.localScale=new Vector3(3.55f,.216f,1.58f);
                        part.rotation=Quaternion.Euler(0,east ? 6f : 0f,0);
                    }
                    continue;
                }
                if(part.name.Contains("_Pillar_")) {
                    if(Abs(part.position.x-x)<2.05f) Disable(part);
                    continue;
                }
                var scale=part.localScale;
                float left=part.position.x-scale.z*part.forward.x*.5f;
                float right=part.position.x+scale.z*part.forward.x*.5f;
                if(left<x && right>x-1.85f) right=x-1.85f;
                else if(right>x && left<x+1.85f) left=x+1.85f;
                else continue;
                if(right-left<.02f) { Disable(part); continue; }
                float mid=(left+right)*.5f;
                part.position=new Vector3(mid,part.position.y,Edge(east,mid));
                part.localScale=new Vector3(scale.x,scale.y,(right-left)/part.forward.x);
            }
            deck.GetComponent<Renderer>().sharedMaterial=Port("PontoonWood");
            float len=deck.localScale.z;
            for(float q=-len*.5f+.22f;q<len*.5f;q+=.24f)
            {
                Vector3 P(float s,float v) => deck.position+deck.rotation*new Vector3(s,.063f,v);
                seams.Quad(P(-1.1f,q),P(-1.1f,q+.014f),P(1.1f,q+.014f),P(1.1f,q));
            }
        }
        Put(root,id+" boardwalk joints",seams.Save("DeckJoints"+id),
            AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/SalouSurroundings/M_Surr_DarkTimber.mat"));
    }

    public static void Apply(Transform root)
    {
        var zone=GameObject.Find("09_Salou_Surroundings_Beaches_And_Promenades");
        if(!zone) return;
        foreach(bool east in new[]{true,false}) {
            Beach(root,east);
            Walks(root,east);
        }
        var rock=new[]{Boulder(0),Boulder(1),Boulder(2)};
        var stone=Port("CoastalBoulder");
        var parasol=Parasol();
        int i=0;
        foreach(var t in zone.GetComponentsInChildren<Transform>())
        {
            if(t.name.StartsWith("CoastalRock_") || t.name.StartsWith("PonentRock_")) {
                t.GetComponent<MeshFilter>().sharedMesh=rock[i++%rock.Length];
                t.GetComponent<Renderer>().sharedMaterial=stone;
            }
            if(t.name!="Canopy_Main" || !t.parent.name.StartsWith("Set_")) continue;
            var pole=t.parent.Find("Pole");
            // Keep the tilt of the shaft and make the fabric share its axis.
            pole.localPosition=pole.localRotation*Vector3.up*1.39f;
            pole.localScale=new Vector3(.064f,1.39f,.064f);
            t.localPosition=Vector3.zero;
            t.localScale=Vector3.one;
            t.GetComponent<MeshFilter>().sharedMesh=parasol;
            t.GetComponent<Collider>().enabled=false;
            var r=t.GetComponent<Renderer>();
            r.sharedMaterials=new[]{r.sharedMaterial,pole.GetComponent<Renderer>().sharedMaterial};
            Disable(t.parent.Find("Canopy_Stripe"));
            Disable(t.parent.Find("Canopy_Peak"));
        }
    }
}

