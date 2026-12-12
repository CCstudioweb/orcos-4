using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using static UnityEngine.Mathf;

// Rebuildable finishing pass. The original fitted portraits and Quaternius
// meshes remain the source of truth; repeated runs do not accumulate edits.
public static class SalouCharacterFinish
{
    const string Source = "Assets/SalouPortraits/";
    const string Folder = "Assets/SalouDetail/Portraits/";
    const string Styles = "Tools/Portraits/Styles/";

    static Mesh Store(string name, Mesh fresh)
    {
        fresh.name = name;
        string path = Folder + name + ".asset";
        var prior = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (!prior) { AssetDatabase.CreateAsset(fresh,path); return fresh; }
        // Copy vertex streams explicitly. CopySerialized can leave a stale
        // vertex buffer if the new groom changes the topology of a native mesh.
        prior.Clear(false);
        prior.indexFormat=fresh.indexFormat;
        prior.vertices=fresh.vertices;
        prior.normals=fresh.normals;
        if(fresh.tangents.Length>0)prior.tangents=fresh.tangents;
        prior.uv=fresh.uv;
        if(fresh.uv2.Length>0)prior.uv2=fresh.uv2;
        var rest=new List<Vector3>();
        fresh.GetUVs(2,rest);
        if(rest.Count>0)prior.SetUVs(2,rest);
        if(fresh.colors32.Length>0)prior.colors32=fresh.colors32;
        prior.bindposes=fresh.bindposes;
        prior.boneWeights=fresh.boneWeights;
        prior.subMeshCount=fresh.subMeshCount;
        for(int i=0;i<fresh.subMeshCount;i++)prior.SetTriangles(fresh.GetTriangles(i),i);
        prior.bounds=fresh.bounds;
        if (prior.vertexCount!=fresh.vertexCount || prior.triangles.Max()>=prior.vertexCount)
            throw new InvalidDataException("Invalid mesh "+name);
        EditorUtility.SetDirty(prior);
        Object.DestroyImmediate(fresh);
        return prior;
    }

