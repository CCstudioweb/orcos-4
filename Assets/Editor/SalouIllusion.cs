using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;

// Upper theatre entrance at Espigó del Moll, facing Passeig de Jaume I. Positions are metres, local +Z faces the street.
// Footprint 120273089 and the local ICGC orthophoto. Heights and canopy projection are estimates.
public static class SalouIllusion
{
    const string Dir="Assets/Illusion/";

    static Material Finish(string id,Color color,float smooth=.3f,float metal=0,string image=null)
    {
        string path=Dir+id+".mat";
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!m) {
            var shader=Shader.Find("Universal Render Pipeline/"+(image==null?"Lit":"Unlit"));
            m=new Material(shader);
            AssetDatabase.CreateAsset(m,path);
        }
        m.SetColor("_BaseColor",color);
        if(image!=null) {
            m.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Dir+image));
            if(image.EndsWith(".png")) {
                m.SetFloat("_AlphaClip",1);
                m.SetFloat("_Cutoff",.27f);
                m.EnableKeyword("_ALPHATEST_ON");
                m.SetOverrideTag("RenderType","TransparentCutout");
                m.renderQueue=2450;
            }
        } else {
            m.SetFloat("_Smoothness",smooth);
            m.SetFloat("_Metallic",metal);
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    // One static mesh per finish. Rails and canopy details need no individual colliders.
    sealed class Facade
    {
        readonly Transform root;
        readonly Dictionary<Material,List<CombineInstance>> batches=new();
        readonly Mesh cube,quad,cylinder;
        static Mesh Primitive(PrimitiveType type)
        {
            var temp=GameObject.CreatePrimitive(type);
            var mesh=temp.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(temp);
            return mesh;
        }
        public Facade(Transform parent)
        {
            root=parent;
            cube=Primitive(PrimitiveType.Cube);
            quad=Primitive(PrimitiveType.Quad);
            cylinder=Primitive(PrimitiveType.Cylinder);
        }
        void Add(Material m,Mesh shape,Vector3 p,Quaternion q,Vector3 scale)
        {
            if(!batches.TryGetValue(m,out var batch)) batches[m]=batch=new List<CombineInstance>();
            batch.Add(new CombineInstance { mesh=shape,transform=Matrix4x4.TRS(p,q,scale) });
        }
        public void Box(Material m,float x,float y,float z,float w,float h,float depth,bool solid=false)
        {
            var p=new Vector3(x,y,z);
            var size=new Vector3(w,h,depth);
            Add(m,cube,p,Quaternion.identity,size);
            if(solid) {
                var col=root.gameObject.AddComponent<BoxCollider>();
                col.center=p;
                col.size=size;
            }
        }
        public void Rod(Material m,Vector3 start,Vector3 end,float diameter)
        {
            var d=end-start;
            Add(m,cylinder,(start+end)*.5f,Quaternion.FromToRotation(Vector3.up,d),
                new Vector3(diameter,d.magnitude*.5f,diameter));
        }
        public void Face(Material m,float x,float y,float z,float width,float height)
        {
            Add(m,quad,new Vector3(x,y,z),Quaternion.Euler(0,180,0),new Vector3(width,height,1));
        }
        public void Build()
        {
            foreach(var pair in batches) {
                string path=Dir+"HOI_"+pair.Key.name+".asset";
                var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(!mesh) {
                    mesh=new Mesh { name="HOI_"+pair.Key.name };
                    AssetDatabase.CreateAsset(mesh,path);
                }
                mesh.Clear();
                mesh.CombineMeshes(pair.Value.ToArray(),true,true);
                mesh.RecalculateBounds();
                EditorUtility.SetDirty(mesh);
                var node=new GameObject(pair.Key.name);
                node.transform.SetParent(root,false);
                node.AddComponent<MeshFilter>().sharedMesh=mesh;
                node.AddComponent<MeshRenderer>().sharedMaterial=pair.Key;
            }
        }
    }

    public static void Apply(Transform root)
    {
        const string name="House of Illusion";
        var previous=root.Find(name);
        if(previous) Object.DestroyImmediate(previous.gameObject);
        var venue=new GameObject(name).transform;
        venue.SetParent(root,false);
        // Local X follows the measured 83.65,0.14 -> 100.15,2.57 facade.
        venue.position=new Vector3(91.9f,0,1.355f);
        venue.rotation=Quaternion.Euler(0,-Atan2(2.43f,16.5f)*Rad2Deg,0);
        var b=new Facade(venue);
        var lacquer=Finish("Aubergine",new Color(.14f,.075f,.125f),.48f);
        var glass=Finish("FoyerGlass",new Color(.105f,.134f,.175f),.83f,.32f);
        var bronze=Finish("Bronze",new Color(.37f,.245f,.16f),.47f,.42f);
        var steel=Finish("Inox",new Color(.7f,.73f,.77f),.49f,.65f);
        var gold=Finish("Brass",new Color(.94f,.73f,.35f),.41f,.42f);
        var roof=Finish("Ivory",new Color(.92f,.9f,.83f));
        var terracotta=Finish("Tile",new Color(.68f,.335f,.25f),.22f);
        var logo=Finish("Wordmark",Color.white,0,0,"HouseLogo.png");
        var stage=Finish("Stage",Color.white,0,0,"Stage.jpg");
        var act=Finish("Act",Color.white,0,0,"Act.jpg");
        var stone=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/SalouPort/M_TerraceTiles.mat");
        var concrete=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/SalouPort/M_NauticConcrete.mat");
        const float entry=0;
        const float top=4.37f;
        const float front=2.05f;
        // Stepped entry, three parallel lanes divided by four stainless handrails.
        const int steps=15;
        const float rise=2.7f/steps,run=.33f;
        for(int i=0;i<steps;i++) {
            float y=top-rise*(i+1),z=front+run*(i+.5f);
            b.Box(stone,entry,(y+1.43f)*.5f,z,8.35f,y-1.43f,run,true);
            b.Box(roof,entry,y-.023f,z+run*.5f+.009f,8.37f,.046f,.024f);
            foreach(float lane in new[]{-2.7f,0,2.7f})
                b.Rod(gold,new Vector3(entry+lane,y-.112f,z+.155f),new Vector3(entry+lane,y-.112f,z+.169f),.063f);
        }
        foreach(float x in new[]{entry-4.07f,entry-1.355f,entry+1.355f,entry+4.07f}) {
            var start=new Vector3(x,top,front-.05f);
            var end=start+new Vector3(0,-rise*steps,run*steps);
            foreach(float h in new[]{.38f,.675f,.975f}) {
                var offset=Vector3.up*h;
                b.Rod(steel,start+offset,end+offset,h>.9f?.057f:.026f);
            }
            for(int j=0;j<=5;j++) {
                var p=Vector3.Lerp(start,end,j/5f);
                b.Rod(steel,p-Vector3.up*.03f,p+Vector3.up*.975f,.055f);
            }
        }
        // Close off the exposed sides of the stone stair with stepped stringers.
        foreach(int s in new[]{-1,1}) {
            for(int i=0;i<steps-1;i++){
                float h=2.7f-rise*(i+1);
                b.Box(concrete,entry+s*4.12f,1.67f+h*.5f-.085f,front+run*(i+.5f),.106f,h-.17f,run);
            }
        }

        var building=GameObject.Find("Salou_Building_120273089");
        if(building && building.TryGetComponent<MeshRenderer>(out var shell)) {
            var slots=shell.sharedMaterials;
            for(int i=0;i<slots.Length;i++) slots[i]=i==0?terracotta:concrete;
            shell.sharedMaterials=slots;
        }
        // Promenade transition, the stone podium and parapets of the theatre foyer.
        b.Box(stone,0,1.56f,6.70f,9.3f,.21f,2.4f,true);
        b.Box(concrete,0,2.81f,1.02f,16.56f,2.72f,2.04f,true);
        b.Box(stone,0,4.27f,1.025f,16.6f,.2f,2.05f,true);
        b.Box(lacquer,0,6.28f,.085f,16.58f,3.82f,.16f,true);
        for(int i=-4;i<=4;i++) {
            float x=i*1.806f;
            b.Box(glass,x,5.78f,.193f,1.77f,2.79f,.042f);
            b.Box(bronze,x,4.453f,.235f,1.78f,.106f,.05f);
            if(Abs(i)>1) continue;
            b.Box(lacquer,x,5.71f,.238f,.042f,2.57f,.055f);
            foreach(int s in new[]{-1,1}) {
                float hx=x+.128f*s;
                b.Rod(gold,new Vector3(hx,5.3f,.334f),new Vector3(hx,5.9f,.334f),.036f);
                foreach(float h in new[]{5.3f,5.9f}) b.Rod(gold,new Vector3(hx,h,.212f),new Vector3(hx,h,.334f),.032f);
            }
        }
        foreach(int s in new[]{-1,1}) {
            // Dark side pylons with the venue's gold scrollwork.
            b.Box(lacquer,s*6.81f,6.255f,.37f,2.86f,3.77f,.66f);
            b.Face(logo,s*6.81f,7.23f,.714f,2.64f,1.083f);
            b.Face(logo,s*2.08f,7.49f,.25f,2.48f,1.017f);
            for(int i=0;i<4;i++) {
                float x=s*(4.1f+i*1.37f);
                b.Rod(steel,new Vector3(x,top,2.0f),new Vector3(x,top+.975f,2f),.049f);
            }
            foreach(float h in new[]{.38f,.675f,.975f})
                b.Rod(steel,new Vector3(4.1f*s,top+h,2f),new Vector3(8.21f*s,top+h,2f),h>.9f?.057f:.026f);
            // Slender satin metal columns and framed publicity panels behind them.
            b.Box(steel,2.94f*s,6.084f,1.8f,.164f,3.43f,.164f);
            for(int i=0;i<2;i++) {
                float px=(3.45f+1.03f*i)*s;
                b.Box(bronze,px,5.47f,.27f,.989f,1.46f,.082f);
                b.Face(i==0?stage:act,px,5.47f,.322f,.914f,1.37f);
            }
        }
        // Gridded underside, cream soffits and recessed warm downlights.
        b.Box(bronze,0,7.97f,2.22f,12.76f,.27f,4.34f);
        for(int i=0;i<12;i++)
            for(int j=0;j<5;j++)
                b.Box(roof,(i-5.5f)*1.055f,7.81f,.5f+j*.854f,1.01f,.066f,.809f);
        for(int i=0;i<14;i++) {
            float x=(i-6.5f)*.92f;
            b.Rod(gold,new Vector3(x,7.75f,4.195f),new Vector3(x,7.78f,4.195f),.138f);
        }
        // Folded textile valance below the central bay.
        b.Box(lacquer,0,7.702f,4.27f,5.13f,.24f,.105f);
        for(int i=0;i<54;i++)
            b.Box(roof,(i-26.5f)*.091f,7.37f,4.26f+(i%2)*.037f,.092f,.48f,.063f);

        // Eastern storefront shares the same OSM alignment. Leave the west projection
        // and its angled front untouched, as the orthophoto gives no clear elevation there.
        b.Box(roof,14.01f,7.71f,.27f,11.38f,.78f,.57f);
        b.Box(lacquer,14.01f,4.48f,.155f,11.38f,5.64f,.296f);
        for(int i=0;i<7;i++) {
            float x=9.16f+i*1.615f;
            b.Box(glass,x,3.028f,.334f,1.557f,2.61f,.046f);
            b.Box(glass,x,5.96f,.334f,1.557f,2.53f,.046f);
        }
        b.Box(bronze,14.01f,4.5f,.422f,11.37f,.14f,.38f);
        b.Build();
    }
}

