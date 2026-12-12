using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;

// La Terrassa. Geometry is generated in port coordinates, in metres.
public static class SalouTerrace
{
    const string Dir="Assets/SalouDetail/";
    const float Y=1.74f;
    const int Stone=0, Steel=1, Frame=2, Linen=3, Seat=4, Cloth=5, Rim=6, Water=7, Glass=8, Glow=9, Contact=10;
    static Vector3 Point(float x,float z)=>new Vector3(x,Y,z);
    static Vector3 U(float h)=>Vector3.up*h;
    static Vector3 D(float a)=>new Vector3(Cos(a),0,Sin(a));
    static Material Port(string id)=>AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/SalouPort/M_"+id+".mat");

    sealed class Model
    {
        readonly List<Vector3> v=new();
        readonly List<int>[] f={new(),new(),new(),new(),new(),new(),new(),new(),new(),new(),new()};
        readonly Dictionary<int,Vector2> uv=new();
        public void ContactPatch(Vector3 p,float radius)
        {
            var x=Vector3.right*radius;var z=Vector3.forward*radius;
            p+=U(.004f);
            int k=v.Count;
            Quad(Contact,p-x-z,p-x+z,p+x+z,p+x-z);
            uv[k]=new Vector2(-1,-1);uv[k+1]=new Vector2(-1,1);
            uv[k+2]=new Vector2(1,1);uv[k+3]=new Vector2(1,-1);
        }
        public void Pane(Vector3 a,Vector3 b,int index)
        {
            int k=v.Count;
            Quad(Glass,a,a+U(2.29f),b+U(2.29f),b);
            float left=(index%5)*.2f;
            uv[k]=new Vector2(left,0);uv[k+1]=new Vector2(left,1);
            uv[k+2]=new Vector2(left+.2f,1);uv[k+3]=new Vector2(left+.2f,0);
        }
        public void Quad(int m,Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            int k=v.Count;
            v.AddRange(new[]{a,b,c,d});
            f[m].AddRange(new[]{k,k+1,k+2,k,k+2,k+3});
        }
        public void Tri(int m,Vector3 a,Vector3 b,Vector3 c)
        {
            int k=v.Count;
            v.AddRange(new[]{a,b,c});
            f[m].AddRange(new[]{k,k+1,k+2});
        }
        public void Rod(int m,Vector3 a,Vector3 b,float r,int sides=8)
        {
            var n=(b-a).normalized;
            var u=Vector3.Cross(n,Abs(n.y)>.96f?Vector3.right:Vector3.up).normalized*r;
            var w=Vector3.Cross(n,u);
            Vector3 V(float t)=>u*Cos(t*2*PI/sides)+w*Sin(t*2*PI/sides);
            for(int i=0;i<sides;i++){
                var p=V(i);var q=V(i+1);
                Quad(m,a+p,a+q,b+q,b+p);
                Tri(m,b,b+p,b+q);
            }
        }
        public void Slab(int m,Vector3 a,Vector3 x,Vector3 z,float height)
        {
            if(Vector3.Cross(x,z).y<0)z=-z;
            var h=U(height);
            var p=new[]{a-x-z,a+x-z,a+x+z,a-x+z};
            Quad(m,p[0]+h,p[1]+h,p[2]+h,p[3]+h);
            Quad(m,p[3],p[2],p[1],p[0]);
            for(int i=0;i<4;i++){var l=p[i];var r=p[(i+1)%4];Quad(m,l,r,r+h,l+h);}
        }
        public void Build(Transform parent)
        {
            const string path=Dir+"Terrassa.asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!mesh){mesh=new Mesh{name="Terrassa"};AssetDatabase.CreateAsset(mesh,path);}
            mesh.Clear();
            mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v);
            var coords=new Vector2[v.Count];
            foreach(var pair in uv)coords[pair.Key]=pair.Value;
            mesh.SetUVs(0,coords);
            mesh.subMeshCount=f.Length;
            for(int i=0;i<f.Length;i++)mesh.SetTriangles(f[i],i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            var obj=new GameObject("La Terrassa - menjador i piscina");
            obj.transform.SetParent(parent,false);
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            var glazing=SalouFinish.Surface("TerrassaDoors",Color.white,.58f,.18f);
            glazing.mainTexture=Port("ClubNautic_PanoramicGlass").mainTexture;
            var glow=SalouFinish.Surface("TerrassaLight",new Color(1,.86f,.58f));
            glow.EnableKeyword("_EMISSION");
            glow.SetColor("_EmissionColor",new Color(2.1f,1.26f,.58f));
            var contact=AssetDatabase.LoadAssetAtPath<Material>(Dir+"TerrassaContact.mat");
            if(!contact){
                contact=new Material(Shader.Find("Salou/TerrassaContact"));
                AssetDatabase.CreateAsset(contact,Dir+"TerrassaContact.mat");
            }
            obj.AddComponent<MeshRenderer>().sharedMaterials=new[]{
                SalouFinish.Surface("TerrassaCaliza",new Color(.83f,.81f,.74f)),
                SalouFinish.Surface("TerrassaInox",new Color(.72f,.76f,.81f),.59f,.69f),
                SalouFinish.Surface("TerrassaIron",new Color(.11f,.15f,.17f),.32f,.22f),
                SalouFinish.Surface("TerrassaChina",new Color(.97f,.965f,.935f),.36f),
                SalouFinish.Surface("TerrassaWeave",new Color(.47f,.37f,.265f),.14f),
                SalouFinish.Surface("TerrassaAwning",new Color(.92f,.895f,.8f),.12f),
                SalouFinish.Surface("TerrassaTile",new Color(.15f,.49f,.59f),.52f),
                Port("PoolWaterTurquoise"),glazing,glow,contact};
        }
    }