    static Material FaceMaterial(string id, Color skin, Vector4 correction)
    {
        var path = Folder+id+"_Portrait.mat";
        var shader=Shader.Find("Orcos4/Harbour portraits");
        if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("Portrait shader unavailable");
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m=new Material(shader); AssetDatabase.CreateAsset(m,path); }
        m.shader=shader;
        m.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Source+id+"_Albedo.asset"));
        m.SetColor("_Skin",skin);
        m.SetVector("_Gain",correction);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Weave(string id, Material old)
    {
        var path = Folder+id+"_OutfitBody.mat";
        var shader=Shader.Find("Orcos4/Harbour weave");
        if(!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("Fabric shader unavailable");
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!m) { m=new Material(shader); AssetDatabase.CreateAsset(m,path); }
        var original=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Characters/"+id+"/"+id+"_OutfitBody.mat");
        if(!original)original=old;
        m.shader=shader;
        m.SetTexture("_BaseMap",original.mainTexture);
        m.SetFloat("_Role", id=="JavierCallejo"?0:id=="DavidFlores"?1:id=="NachoDelPaso"?2:id=="MihailYavorov"?3:4);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Alloy(string id, Material old)
    {
        string suffix=old.name.EndsWith("_ArcaneSteel") ? "ArcaneSteel" : old.name.EndsWith("_Bronze") ? "Bronze" : "Steel";
        string path=Folder+id+"_"+suffix+".mat";
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader=Shader.Find("Orcos4/Harbour weave");
        if(!m) { m=new Material(shader); AssetDatabase.CreateAsset(m,path); }
        m.shader=shader;
        m.EnableKeyword("_PLATE");
        m.SetFloat("_Plate",1);
        Color tint=suffix=="Bronze"?new Color(.74f,.51f,.31f):
                   suffix=="ArcaneSteel"?new Color(.32f,.78f,.86f):
                   id=="Vadillo"?new Color(.54f,.61f,.69f):
                   id=="DavidFlores"?new Color(.67f,.75f,.76f):new Color(.74f,.79f,.84f);
        m.SetColor("_MetalTint",tint);
        m.SetColor("_Piping",suffix=="ArcaneSteel"?new Color(.68f,.95f,1):new Color(.93f,.74f,.42f));
        EditorUtility.SetDirty(m);
        return m;
    }

    static float Smooth(float a,float b,float value) => SmoothStep(0,1,InverseLerp(a,b,value));

    sealed class Geometry
    {
        public readonly List<Vector3> position=new();
        public readonly List<Vector3> normal=new();
        public readonly List<Vector2> uv=new();
        public readonly List<Vector2> regions=new();
        public readonly List<Color32> color=new();
        public readonly List<BoneWeight> weights=new();
        public readonly List<int> triangles=new();
        public float scale, eye;
        public int head,neck;
        public Vector3 Absolute(Vector3 p) => new Vector3(0,0,eye)+p*scale;

        public int Point(Vector3 p,Vector3 n,Vector2 tex,Color32 paint,int region,float blend=1,float neckMix=0)
        {
            position.Add(p);
            normal.Add(n);
            uv.Add(tex);
            regions.Add(new Vector2(region,blend));
            color.Add(paint);
            weights.Add(neckMix<.5f
                ? new BoneWeight { boneIndex0=head, weight0=1-neckMix, boneIndex1=neck,weight1=neckMix }
                : new BoneWeight { boneIndex0=neck, weight0=neckMix, boneIndex1=head,weight1=1-neckMix });
            return position.Count-1;
        }

        public void Portrait(Mesh original,string id)
        {
            var v=original.vertices;
            var ns=original.normals;
            var coords=original.uv;
            var tri=original.GetTriangles(0);
            int count=tri.Max()+1;
            var center=new Vector3(0,0,eye);
            bool mirror=id=="NachoDelPaso" || id=="Vadillo";
            for(int i=0;i<count;i++)
            {
                var p=(v[i]-center)/scale;
                var tex=coords[i];
                if(mirror && p.x<-.0002f)
                {
                    // The rear cheek is occluded in the three-quarter source
                    // photo. Use the corresponding visible side on the fitted face.
                    Vector3 target=v[i]; target.x=-target.x;
                    float best=float.MaxValue;
                    for(int j=0;j<count;j++)
                    {
                        if(v[j].x<0)continue;
                        float q=(v[j]-target).sqrMagnitude;
                        if(q>=best)continue;
                        best=q; tex=coords[j];
                        if(best<1e-10f)break;
                    }
                }
                float cheek=Smooth(-.061f,-.014f,p.y);
                cheek=Max(cheek,Smooth(.058f,.078f,Abs(p.x))*.89f);
                cheek=Max(cheek,Smooth(.112f,.122f,p.z));
                // Remove the edge of the photograph on both temples.
                float border=Min(Min(tex.x,1-tex.x),Min(tex.y,1-tex.y));
                cheek=Max(cheek,1-Smooth(.002f,.044f,border));
                // Tuck the top of the original skull under the new hairline.
                float underHair=Smooth(.035f,.09f,-p.z)*Smooth(-.050f,.013f,p.y);
                p.x*=1f-.054f*underHair;
                p.y*=1f-.070f*underHair;
                p.z*=1f-.090f*underHair;
                Point(Absolute(p),ns[i],tex,Color.white,0,cheek);
            }
            triangles.AddRange(tri);
        }

        public void Groom(string id)
        {
            using var reader=new BinaryReader(File.OpenRead(Styles+id+".groom"));
            int verts=reader.ReadInt32(), faces=reader.ReadInt32(), start=position.Count;
            Vector3 Vec()=>new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            for(int i=0;i<verts;i++)
            {
                var v=Vec(); var n=Vec();
                var st=new Vector2(reader.ReadSingle(),reader.ReadSingle());
                var rgb=new Color32(reader.ReadByte(),reader.ReadByte(),reader.ReadByte(),255);
                var kind=reader.ReadByte();
                // Only the tips of the long locks follow the collar.
                float mix=id=="Vadillo" && kind==1 ? Smooth(.065f,.172f,v.z)*.62f : 0f;
                Point(Absolute(v),n,st,rgb,kind,kind==2 ? st.x : 1,mix);
            }
            for(int i=0;i<faces*3;i++)triangles.Add(start+reader.ReadUInt16());
            if(reader.BaseStream.Position!=reader.BaseStream.Length)
                throw new InvalidDataException(id);
        }

        public void Collar()
        {
            // The old neck was a clipped, open strip. Smooth rings follow
            // the head and neck bones separately when the player turns.
            const int around=32;
            int k=position.Count;
            float[] z={.043f,.073f,.094f,.117f,.15f,.174f,.20f};
            float[] width={.057f,.058f,.055f,.050f,.046f,.041f,.020f};
            // Cross-sections fit the inside of both fitted Quaternius collars.
            float[] fore={-.040f,-.044f,-.035f,-.022f,-.005f,.006f,.020f};
            float[] aft={.082f,.084f,.080f,.080f,.084f,.078f,.066f};
            for(int j=0;j<z.Length;j++)
            for(int i=0;i<around;i++)
            {
                float a=i*2*PI/around;
                float depth=Lerp(fore[j],aft[j],.5f-.5f*Cos(a));
                var point=new Vector3(Sin(a)*width[j],depth,z[j]);
                var n=new Vector3(Sin(a),-Cos(a),-Max(0,j-3)*.10f).normalized;
                Point(Absolute(point),n,Vector2.zero,Color.white,2,Lerp(.66f,.92f,Smooth(.068f,.145f,z[j])),Smooth(.061f,.155f,z[j]));
                if(j==0)continue;
                int a0=k+(j-1)*around+i,b0=k+(j-1)*around+(i+1)%around;
                triangles.AddRange(new[]{a0,b0,a0+around,b0,b0+around,a0+around});
            }
        }

        public void LineNeckOpening(Mesh body, int cloth)
        {
            // Recover the boundary of the Quaternius collar, welding only UV
            // seams for adjacency. Each edge keeps its exact skinning weights,
            // so turning or lifting a shoulder cannot open a hole to the sky.
            var v=body.vertices;
            var w=body.boneWeights;
            var tri=body.GetTriangles(cloth);
            var border=new Dictionary<(Vector3Int,Vector3Int),(int a,int b)>();
            void Edge(int a, int b)
            {
                var u=Vector3Int.RoundToInt(v[a]*10000);
                var t=Vector3Int.RoundToInt(v[b]*10000);
                if(u==t || border.Remove((t,u)))return;
                border[(u,t)]=(a,b);
            }
            for(int j=0;j<tri.Length;j+=3)
            {
                Edge(tri[j],tri[j+1]);
                Edge(tri[j+1],tri[j+2]);
                Edge(tri[j+2],tri[j]);
            }
            var inside=Absolute(new Vector3(0,.039f,.153f));
            var up=Vector3.back;
            int center=Point(inside,up,Vector2.zero,Color.white,6,.45f,1);
            int EdgePoint(int j)
            {
                int i=Point(v[j],up,Vector2.zero,Color.white,6,1);
                weights[i]=w[j];
                return i;
            }
            foreach(var pair in border.Values)
            {
                var p=(v[pair.a]+v[pair.b])*.5f;
                if(Abs(p.x)>.12f*scale || p.z-eye>.23f*scale)continue;
                int a=EdgePoint(pair.a),b=EdgePoint(pair.b);
                if(Vector3.Cross(v[pair.a]-inside,v[pair.b]-inside).z>0)(a,b)=(b,a);
                triangles.Add(center);
                triangles.Add(a);
                triangles.Add(b);
            }
        }

        public Mesh Mesh(Matrix4x4[] poses)
        {
            var m=new Mesh();
            m.SetVertices(position);
            m.SetNormals(normal);
            m.SetUVs(0,uv);
            m.SetUVs(1,regions);
            m.SetColors(color);
            m.SetTriangles(triangles,0);
            m.bindposes=poses;
            m.boneWeights=weights.ToArray();
            m.RecalculateBounds();
            return m;
        }
    }

    static void Dress(string id, Color complexion, Vector4 balance)
    {
        string prefab="Assets/Prefabs/Characters/PF_Hero_"+id+".prefab";
        var hero=PrefabUtility.LoadPrefabContents(prefab);
        try
        {
            var all=hero.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var torso=all.First(k=>k.name!="Portrait");
            var face=all.First(k=>k.name=="Portrait");
            var baseFace=AssetDatabase.LoadAssetAtPath<Mesh>(Source+id+"_Head.asset");
            var body=Object.Instantiate(AssetDatabase.LoadAssetAtPath<Mesh>(Source+id+"_Body.asset"));
            var data=JsonUtility.FromJson<SalouPortraits.Data>(File.ReadAllText("Tools/Portraits/"+id+".portrait"));
            float scale=id=="DavidFlores"?1.045f:id=="NachoDelPaso"?.96f:1f;
            float eye=baseFace.vertices[0].z-data.verts[0].z*scale;
            var bones=torso.bones;
            var g=new Geometry {
                head=Array.FindIndex(bones,k=>k.name=="Head"),
                neck=Array.FindIndex(bones,k=>k.name=="neck_01" || k.name=="Neck"),
                eye=eye, scale=scale };
            if(g.head<0)throw new InvalidOperationException("Missing head bone "+id);
            if(g.neck<0)g.neck=g.head;
            g.Portrait(baseFace,id);
            g.Groom(id);
            g.Collar();

            var mats=torso.sharedMaterials;
            var vertices=body.vertices;
            // Ears, neck and hair now use the same head and neck weights as the portrait.
            for(int j=0;j<body.subMeshCount;j++)
            {
                var m=mats[j];
                if(m.name.EndsWith("_OutfitBody"))
                {
                    g.LineNeckOpening(body,j);
                    mats[j]=Weave(id,m);
                }
                if(m.name.EndsWith("_Steel") || m.name.EndsWith("_ArcaneSteel") || m.name.EndsWith("_Bronze"))
                    mats[j]=Alloy(id,m);
                if(m.name.EndsWith("_Hair")) body.SetTriangles(Array.Empty<int>(),j);
                if(!m.name.EndsWith("_Skin"))continue;
                var source=body.GetTriangles(j);
                var kept=new List<int>();
                for(int i=0;i<source.Length;i+=3)
                {
                    Vector3 center=(vertices[source[i]]+vertices[source[i+1]]+vertices[source[i+2]])/3;
                    if(Abs(center.x)>.19f || center.z-eye>.215f)
                    {
                        for(int k=0;k<3;k++) kept.Add(source[i+k]);
                        continue;
                    }
                }
                body.SetTriangles(kept,j);
            }
            // Preserve slot indices for portrait regeneration and equipment clients.
            body.SetUVs(2,vertices.Select(p=>new Vector3(p.x,p.z-eye,p.y)/scale).ToList());
            torso.sharedMesh=Store(id+"_Wardrobe",body);
            torso.sharedMaterials=mats;
            face.sharedMesh=Store(id+"_Features",g.Mesh(torso.sharedMesh.bindposes));
            face.sharedMaterials=new[]{FaceMaterial(id,complexion,balance)};
            face.localBounds=torso.localBounds;
            PrefabUtility.RecordPrefabInstancePropertyModifications(torso);
            PrefabUtility.RecordPrefabInstancePropertyModifications(face);
            PrefabUtility.SaveAsPrefabAsset(hero,prefab,out bool ok);
            if(!ok)throw new InvalidOperationException(prefab);
        }
        finally { PrefabUtility.UnloadPrefabContents(hero); }
    }

    [MenuItem("Orcos 4/Dress the five heroes")]
    public static void Build()
    {
        if(!AssetDatabase.IsValidFolder("Assets/SalouDetail/Portraits"))
            AssetDatabase.CreateFolder("Assets/SalouDetail","Portraits");
        Dress("JavierCallejo",new Color(.65f,.435f,.343f),new Vector4(1.16f,1.08f,1.01f,.041f));
        Dress("DavidFlores",new Color(.635f,.445f,.352f),new Vector4(1.19f,1.13f,1.03f,.043f));
        Dress("NachoDelPaso",new Color(.736f,.493f,.398f),new Vector4(.93f,1.05f,1.02f,.028f));
        Dress("MihailYavorov",new Color(.738f,.491f,.338f),new Vector4(1.00f,1.05f,1.12f,.023f));
        Dress("Vadillo",new Color(.595f,.408f,.318f),new Vector4(3.0f,2.54f,2.12f,.097f));
        AssetDatabase.SaveAssets();
    }
}
