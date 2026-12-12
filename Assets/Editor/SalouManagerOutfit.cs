using System;
using System.Collections.Generic;
using System.Linq;
using Orcos4.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Retarget the project's Quaternius Ranger outfit onto the orc rig in its bind pose.
// No per-frame bone lookups, runtime material copies or changes to the hero source.
public static class SalouManagerOutfit
{
    const string Dir = "Assets/SalouDetail/";
    public const string PrefabPath = "Assets/Prefabs/Enemies/PF_JordiUget.prefab";
    const string BasePath = "Assets/Prefabs/Enemies/PF_Enemy_OrcBrute.prefab";
    const string UniformSource = "Assets/Prefabs/Characters/PF_Hero_DavidFlores.prefab";

    static Mesh Target(string name)
    {
        string path = Dir + name + ".asset";
        var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (!m) { m = new Mesh { name=name }; AssetDatabase.CreateAsset(m, path); }
        m.Clear(false);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Fabric(string name, Color color, float gloss = .28f, float metal = 0)
    {
        var m = SalouFinish.Surface(name, color, gloss, metal);
        m.SetFloat("_Cull", 2);
        return m;
    }

    static void Dress(SkinnedMeshRenderer body, SkinnedMeshRenderer source, Material gold, Material navy)
    {
        var old = body.sharedMesh;
        var orc = old.vertices;
        var head = Target("JordiHead");
        // Taper the original neck below the collar. Keep the rigged jaw and ears unmodified.
        for(int i=0;i<orc.Length;i++)
        {
            var p=orc[i];
            float width=Mathf.Lerp(.51f,1f,Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(1.48f,1.596f,p.y)));
            orc[i]=new Vector3(p.x*width,p.y,(p.z+.01f)*width-.01f);
        }
        head.vertices = orc;
        head.uv = old.uv;
        head.normals = old.normals;
        head.tangents = old.tangents;
        head.boneWeights = old.boneWeights;
        head.bindposes = old.bindposes;
        var kept = new List<int>();
        var tris = old.triangles;
        for (int i=0; i<tris.Length; i+=3)
        {
            var c = (orc[tris[i]] + orc[tris[i+1]] + orc[tris[i+2]])/3;
            if (c.y < 1.49f || (c.y < 1.54f && Mathf.Abs(c.x) > .115f)) continue;
            kept.Add(tris[i]); kept.Add(tris[i+1]); kept.Add(tris[i+2]);
        }
        head.SetTriangles(kept,0);
        head.bounds = old.bounds;
        var face = Fabric("JordiSkin", new Color(1.05f,1.56f,1.65f));
        face.mainTexture = body.sharedMaterial.mainTexture;
        body.sharedMesh = head;
        body.sharedMaterial = face;
        var hair = body.transform.parent.GetComponentsInChildren<SkinnedMeshRenderer>().FirstOrDefault(r=>r.name.EndsWith("Hair"));
        if (hair) hair.enabled = false;

        var mesh = source.sharedMesh;
        var srcBones = source.bones;
        var bones = body.bones;
        int[] remap = srcBones.Select(b=>Array.FindIndex(bones,k=>k.name==b.name)).ToArray();
        int Map(int index,float weight)
        {
            if (weight<=0) return 0;
            if (remap[index]>=0) return remap[index];
            var node = srcBones[index].parent;
            while(node!=null)
            {
                int mapped = Array.FindIndex(bones,b=>b.name == node.name);
                if(mapped>=0) return mapped;
                node=node.parent;
            }
            throw new InvalidOperationException(srcBones[index].name);
        }
        // Both models have the same T pose. Compute metric conversion from the arm span.
        var bind = mesh.bindposes;
        float Arm(Matrix4x4[] poses, Transform[] rig) =>
            poses[Array.FindIndex(rig,b=>b.name=="hand_l")].inverse.MultiplyPoint3x4(Vector3.zero).magnitude;
        float scale = Arm(old.bindposes,bones) / Arm(bind,srcBones);
        var uniform = Target("JordiUniform");
        var weights = mesh.boneWeights;
        var positions = mesh.vertices;
        var normals = mesh.normals;
        var uv = mesh.uv;
        var fitted = new List<Vector3>();
        var fittedNormals = new List<Vector3>();
        var fittedUv = new List<Vector2>();
        var fittedWeights = new List<BoneWeight>();
        var mapping = new Dictionary<int,int>();
        var groups = new List<int>[] {new(),new(),new(),new()};
        Vector3 Convert(Vector3 pt) => new Vector3(-pt.x,-pt.z,-pt.y);
        for(int i=0; i<mesh.subMeshCount; i++)
        {
            string key = source.sharedMaterials[i].name;
            int dest = key.EndsWith("OutfitBody") ? 0 : key.EndsWith("OutfitMain") ? 1 :
                key.EndsWith("OutfitAcc") ? 2 : key.EndsWith("Steel") || key.EndsWith("OutfitBelt") ? 3 : -1;
            if(dest<0) continue;
            foreach(int index in mesh.GetTriangles(i))
            {
                if(!mapping.TryGetValue(index,out int id))
                {
                    id=fitted.Count; mapping.Add(index,id);
                    var p=Convert(positions[index])*scale;
                    fitted.Add(p);
                    fittedNormals.Add(Convert(normals[index]));
                    fittedUv.Add(uv[index]);
                    var w=weights[index];
                    w.boneIndex0=Map(w.boneIndex0,w.weight0);
                    w.boneIndex1=Map(w.boneIndex1,w.weight1);
                    w.boneIndex2=Map(w.boneIndex2,w.weight2);
                    w.boneIndex3=Map(w.boneIndex3,w.weight3);
                    fittedWeights.Add(w);
                }
                groups[dest].Add(id);
            }
        }
        uniform.SetVertices(fitted);
        uniform.SetNormals(fittedNormals);
        uniform.SetUVs(0,fittedUv);
        uniform.bindposes=old.bindposes;
        uniform.boneWeights=fittedWeights.ToArray();
        uniform.subMeshCount=groups.Length;
        for(int i=0;i<groups.Length;i++)uniform.SetTriangles(groups[i],i);
        uniform.RecalculateBounds();
        var jacket=Fabric("JordiIvory",new Color(.97f,.945f,.865f));
        var boots=Fabric("JordiLeather",new Color(.235f,.10f,.047f),.36f);
        Wear(body,uniform,new[]{jacket,navy,boots,gold});
    }

