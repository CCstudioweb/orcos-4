using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

public static class SalouPortraits
{
    const string Dir="Assets/SalouPortraits/";
    [Serializable] public class Data {
        public string id,file;
        public int[] rect,tri;
        public Vector3[] verts;
        public Vector2[] uv;
    }

    static T Asset<T>(string id,T value) where T: Object
    {
        var path=Dir+id+".asset";
        var prior=AssetDatabase.LoadAssetAtPath<T>(path);
        value.name=id;
        if(!prior) {AssetDatabase.CreateAsset(value,path);return value;}
        if(prior is Mesh target && value is Mesh source){
            target.Clear(false);
            target.vertices=source.vertices;
            target.normals=source.normals;
            target.tangents=source.tangents;
            target.uv=source.uv;
            target.bindposes=source.bindposes;
            target.boneWeights=source.boneWeights;
            target.subMeshCount=source.subMeshCount;
            for(int i=0;i<source.subMeshCount;i++)target.SetTriangles(source.GetTriangles(i),i);
            target.bounds=source.bounds;
        }else EditorUtility.CopySerialized(value,prior);
        EditorUtility.SetDirty(prior);
        AssetDatabase.SaveAssetIfDirty(prior);
        Object.DestroyImmediate(value);
        return prior;
    }

    static void FitHair(Mesh mesh, float eye, float scale, string id)
    {
        var v=mesh.vertices.ToList();
        var uv=mesh.uv.ToList();
        var tris=new List<int>();
        int start=v.Count;
        const int steps=64;
        for(int j=0;j<=12;j++)
        for(int i=0;i<steps;i++){
            float a=2*Mathf.PI*i/steps, c=Mathf.Cos(a), s=Mathf.Sin(a);
            float line=.054f*Mathf.Pow(Mathf.Max(0,c),.57f)-.048f*Mathf.Max(-c,0);
            line+=.004f*Mathf.Sin(3*a)+.0015f*Mathf.Sin(13*a);
            if(id=="DavidFlores")line+=.006f;
            float t=j/12f;
            float b=Mathf.Lerp(Mathf.Asin(line/.134f),1.565f,t);
            float width=.084f+.002f*Mathf.Sin(12*a+2*t);
            var p=new Vector3(s*width*Mathf.Cos(b),.006f-.098f*c*Mathf.Cos(b),-.134f*Mathf.Sin(b));
            if(j==0){p.y*=.87f;p.x*=.91f;}
            v.Add(new Vector3(0,0,eye)+p*scale);
            uv.Add(new Vector2(i/(float)steps,t));
            if(j==0)continue;
            int k=start+(j-1)*steps+i, l=start+(j-1)*steps+(i+1)%steps;
            tris.AddRange(new[]{k,k+steps,l,l,k+steps,l+steps});
        }
        mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.subMeshCount=2;mesh.SetTriangles(tris,1);
    }