    static void Dining(Model g,Vector3 center,bool shade)
    {
        g.ContactPatch(center,1.32f);
        g.Rod(Frame,center,center+U(.032f),.29f,20);
        g.Rod(Frame,center+U(.03f),center+U(.73f),.052f);
        g.Slab(Frame,center+U(.704f),Vector3.right*.45f,Vector3.forward*.45f,.027f);
        g.Slab(Linen,center+U(.731f),Vector3.right*.47f,Vector3.forward*.47f,.035f);
        for(int i=0;i<4;i++)
        {
            var dir=D(i*PI*.5f);
            var across=Vector3.Cross(dir,Vector3.up);
            var seat=center+dir*.706f;
            g.ContactPatch(seat,.48f);
            for(int s=-1;s<=1;s+=2)
            {
                var back=seat+across*(s*.21f)+dir*.196f;
                var front=back-dir*.382f;
                g.ContactPatch(front-dir*.036f,.105f);
                g.ContactPatch(back+dir*.036f,.105f);
                g.Rod(Steel,front-dir*.036f,front+U(.443f),.014f);
                g.Rod(Steel,back+dir*.036f,back+U(.44f),.014f);
                g.Rod(Steel,back+U(.44f),back+dir*.061f+U(.86f),.015f);
                g.Rod(Steel,front+U(.42f),back+U(.42f),.016f);
            }
            for(int j=0;j<5;j++)
            {
                g.Slab(Seat,seat+dir*((j-2)*.083f)+U(.441f),across*.216f,dir*.037f,.023f);
                g.Slab(Seat,seat+dir*(.224f+j*.008f)+U(.589f+j*.057f),across*.21f,dir*.01f,.048f);
            }
            g.Rod(Steel,seat+dir*.257f+U(.86f)-across*.21f,seat+dir*.257f+U(.86f)+across*.21f,.016f);
            var plate=center+dir*.317f+U(.766f);
            g.Rod(Stone,plate,plate+U(.014f),.114f,16);
            g.Rod(Linen,plate+U(.014f),plate+U(.018f),.099f,16);
            g.Slab(Rim,plate+across*.165f,dir*.085f,across*.036f,.009f);
            foreach(float offset in new[]{-.138f,.134f})
                g.Slab(Steel,plate+across*offset,dir*.09f,across*.006f,.006f);
            var cup=plate-dir*.168f-across*.064f;
            g.Rod(Linen,cup,cup+U(.081f),.036f,12);
            g.Rod(Seat,cup+U(.081f),cup+U(.082f),.029f,12);
            g.Rod(Linen,cup+U(.052f),cup+U(.052f)+across*.05f,.009f);
        }
        if(!shade)return;
        g.Rod(Steel,center+U(.765f),center+U(2.94f),.03f);
        var peak=center+U(2.94f);
        Vector3 Edge(int i){
            var dir=D(PI*.25f*i);
            return center+U(2.39f)+(dir*1.41f/Max(Abs(dir.x),Abs(dir.z)));
        }
        for(int j=0;j<8;j++){
            var a=Edge(j);var b=Edge(j+1);
            var spine=Vector3.Lerp(peak,a,.55f)-U(.06f);
            var next=Vector3.Lerp(peak,b,.55f)-U(.06f);
            g.Tri(Cloth,peak,next,spine);
            g.Quad(Cloth,spine,next,b,a);
            g.Quad(Cloth,a,b,b-U(.11f),a-U(.11f));
            g.Rod(Steel,peak-U(.02f),spine-U(.015f),.012f,6);
            g.Rod(Steel,spine-U(.015f),a-U(.015f),.012f,6);
            g.Rod(Rim,a-U(.083f),b-U(.083f),.012f,6);
            g.Rod(Linen,a-U(.106f),b-U(.106f),.008f,5);
        }
        g.Rod(Frame,peak,peak+U(.062f),.048f);
    }

