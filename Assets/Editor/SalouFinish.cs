using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static UnityEngine.Mathf;

// Final pass after the five scene generators. Keep gameplay colliders and navigation intact.
public static class SalouFinish
{
    const string Dir = "Assets/SalouDetail/";
    [MenuItem("Orcos 4/Finish marina and heroes")]
    public static void Run()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.name != "PortDeSalou" || Application.isPlaying) return;
        Apply();
        EditorSceneManager.SaveScene(scene);
    }

    internal static Material Surface(string name, Color color, float gloss = .2f, float metal = 0)
    {
        var path = Dir + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.color = color;
        m.SetFloat("_Smoothness", gloss);
        m.SetFloat("_Metallic", metal);
        m.SetFloat("_Cull", 0);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    class Geometry
    {
        readonly List<Vector3> v = new();
        readonly List<int>[] indices = {new(),new(),new()};
        public void Quad(int slot, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int k = v.Count;
            v.AddRange(new[]{a,b,c,d});
            indices[slot].AddRange(new[]{k,k+1,k+2,k,k+2,k+3});
        }
        public Mesh Save(string name)
        {
            var path = Dir + name + ".asset";
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!m) { m = new Mesh {name=name}; AssetDatabase.CreateAsset(m,path); }
            m.Clear();
            m.SetVertices(v);
            m.subMeshCount = indices.Count(x=>x.Count>0);
            for(int i=0;i<m.subMeshCount;i++) m.SetTriangles(indices[i],i);
            m.RecalculateNormals();
            m.RecalculateBounds();
            EditorUtility.SetDirty(m);
            return m;
        }
    }

    static GameObject Place(Transform parent,string name,Mesh mesh,Vector3 position,params Material[] materials)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent,false);
        go.transform.position = position;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = materials;
        return go;
    }

    static Vector3 Radial(float a) => new Vector3(Cos(a),0,Sin(a));
    static Mesh Palm()
    {
        var g = new Geometry();
        Vector3 Trunk(int i,int j) {
            float t = i/56f;
            float radius = .22f+.12f*Pow(1-t,6)+.19f*Pow(t,16)+.038f*(i%2);
            return new Vector3(.35f*t*t,t*7.7f,0)+Radial(j*PI/5)*radius;
        }
        for(int i=0;i<56;i++)
            for(int j=0;j<10;j++)
                g.Quad(0,Trunk(i,j),Trunk(i+1,j),Trunk(i+1,j+1),Trunk(i,j+1));
        for(int i=0;i<32;i++)
        {
            var dir = Radial(i*2.39996f);
            var side = Vector3.Cross(Vector3.up,dir);
            float lift = i/31f;
            Vector3 Stem(float t) => new Vector3(.35f,7.55f+lift*.48f,0)
                + dir*((3.45f-1.65f*lift*lift+.23f*Sin(i*13))*t)
                + Vector3.up*(t*(1.55f+2.7f*lift)-t*t*(3.25f-lift*1.35f));
            for(int j=0;j<20;j++)
            {
                float t=j*.05f;
                Vector3 p=Stem(t),q=Stem(t+.05f);
                var w=side*(.04f-.032f*t);
                g.Quad(1,p-w,q-w,q+w,p+w);
                for(int s=-1;s<=1;s+=2)
                {
                    float length=.12f+.55f*Sin(PI*Pow(t,.76f));
                    var tip=p+(side*s+dir*(.55f+t)-Vector3.up*(.45f+.21f*Sin(j*33+i)))*length;
                    g.Quad(i%3==0?2:1,p,s>0?q:tip,tip+dir*.025f,s>0?tip:q);
                }
            }
        }
        return g.Save("Phoenix");
    }

    internal static Mesh Hedge()
    {
        var g=new Geometry();
        var rng=new System.Random(731);
        float R() => (float)rng.NextDouble();
        for(int i=0;i<1700;i++)
        {
            float z=R()*2-1;
            float crest=.5f+.045f*Sin(z*PI*3)+.023f*Cos(z*PI*7);
            float y=Lerp(-.41f,crest,R());
            float width=.295f+.03f*Sin(z*7+y*4)+.04f*R();
            var p=new Vector3(i%2==0?width:-width,y,z);
            if(i%4==0)p=new Vector3((R()-.5f)*.61f,crest,z);
            var a=Radial(R()*PI*2)*(.025f+R()*.037f);
            var b=new Vector3(R()-.5f,.64f,R()-.5f)*(.065f+R()*.068f);
            int tone=Clamp(FloorToInt((p.y+.42f)*1.3f+R()*1.85f),0,2);
            g.Quad(tone,p-a,p+b,p+a,p-b);
        }
        return g.Save("Myrtle");
    }

    static void Club(Transform root)
    {
        var center = new Vector3(-3.7f,0,-11);
        var white = Surface("Lime",new Color(.94f,.94f,.91f));
        var dark = Surface("Anodised",new Color(.16f,.23f,.25f),.48f,.35f);
        var gold = Surface("Brass",new Color(.85f,.61f,.28f),.45f,.48f);
        var g=new Geometry();
        for(int j=0;j<144;j++)
        {
            var a=Radial(PI*j/72);
            var b=Radial(PI*(j+1)/72);
            Vector3 P(Vector3 dir,float r,float y)=>dir*r+Vector3.up*y;
            g.Quad(0,P(a,23.64f,4.16f),P(a,23.64f,6.04f),P(b,23.64f,6.04f),P(b,23.64f,4.16f));
            g.Quad(0,P(a,23.64f,4.16f),P(b,23.64f,4.16f),P(b,23,4.16f),P(a,23,4.16f));
            g.Quad(1,P(a,23.66f,4.14f),P(a,23.66f,4.21f),P(b,23.66f,4.21f),P(b,23.66f,4.14f));
            g.Quad(0,P(a,24.19f,9.15f),P(b,24.19f,9.15f),P(b,22,9.15f),P(a,22,9.15f));
            g.Quad(1,P(a,24.19f,9.17f),P(a,24.19f,9.26f),P(b,24.19f,9.26f),P(b,24.19f,9.17f));
        }
        Place(root,"Curved stucco fascia",g.Save("Fascia"),center,white,dark);
        var letters=AssetDatabase.LoadAllAssetsAtPath(Dir+"ClubSalou.obj").OfType<Mesh>().First();
        var sign=Place(root,"Club Nàutic Salou",letters,center+Vector3.up*4.54f,gold).transform;
        sign.rotation=Quaternion.Euler(0,-24,0);
        sign.localScale=new Vector3(-1,1,1);
        foreach(var r in GameObject.Find("Club_Nautic_Window_Mullions").GetComponentsInChildren<Renderer>()) {
            r.sharedMaterial=dark;
            var t=r.transform;
            t.localScale=r.name.StartsWith("Mullion")?new Vector3(.075f,3.15f,.12f):new Vector3(.06f,.055f,t.localScale.z);
        }
        var glass=GameObject.Find("Club_Nautic_Panoramic_Glass").GetComponent<Renderer>().sharedMaterials[1];
        glass.color=new Color(.82f,.95f,1f);
        glass.SetFloat("_Smoothness",.82f);
        glass.SetFloat("_Metallic",.12f);
        glass.EnableKeyword("_EMISSION");
        glass.SetColor("_EmissionColor",new Color(.026f,.075f,.098f));
        EditorUtility.SetDirty(glass);
    }

    static void Atmosphere(Transform root)
    {
        foreach(var label in Object.FindObjectsByType<TextMesh>())
        {
            var path=Dir+label.name+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m) {
                m=new Material(Shader.Find("Orcos4/SalouSigns"));
                AssetDatabase.CreateAsset(m,path);
            }
            m.mainTexture=label.font.material.mainTexture;
            label.GetComponent<Renderer>().sharedMaterial=m;
            EditorUtility.SetDirty(m);
        }
        var sky=RenderSettings.skybox;
        sky.SetColor("_SkyTint",new Color(.49f,.55f,.61f));
        sky.SetFloat("_AtmosphereThickness",.93f);
        sky.SetFloat("_Exposure",1.14f);
        EditorUtility.SetDirty(sky);
        var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Materials/SalouPort/Salou_URP_VolumeProfile.asset");
        if(profile.TryGet<ColorAdjustments>(out var grade)){
            grade.contrast.value=3;
            grade.saturation.value=1;
            grade.postExposure.value=.03f;
            EditorUtility.SetDirty(grade);
        }
        var sea=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/SalouPort/M_MediterraneanWater.mat");
        sea.SetColor("_ShallowColor",new Color(.092f,.51f,.57f));
        sea.SetColor("_MidColor",new Color(.045f,.385f,.51f));
        sea.SetColor("_SkyTint",new Color(.53f,.73f,.84f));
        EditorUtility.SetDirty(sea);
        var pool=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/SalouPort/M_PoolWaterTurquoise.mat");
        pool.shader=sea.shader;
        pool.SetColor("_ShallowColor",new Color(.22f,.86f,.83f));
        pool.SetColor("_MidColor",new Color(.12f,.72f,.76f));
        pool.SetFloat("_WaveScale",.43f);
        pool.SetFloat("_FoamStrength",0);
        pool.SetFloat("_WaveSpeed",.35f);
        EditorUtility.SetDirty(pool);
        GameObject.Find("Pool_InnerShimmer").GetComponent<Renderer>().enabled=false;

    }

    static Texture2D Normal(string file)
    {
        string path=Dir+file+".jpg";
        var imp=(TextureImporter)AssetImporter.GetAtPath(path);
        if(imp.textureType!=TextureImporterType.NormalMap) {
            imp.textureType=TextureImporterType.NormalMap;
            imp.anisoLevel=4;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static void Heroes()
    {
        var cloth=Normal("fabric_pattern_07");
        var leather=Normal("brown_leather");
        foreach(var id in AssetDatabase.FindAssets("t:Material",new[]{"Assets/Materials/Characters"}))
        {
            var m=AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(id));
            string n=m.name;
            if(n.Contains("_Outfit"))
            {
                bool belt=n.Contains("Belt")||n.Contains("Acc");
                m.SetTexture("_DetailNormalMap",belt?leather:cloth);
                m.SetTextureScale("_DetailAlbedoMap",Vector2.one*(belt?5:8));
                m.SetFloat("_DetailNormalMapScale",belt?.46f:.32f);
                m.EnableKeyword("_DETAIL_MULX2");
                m.SetFloat("_Smoothness",belt?.39f:.21f);
                m.SetFloat("_BumpScale",.56f);
            }
            else if(n.EndsWith("_Skin")) {
                m.SetFloat("_Smoothness",.24f);
                m.SetFloat("_BumpScale",.34f);
                m.EnableKeyword("_EMISSION");
                m.SetTexture("_EmissionMap",m.GetTexture("_BaseMap"));
                m.SetColor("_EmissionColor",new Color(.072f,.051f,.042f));
            }
            else if(n.EndsWith("_Steel")) {
                m.SetFloat("_Metallic",.61f);
                m.SetFloat("_Smoothness",.49f);
            }
            else if(n.EndsWith("_GlassesLens")) {
                m.color=new Color(.83f,.93f,1,.085f);
                m.SetFloat("_Smoothness",.63f);
                m.SetFloat("_SpecularHighlights",0);
                m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            }
            else continue;
            EditorUtility.SetDirty(m);
        }
    }

    public static void Apply()
    {
        const string group="Salou • Detall";
        var old=GameObject.Find(group);
        if(old) Object.DestroyImmediate(old);
        var root=new GameObject(group).transform;
        SalouAccess.Apply(root);

        SalouTerrace.Apply(root);
        SalouShoreFinish.Apply(root);
        SalouIllusion.Apply(root);
        SalouSkyline.Apply(root);
        var palm=Palm();
        var hedge=Hedge();
        var trunk=Surface("Bark",new Color(.41f,.30f,.205f));
        var leaf=Surface("Frond",new Color(.22f,.39f,.17f));
        var tips=Surface("Sage",new Color(.39f,.51f,.21f));
        var deep=Surface("MyrtleDark",new Color(.11f,.235f,.12f));
        var mid=Surface("MyrtleMid",new Color(.19f,.32f,.13f));
        var light=Surface("MyrtleLight",new Color(.28f,.41f,.17f));
        foreach(var t in Object.FindObjectsByType<Transform>())
        {
            string n=t.name;
            if(n.StartsWith("Harbor_Bench_") || n.StartsWith("Harbor_TrashBin_") ||
               n.StartsWith("Harbor_OlivePlanter_") || n.StartsWith("Espigon_MarinaBin_") ||
               n.StartsWith("Espigon_BlueBin_") || n.StartsWith("Pier_Corner_Planter_") ||
               n.StartsWith("Terrace_Planter_") || n.StartsWith("Terrassa_ShadeTree_") ||
               n.StartsWith("PalmTree_")) {
                t.gameObject.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(t.gameObject);
                continue;
            }
            if(t.name.Contains("_Palm_") && (t.name.StartsWith("JaumeI")||t.name.StartsWith("Miramar")||t.name.StartsWith("Mirador")))
            {
                var rs=t.GetComponentsInChildren<Renderer>();
                if(rs.Length==0) continue;
                var bounds=rs[0].bounds;
                foreach(var r in rs) {
                    bounds.Encapsulate(r.bounds);
                    r.enabled=false;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                }
                var p=Place(root,"Phoenix",palm,new Vector3(t.position.x,bounds.min.y,t.position.z),trunk,leaf,tips).transform;
                p.rotation=Quaternion.Euler(0,t.eulerAngles.y,0);
                p.localScale=Vector3.one*Clamp(bounds.size.y/9.9f,.74f,1.35f);
            }
            if(t.name.StartsWith("Terrace_DensePrivacyHedge_")) {
                t.GetComponent<Renderer>().sharedMaterial=deep;
                int count=CeilToInt(t.localScale.z/2);
                for(int i=0;i<count;i++) {
                    var p=Place(root,"Myrtle",hedge,t.TransformPoint(0,0,(i+.5f)/count-.5f),deep,mid,light).transform;
                    p.rotation=t.rotation;
                    p.localScale=new Vector3(1,1,t.localScale.z/(2*count));
                }
            }
            if(t.name.StartsWith("Terrace_HedgeCrown_")) t.GetComponent<Renderer>().sharedMaterial=mid;
        }
        // Crown centres along the two paths east of the club and west beach edge.
        Vector2[] groves={new(42,4),new(42,-8),new(44,-19),new(46,-32),new(48,-45),
            new(59,5),new(60,-8),new(61,-22),new(63,-34),new(64,-46),
            new(-39,12),new(-41,1),new(-42,-10),new(-44,-22)};
        for(int i=0;i<groves.Length;i++){
            Vector2 loc=groves[i];
            var tree=Place(root,"Phoenix",palm,new Vector3(loc.x,1.42f,loc.y),trunk,leaf,tips).transform;
            tree.localScale=Vector3.one*(.86f+.05f*(i%4));
            tree.rotation=Quaternion.Euler(0,137*i,0);
        }
        SalouMoll.Apply(root);
        SalouParkingDetail.Apply(root);
        Club(root);
        Atmosphere(root);
        SalouFleetFinish.Apply();
        Heroes();
        var sun=RenderSettings.sun;
        if(!sun) sun=Object.FindObjectsByType<Light>().First(l=>l.type==LightType.Directional);
        sun.transform.rotation=Quaternion.Euler(37,-54,0);
        sun.intensity=1.65f;
        sun.shadowStrength=.69f;
        sun.color=new Color(1,.943f,.857f);
        RenderSettings.sun=sun;
        RenderSettings.ambientMode=AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(.69f,.81f,.94f);
        RenderSettings.ambientEquatorColor=new Color(.81f,.81f,.79f);
        RenderSettings.ambientGroundColor=new Color(.58f,.52f,.45f);
        RenderSettings.fogStartDistance=55;
        RenderSettings.fogEndDistance=945;
        var rp=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
        rp.shadowDistance=110;
        rp.mainLightShadowmapResolution=4096;
        EditorUtility.SetDirty(rp);
        foreach(var cam in Object.FindObjectsByType<Camera>()) {
            var data=cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing=true;
            data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality=AntialiasingQuality.High;
        }
        PortVisibilitySetup.Apply();
        AssetDatabase.SaveAssets();
    }
}