    [MenuItem("Orcos 4/Import rebuilt portraits")]
    public static void Build()
    {
        if(!AssetDatabase.IsValidFolder("Assets/SalouPortraits"))AssetDatabase.CreateFolder("Assets","SalouPortraits");
        foreach(var file in Directory.GetFiles("Tools/Portraits","*.portrait")){
            var d=JsonUtility.FromJson<Data>(File.ReadAllText(file));
            var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(Dir+d.id+"_Albedo.asset");
            if(!tex){
            var source=new Texture2D(2,2);
            source.LoadImage(File.ReadAllBytes(d.file));
            int[] rect=d.rect;
            var face=new Texture2D(rect[2],rect[3],TextureFormat.RGBA32,true);
            face.SetPixels(source.GetPixels(rect[0],source.height-rect[1]-rect[3],rect[2],rect[3]));
            face.wrapMode=TextureWrapMode.Clamp;
            face.Apply(true);
            Object.DestroyImmediate(source);
            tex=Asset(d.id+"_Albedo",face);
            }
            var skin=SalouFinish.Surface("Portrait_"+d.id,Color.white,.18f);
            skin.mainTexture=tex;
            skin.SetTexture("_BaseMap",tex);
            skin.SetTexture("_EmissionMap",tex);
            skin.EnableKeyword("_EMISSION");
            float fill=d.id=="Vadillo"?.8f:d.id=="NachoDelPaso"?.23f:.16f;
            skin.SetColor("_EmissionColor",new Color(fill,fill*.94f,fill*.9f));
            EditorUtility.SetDirty(skin);
            var path="Assets/Prefabs/Characters/PF_Hero_"+d.id+".prefab";
            var go=PrefabUtility.LoadPrefabContents(path);
            try{
                var r=go.GetComponentInChildren<SkinnedMeshRenderer>();
                var src=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Characters/Hero_"+d.id+".fbx").GetComponentInChildren<SkinnedMeshRenderer>();
                var body=Object.Instantiate(src.sharedMesh);
                var mats=r.sharedMaterials.Take(body.subMeshCount).ToArray();
                var eye=body.GetSubMesh(Array.FindIndex(mats,m=>m.name.EndsWith("_Eyes"))).bounds.center;
                var verts=body.vertices;
                
                var headIndex=Array.FindIndex(r.bones,b=>b.name=="Head");
                if(headIndex<0)throw new Exception("Missing Head");
                float scale=d.id=="NachoDelPaso"?.96f:d.id=="DavidFlores"?1.045f:1;
                float torso=d.id=="DavidFlores"?1.048f:d.id=="NachoDelPaso"?1.035f:d.id=="JavierCallejo"?.945f:1;
                for(int i=0;i<verts.Length;i++){
                    var v=verts[i];
                    float w=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.6f,1.15f,-v.z))*
                        Mathf.InverseLerp(.49f,.2f,Mathf.Abs(v.x))*Mathf.InverseLerp(.12f,.25f,v.z-eye.z);
                    verts[i]=new Vector3(v.x*Mathf.Lerp(1,torso,w),v.y*Mathf.Lerp(1,torso,w),v.z);
                }
                for(int i=0;i<mats.Length;i++){
                    string n=mats[i].name;
                    var tris=body.GetTriangles(i);
                    var kept=new List<int>();
                    bool isHair=n.EndsWith("_Hair");
                    bool isSkin=n.EndsWith("_Skin");
                    bool drop=n.EndsWith("_Eyes")||n.Contains("Glasses")||n.Contains("Sunglasses");
                    if(!isHair&&!isSkin&&!drop)continue;
                    for(int j=0;j<tris.Length;j+=3){
                        var a=verts[tris[j]];var b=verts[tris[j+1]];var c=verts[tris[j+2]];
                        var p=(a+b+c)/3;
                        float dy=p.z-eye.z;
                        if(drop)continue;
                        if(isSkin && (dy<.087f*scale || p.y<-.048f && dy<.137f) && !(Mathf.Abs(p.x)>.072f*scale&&p.y>-.025f&&dy>-.036f))continue;
                        if(isHair && dy>-.043f && p.y<-.011f && (d.id!="Vadillo"||Mathf.Abs(p.x)<.069f))continue;
                        kept.Add(tris[j]);kept.Add(tris[j+1]);kept.Add(tris[j+2]);
                    }
                    body.SetTriangles(kept,i);
                }
                body.vertices=verts;
                body.RecalculateBounds();
                r.sharedMesh=Asset(d.id+"_Body",body);
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);

                var m=new Mesh();
                m.vertices=d.verts.Select(v=>new Vector3(v.x*scale,v.y*scale,eye.z+v.z*scale)).ToArray();
                m.triangles=d.tri;
                m.uv=d.uv;
                FitHair(m,eye.z,scale,d.id);
                m.bindposes=src.sharedMesh.bindposes;
                m.boneWeights=Enumerable.Repeat(new BoneWeight{boneIndex0=headIndex,weight0=1},m.vertexCount).ToArray();
                m.RecalculateBounds();m.RecalculateNormals();m.RecalculateTangents();
                var child=r.transform.Find("Portrait");
                if(!child){child=new GameObject("Portrait").transform;child.SetParent(r.transform,false);}
                var nr=child.GetComponent<SkinnedMeshRenderer>();
                if(!nr)nr=child.gameObject.AddComponent<SkinnedMeshRenderer>();
                nr.sharedMesh=Asset(d.id+"_Head",m);
                nr.bones=r.bones;nr.rootBone=r.rootBone;
                var hair=SalouFinish.Surface("Roots_"+d.id,d.id=="NachoDelPaso"?new Color(.25f,.144f,.095f):new Color(.145f,.093f,.07f),.21f);
                nr.sharedMaterials=new[]{skin,hair};
                nr.localBounds=r.localBounds;
                PrefabUtility.SaveAsPrefabAsset(go,path);
            }finally{PrefabUtility.UnloadPrefabContents(go);}
        }
        AssetDatabase.SaveAssets();
    }
}