    // Trace only the two exterior arcs. Their endpoints coincide at the actual
    // circle intersections, so neither the coping nor the water overlaps.
    static void Pool(Model g)
    {
        var center=Orcos4.Environment.TerrassaPools.Main;
        var lobe=Orcos4.Environment.TerrassaPools.Lobe;
        Vector3 main=Point(center.x,center.y),small=Point(lobe.x,lobe.y);
        float distance=Vector3.Distance(main,small);
        const float radius=Orcos4.Environment.TerrassaPools.Radius,minor=Orcos4.Environment.TerrassaPools.LobeRadius;
        var axis=(small-main)/distance;
        var chord=main+axis*((radius*radius-minor*minor+distance*distance)/(2*distance));
        void Arc(Vector3 center,Vector3 other,float r,float r2,int count)
        {
            float angle=Atan2(other.z-center.z,other.x-center.x);
            Vector3 Curve(float t,float offset)
            {
                float a=r+offset,b=r2+offset;
                float beta=Acos(Clamp((a*a+distance*distance-b*b)/(2*a*distance),-1f,1f));
                return center+D(angle+Lerp(beta,2*PI-beta,t))*a;
            }
            for(int i=0;i<count;i++)
            {
                float t=i/(float)count,u=(i+1f)/count;
                var a=Curve(t,0);var b=Curve(u,0);
                var c=Curve(u,.37f);var d=Curve(t,.37f);
                g.Tri(Water,chord+U(.048f),b+U(.048f),a+U(.048f));
                g.Quad(Rim,a,b,b+U(.103f),a+U(.103f));
                g.Quad(Stone,c,d,d+U(.095f),c+U(.095f));
                g.Quad(Stone,a+U(.103f),b+U(.103f),c+U(.095f),d+U(.095f));
                var gap=(b-a).normalized*.005f;
                g.Quad(Seat,a+U(.105f),a+gap+U(.105f),d+gap+U(.097f),d+U(.097f));
            }
        }
        Arc(main,small,radius,minor,88);
        Arc(small,main,minor,radius,30);
        // Twin bent steel grab rails set in the deck, on the original NW side.
        var normal=D(2.42f);
        var tangent=Vector3.Cross(normal,Vector3.up);
        var origin=main+normal*(radius+.09f);
        for(int s=-1;s<=1;s+=2)
        {
            var p=origin+tangent*(s*.32f);
            g.Rod(Steel,p+normal*.235f+U(.101f),p+normal*.235f+U(.129f),.078f);
            g.Rod(Steel,p+normal*.235f+U(.12f),p+normal*.235f+U(.68f),.025f);
            Vector3 Bend(int j)=>p+normal*(.235f*Cos(PI*j/12))+U(.68f+.235f*Sin(PI*j/12));
            for(int j=0;j<12;j++)g.Rod(Steel,Bend(j),Bend(j+1),.025f);
            g.Rod(Steel,Bend(12),p-normal*.235f,.025f);
        }
        // Replace the straight rail that used to cut through the small lobe.
        Vector3 last=default;
        for(int i=0;i<=4;i++)
        {
            var p=main+D((-161+15*i)*Deg2Rad)*6.82f;
            g.Rod(Steel,p,p+U(.037f),.117f);
            g.Rod(Steel,p+U(.037f),p+U(.83f),.024f);
            if(i>0){
                Vector3 Rope(float t)=>Vector3.Lerp(last,p,t)+U(.77f-.13f*Sin(PI*t));
                for(int j=0;j<10;j++)g.Rod(Linen,Rope(j*.1f),Rope((j+1)*.1f),.014f,5);
            }
            last=p;
        }
    }