    static void Wear(SkinnedMeshRenderer body,Mesh mesh,Material[] palette)
    {
        var obj = new GameObject(mesh.name);
        obj.transform.SetParent(body.transform,false);
        var r = obj.AddComponent<SkinnedMeshRenderer>();
        r.sharedMesh=mesh;
        r.sharedMaterials=palette;
        r.rootBone=body.rootBone;
        r.bones=body.bones;
        r.localBounds=body.localBounds;
    }

    static void Cap(SkinnedMeshRenderer body, Material gold, Material navy)
    {
        const int steps=40;
        var v = new List<Vector3>();
        var groups = new List<int>[] {new(),new(),new()};
        int Ring(float y, float width, float depth, float offset=0, float lift=0)
        {
            int k=v.Count;
            for(int i=0;i<steps;i++){
                float a=i*Mathf.PI*2/steps;
                v.Add(new Vector3(width*Mathf.Sin(a),y+.041f+lift*Mathf.Cos(a),offset+depth*Mathf.Cos(a)));
            }
            return k;
        }
        void Join(int a,int b,int slot)
        {
            for(int i=0;i<steps;i++){
                int j=(i+1)%steps;
                groups[slot].AddRange(new[]{a+i,a+j,b+j,a+i,b+j,b+i});
            }
        }
        int last=Ring(1.704f,.108f,.117f,-.015f);
        void Row(int m,float y,float x,float z,float offset,float lift=0)
        {
            int r=Ring(y,x,z,offset,lift);
            Join(last,r,m);
            last=r;
        }
        Row(1,1.71f,.117f,.128f,-.015f);
        Row(1,1.74f,.12f,.131f,-.015f);
        Row(2,1.742f,.123f,.134f,-.015f);
        Row(2,1.752f,.124f,.135f,-.015f);
        Row(0,1.765f,.128f,.14f,-.007f,.004f);
        Row(0,1.797f,.159f,.159f,.002f,.02f);
        Row(0,1.818f,.153f,.154f,.002f,.02f);
        Row(0,1.831f,.13f,.128f,0,.016f);
        Row(0,1.842f,.001f,.001f,0);
        last=Ring(1.697f,.115f,.085f,.097f,-.014f);
        Row(2,1.701f,.117f,.087f,.097f,-.014f);
        Row(1,1.709f,.114f,.085f,.097f,-.014f);
        Row(1,1.714f,.001f,.001f,.097f);
        // Embroidered anchor in the centre of the white crown.
        void Band(float x0,float y0,float x1,float y1)
        {
            Vector3 a = new Vector3(x0,y0+.041f,.164f);
            Vector3 b = new Vector3(x1,y1+.041f,.164f);
            var side=Vector3.Cross(b-a,Vector3.forward).normalized*.0035f;
            int i=v.Count;
            v.AddRange(new[]{a-side,a+side,b+side,b-side});
            groups[2].AddRange(new[]{i,i+1,i+2,i,i+2,i+3});
        }
        Band(0,1.788f,0,1.834f);Band(-.013f,1.82f,.013f,1.82f);
        for(int s=-1;s<=1;s+=2){Band(0,1.79f,.016f*s,1.796f);Band(.016f*s,1.796f,.022f*s,1.807f);}
        // The underside of the peak is visible from a player's eye level.
        int rim=Ring(1.696f,.114f,.084f,.097f,-.014f);
        Join(Ring(1.693f,.001f,.001f,.097f),rim,1);
        var mesh=Target("JordiCap");
        mesh.SetVertices(v);
        mesh.bindposes=body.sharedMesh.bindposes;
        int bone=Array.FindIndex(body.bones,t=>t.name=="Head");
        mesh.boneWeights=Enumerable.Repeat(new BoneWeight{boneIndex0=bone,weight0=1},v.Count).ToArray();
        mesh.subMeshCount=3;
        for(int i=0;i<3;i++)mesh.SetTriangles(groups[i],i);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        Wear(body,mesh,new[]{Fabric("JordiCapWhite",new Color(1,.985f,.935f)),navy,gold});
    }