    static void Entry(Model g,Transform terrace)
    {
        var sign=terrace.Find("La_Terrassa_Restaurant_Entrance");
        if(sign)
        {
            // Complete the visible ends of the slatted mahogany panel.
            var p=sign.position;
            for(int i=0;i<18;i++)
                g.Slab(Frame,p+U(.105f+.166f*i)+Vector3.right*.164f,Vector3.right*.004f,Vector3.forward*2.39f,.009f);
            g.Slab(Frame,new Vector3(p.x,1.465f,p.z),Vector3.right*.168f,Vector3.forward*2.4f,.305f);
        }
        var steps=terrace.Find("Terrace_East_Lateral_Steps");
        if(!steps)return;
        // The original top slab intersected the curb. Join all three treads.
        var low=steps.Find("LateralStep_Lower");
        var high=steps.Find("LateralStep_Upper");
        low.position=new Vector3(20.955f,1.522f,-39.15f);
        low.localScale=new Vector3(.84f,.124f,5.9f);
        high.position=new Vector3(20.0175f,1.576f,-39.15f);
        high.localScale=new Vector3(1.035f,.226f,5.9f);
        foreach(var step in new[]{low,high})
        {
            step.GetComponent<Renderer>().sharedMaterial=Port("TerraceTiles");
            var edge=step.position+U(step.localScale.y*.5f+.002f)+Vector3.right*(step.localScale.x*.5f-.048f);
            g.Slab(Frame,edge,Vector3.right*.014f,Vector3.forward*2.9f,.004f);
        }
    }

    // Each bay follows one of the 48 existing wall facets.
    static void Veranda(Model g)
    {
        var origin=Point(-3.7f,-11f);
        for(int i=-5;i<5;i++)
        {
            float step=PI/24;
            var outwards=D(-PI/2+(i+.5f)*step);
            var side=Vector3.Cross(outwards,Vector3.up);
            var mid=origin+outwards*(23.25f*Cos(step*.5f)+.036f);
            float width=23.25f*Sin(step*.5f);
            var a=mid-side*width;var b=mid+side*width;
            g.Pane(a+U(.075f),b+U(.075f),i+5);
            g.Slab(Frame,mid,side*width,outwards*.046f,.075f);
            g.Slab(Frame,mid+U(2.36f),side*width,outwards*.055f,.09f);
            foreach(float x in new[]{-width,0f,width})
                g.Slab(Frame,mid+side*x+outwards*.03f,side*.025f,outwards*.045f,2.38f);
            if(i%2==0){
                for(int s=-1;s<=1;s+=2){
                    var h=mid+side*(s*.095f)+outwards*.115f;
                    g.Rod(Steel,h+U(.83f),h+U(1.34f),.013f);
                    foreach(float y in new[]{.84f,1.33f})g.Rod(Steel,h+U(y)-outwards*.115f,h+U(y),.011f);
                }
            }else{
                for(int j=0;j<5;j++)
                    g.Slab(Seat,a+side*(.06f+j*.106f)+outwards*.075f,side*.031f,outwards*.069f,2.42f);
            }
            // Mitred eaves and an inset warm strip beneath the fascia.
            var c=origin+(b-origin)*1.034f;var d=origin+(a-origin)*1.034f;
            g.Quad(Seat,a+U(2.42f),b+U(2.42f),c+U(2.42f),d+U(2.42f));
            g.Quad(Frame,d+U(2.42f),c+U(2.42f),c+U(2.51f),d+U(2.51f));
            g.Quad(Stone,d+U(2.51f),c+U(2.51f),b+U(2.51f),a+U(2.51f));
            g.Slab(Glow,mid+outwards*.63f+U(2.406f),side*1.41f,outwards*.019f,.014f);
        }
    }

    static void Canopy(Model g,Vector3 center)
    {
        // Tensioned canvas between pairs of timber beams.
        for(int bay=0;bay<4;bay++)
        {
            var p=center+Vector3.forward*((bay-1.5f)*3.375f);
            Vector3 Fold(int j)=>p+Vector3.forward*((j/24f-.5f)*3.18f)+U(3.02f-.16f*Abs(Sin(PI*j/6)));
            var span=Vector3.right*1.9f;
            for(int j=0;j<24;j++){
                var a=Fold(j);var b=Fold(j+1);
                g.Quad(Cloth,a-span,b-span,b+span,a+span);
                if(j%6==0)g.Rod(Frame,a-span,a+span,.017f,6);
            }
            var lamp=p+U(2.48f);
            g.Rod(Frame,lamp+U(.19f),p+U(3.08f),.009f);
            g.Rod(Glow,lamp-U(.044f),lamp+U(.045f),.085f,12);
            for(int i=0;i<20;i++){
                var dir=D(PI*i/10);
                g.Rod(Seat,lamp+dir*.185f,lamp+dir*.068f+U(.195f),.012f,5);
            }
            g.Rod(Frame,lamp+U(.18f),lamp+U(.207f),.077f,16);
        }
    }