    [MenuItem("Orcos 4/Equip Jordi Uget")]
    public static void Build()
    {
        if(Application.isPlaying)return;
        var root=PrefabUtility.LoadPrefabContents(BasePath);
        try{
            root.name="PF_JordiUget";
            var body=root.GetComponentsInChildren<SkinnedMeshRenderer>().First(r=>r.name=="Orc_Male_Body");
            var src=AssetDatabase.LoadAssetAtPath<GameObject>(UniformSource).GetComponentsInChildren<SkinnedMeshRenderer>()
                .First(r=>r.name=="DavidFlores_Mesh");
            var gold=Fabric("JordiBrass",new Color(.96f,.63f,.19f),.52f,.42f);
            var navy=Fabric("JordiNavy",new Color(.065f,.155f,.26f),.29f);
            Dress(body,src,gold,navy);
            Cap(body,gold,navy);
            root.GetComponent<EnemyAgent>().displayName=SalouWaveManager.BossTitle;
            foreach(var asset in AssetDatabase.FindAssets("Jordi",new[]{"Assets/SalouDetail"}))
                AssetDatabase.SaveAssetIfDirty(AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(asset)));
            PrefabUtility.SaveAsPrefabAsset(root,PrefabPath);
        } finally { PrefabUtility.UnloadPrefabContents(root); }
        var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if(scene.name!="PortDeSalou")return;
        var wave=Object.FindAnyObjectByType<SalouWaveManager>();
        wave.managerPrefab=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        EditorUtility.SetDirty(wave);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }
}