    [MenuItem("Orcos 4/Rebuild La Terrassa")]
    public static void Rebuild()
    {
        var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if(Application.isPlaying || scene.name!="PortDeSalou")return;
        var root=GameObject.Find("Salou • Detall").transform;
        foreach(string label in new[]{"La Terrassa - menjador i piscina","La Terrassa - taules"}){
            var t=root.Find(label);
            if(t)Object.DestroyImmediate(t.gameObject);
        }
        Apply(root);
        PortVisibilitySetup.Apply();
        AssetDatabase.SaveAssets();
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
    }

    public static void Apply(Transform root)
    {
        var old=GameObject.Find("Terraza_Del_Nautic");
        if(!old)return;
        var terrace=old.transform;
        var g=new Model();
        foreach(Transform t in terrace)
        {
            if(t.name.StartsWith("Terrace_CafeTable_") || t.name=="Terrassa_Round_Swimming_Pool" ||
               t.name=="Terrassa_Toddler_Pool_Lobe")
            {
                // Keep original authoring transforms available to the other passes.
                foreach(var r in t.GetComponentsInChildren<Renderer>())r.enabled=false;
                foreach(var c in t.GetComponentsInChildren<Collider>())c.enabled=false;
            }
        }
        var pergola=terrace.Find("Terrace_West_Shade_Pergola");
        if(pergola){
            pergola.position=Point(-15.06f,-43.75f);
            Canopy(g,pergola.position);
            foreach(Transform child in pergola)
                if(child.name.StartsWith("Post_"))g.ContactPatch(Point(child.position.x,child.position.z),.43f);
            pergola.localScale=new Vector3(1,1,.824f);
            // Reinforce the timber rhythm with narrow intermediate shade battens.
            for(int i=0;i<18;i++){
                var p=pergola.position+U(3.295f)+Vector3.forward*((i-8.5f)*.78f);
                g.Slab(Seat,p,Vector3.right*2.47f,Vector3.forward*.042f,.08f);
            }
        }
        var floor=Port("TerraceTiles");
        foreach(string key in new[]{"_BaseMap","_MainTex","_BumpMap","_OcclusionMap"})
            if(floor.HasProperty(key))floor.SetTextureScale(key,new Vector2(7.6f,3.88f));
        EditorUtility.SetDirty(floor);
        var water=Port("PoolWaterTurquoise");
        water.shader=Shader.Find("Salou/TerrassaPool");
        Veranda(g);
        var kids=terrace.Find("Terrassa_Kids_Pool");
        if(kids){
            var surface=kids.Find("KidsPool_Water");
            surface.localPosition=U(.097f);
            surface.localScale=new Vector3(5.8f,.008f,2.6f);
            var rim=kids.Find("KidsPool_Rim");
            rim.localPosition=U(.042f);
            rim.localScale=new Vector3(6.32f,.084f,3.12f);
            for(int s=-1;s<=1;s+=2){
                g.Slab(Stone,kids.position+Vector3.right*(3.03f*s),Vector3.forward*1.56f,Vector3.right*.13f,.145f);
                g.Slab(Stone,kids.position+Vector3.forward*(1.43f*s),Vector3.forward*.13f,Vector3.right*2.9f,.145f);
            }
        }
        EditorUtility.SetDirty(water);
        Pool(g);
        Entry(g,terrace);
        var seats=new GameObject("La Terrassa - taules").transform;
        seats.SetParent(root,false);
        void Table(Vector3 p,bool shade)
        {
            Dining(g,p,shade);
            var block=seats.gameObject.AddComponent<BoxCollider>();
            block.center=seats.InverseTransformPoint(p+U(.395f));
            block.size=new Vector3(1.49f,.79f,1.49f);
        }
        for(int row=0;row<3;row++)
        for(int col=0;col<3;col++)
        {
            if(row==1 && col>0)continue; // Reserve the rift and approach.
            Table(Point(-8.2f+3.45f*col,-37.45f-3.95f*row),(row==0 && col==0)||(row==2 && col!=1));
        }
        if(pergola)
            for(int i=0;i<4;i++)
                Table(pergola.position+Vector3.forward*((i-1.5f)*3.375f),false);
        g.Build(root);
    }
}
