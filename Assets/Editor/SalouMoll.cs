using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;

// Local coordinates in metres. Only walking surfaces and obstacles have physics.
public static class SalouMoll
{
    const string Dir="Assets/SalouDetail/";
    static Material Port(string key)=>AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/SalouPort/M_"+key+".mat");
    static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);

    sealed class Kit
    {
        public readonly Transform root;
        readonly Dictionary<Material,List<CombineInstance>> groups=new();
        readonly Mesh cube=Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        public readonly Material wood=Port("PergolaWood"), deck=Port("PontoonWood"), metal=Port("BrushedMetal"),
            dark=Port("DarkMetal"), white=Port("ParkingWhite"), blue=Port("PortSignBlue"),
            yellow=Port("ParkingYellow"), stone=Port("NauticConcrete"), canvas=SalouFinish.Surface("MollCanvas",new Color(.92f,.9f,.83f));
        public Kit(Transform parent,string name,Transform origin=null){
            root=new GameObject(name).transform;
            root.SetParent(parent,false);
            if(origin)root.SetPositionAndRotation(origin.position,origin.rotation);
        }
        public void Box(Material m,Vector3 c,Vector3 size,bool solid=false,float yaw=0){
            Add(m,c,size,Quaternion.Euler(0,yaw,0));
            if(!solid)return;
            var col=root.gameObject.AddComponent<BoxCollider>();
            col.center=c;col.size=size;
        }
        void Add(Material m,Vector3 p,Vector3 size,Quaternion rotation){
            if(!groups.TryGetValue(m,out var list))groups.Add(m,list=new());
            list.Add(new CombineInstance{mesh=cube,transform=Matrix4x4.TRS(p,rotation,size)});
        }
        public void Line(Material m,Vector3 a,Vector3 b,float w,float h){
            Add(m,(a+b)*.5f,P(w,h,(b-a).magnitude),Quaternion.LookRotation(b-a));
        }
        public void Finish(){
            foreach(var pair in groups){
                string id=root.name+"_"+pair.Key.name;
                string path=Dir+id+".asset";
                var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(!mesh){mesh=new Mesh{name=id};AssetDatabase.CreateAsset(mesh,path);}
                mesh.Clear();
                mesh.CombineMeshes(pair.Value.ToArray());
                if(pair.Key.name=="TerrassaDoors"){
                    var uv=mesh.uv;var points=mesh.vertices;
                    for(int i=0;i<points.Length;i++)uv[i]=new Vector2((points[i].z-11.085f)/10.15f,(points[i].y-1.56f)/2.42f);
                    mesh.uv=uv;
                }
                EditorUtility.SetDirty(mesh);
                var go=new GameObject(id);
                go.transform.SetParent(root,false);
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial=pair.Key;
            }
        }
    }

    static void Kiosk(Transform parent)
    {
        var cabin=GameObject.Find("Oficina_Jet_Ski_Tours").transform;
        var k=new Kit(parent,"JST",cabin);
        cabin.Find("Open_EntryDoor").gameObject.SetActive(false);
        var sea=SalouFinish.Surface("JSTFrame",new Color(.025f,.44f,.65f),.51f,.28f);
        foreach(Transform t in cabin)
            if(t.name.StartsWith("Frame_"))t.GetComponent<Renderer>().sharedMaterial=sea;
        // Match the projected artwork on the existing panel, including both jambs.
        foreach(float x in new[]{-4.02f,-2.46f,2.69f,3.98f})
            k.Box(k.white,P(x,1.52f,-2.114f),P(.056f,2.51f,.075f));
        foreach(float x in new[]{-2.61f,2.84f}){
            k.Box(k.dark,P(x,1.38f,-2.14f),P(.046f,.21f,.048f));
            k.Box(k.metal,P(x+.061f,1.45f,-2.19f),P(.16f,.027f,.073f));
        }
        for(int i=0;i<7;i++)k.Box(k.white,P(.43f+.191f*i,1.86f,-2.137f),P(.026f,1.32f,.035f));
        k.Box(k.white,P(1,1.2f,-2.24f),P(1.59f,.085f,.43f));
        k.Box(k.metal,P(1,1.93f,-2.16f),P(1.43f,.026f,.034f));
        k.Box(sea,P(0,3.26f,0),P(8.9f,.09f,4.42f));
        for(int i=0;i<32;i++)
            k.Box(k.white,P(-4.22f+i*.273f,3.33f,0),P(.053f,.058f,4.19f));
        foreach(int s in new[]{-1,1}){
            for(int i=0;i<20;i++)
                k.Box(k.canvas,P(s*4.265f,1.63f,-1.84f+i*.193f),P(.039f,2.7f,.042f));
            k.Box(k.dark,P(4.3f*s,2.08f,0),P(.06f,.78f,1.64f));
            for(int i=0;i<8;i++)k.Box(k.white,P(4.35f*s,1.75f+i*.093f,0),P(.111f,.035f,1.58f));
        }
        for(int i=0;i<18;i++){
            var mat=i%2==0?sea:k.canvas;
            float x=-4.08f+.48f*i;
            k.Line(mat,P(x,3.09f,-2.1f),P(x,2.79f,-3.46f),.48f,.039f);
            k.Box(mat,P(x,2.716f,-3.45f),P(.48f,.15f,.031f));
        }
        foreach(float x in new[]{-4.21f,-.21f,4.21f})
            k.Line(k.metal,P(x,2.31f,-2.1f),P(x,2.77f,-3.43f),.037f,.045f);
        k.Box(k.dark,P(3.35f,.036f,-2.54f),P(1.32f,.07f,.88f),true);
        var rack=cabin.Find("LifeVest_Rack");
        rack.localPosition=P(-5.07f,.015f,-2.07f);
        for(int i=0;i<5;i++){
            var vest=rack.Find("LifeVest_"+(i+1));
            vest.localScale=P(.17f,.56f,.395f);
            var p=vest.position;
            var c=cabin.InverseTransformPoint(p);
            for(int j=0;j<2;j++)k.Box(k.dark,c+P(0,-.17f+j*.14f,0),P(.184f,.043f,.407f));
            k.Box(k.metal,c+P(0,.324f,0),P(.024f,.11f,.028f));
        }
        k.Finish();
    }

    static void Walk(Transform parent)
    {
        var k=new Kit(parent,"MollPonent");
        Vector3[] path={P(-41.5f,1.51f,-64.5f),P(-47,1.51f,-80),P(-53.5f,1.51f,-100),P(-58.5f,1.51f,-116.5f)};
        for(int i=0;i<3;i++){
            var a=path[i];var b=path[i+1];
            var side=Vector3.Cross((b-a).normalized,Vector3.up);
            k.Line(k.wood,a+side*1.83f,b+side*1.83f,.14f,.08f);
            k.Line(k.stone,a-side*1.84f,b-side*1.84f,.12f,.09f);
            for(int j=1;j<=6;j++){
                var p=Vector3.Lerp(a,b,(j-.5f)/6)+side*1.75f;
                k.Box(k.dark,p+P(0,.1f,0),P(.18f,.2f,.18f));
                k.Box(k.metal,p+P(0,.24f,0),P(.24f,.09f,.24f));
            }
        }
        // Three open bays opposite the moorings. The central 3 m stay clear.
        var axis=(path[2]-path[1]).normalized;
        var across=Vector3.Cross(axis,Vector3.up);
        var origin=path[1]+axis*3;
        Vector3 At(float x,float y,float z)=>origin+across*x+axis*z+Vector3.up*y;
        foreach(int s in new[]{-1,1}){
            k.Line(k.wood,At(s*1.59f,2.7f,-.21f),At(s*1.59f,2.7f,9.81f),.15f,.2f);
            for(int j=0;j<=3;j++){
                var p=At(s*1.59f,0,j*3.2f);
                k.Box(k.wood,p+Vector3.up*1.33f,P(.15f,2.66f,.15f),true);
                k.Box(k.metal,p+Vector3.up*.116f,P(.17f,.23f,.17f));
                k.Line(k.wood,p+Vector3.up*2.18f,p+Vector3.up*2.66f-across*s*.53f,.09f,.1f);
            }
        }
        for(int i=0;i<=24;i++)
            k.Line(k.wood,At(-1.89f,2.86f,i*.4f),At(1.89f,2.86f,i*.4f),.099f,.15f);
        for(int j=0;j<3;j++)
        for(int i=0;i<8;i++){
            Vector3 Fold(int n)=>At(0,2.64f-.17f*Sin(PI*n/8),j*3.2f+.07f+n*.3825f);
            k.Line(k.canvas,Fold(i),Fold(i+1),2.88f,.022f);
        }
        var panel=GameObject.CreatePrimitive(PrimitiveType.Quad);
        panel.name="Rent a Boat";panel.transform.SetParent(k.root,false);
        Object.DestroyImmediate(panel.GetComponent<Collider>());
        panel.transform.SetPositionAndRotation(At(0,2.77f,-.245f),Quaternion.LookRotation(axis));
        panel.transform.localScale=P(2.91f,.79f,1);
        panel.GetComponent<Renderer>().sharedMaterial=Port("RentABoatPainted");
        k.Finish();
    }

    static void Landing(Transform parent)
    {
        var f=GameObject.Find("WestSpur_Aligned_Frame").transform;
        var k=new Kit(parent,"BasePonent",f);
        for(int i=25;i<=29;i++)f.Find("Spur_Boulder_"+i).gameObject.SetActive(false);
        k.Box(k.stone,P(7.85f,.065f,3.8f),P(4.4f,.13f,3.41f),true);
        var turf=f.Find("Spur_Artificial_Turf");
        turf.GetComponent<Renderer>().sharedMaterial=SalouFinish.Surface("MollTurf",new Color(.19f,.36f,.235f));
        turf.localScale=P(28,.14f,4.8f);turf.localPosition=P(0,.08f,-.3f);
        f.Find("Spur_Timber_Edge").gameObject.SetActive(false);
        for(int s=-1;s<=1;s+=2){
            float x=s<0?-4.41f:10.66f;
            float width=s<0?19.68f:7.18f;
            k.Box(k.deck,P(x,.115f,-3.39f),P(width,.152f,1.38f),true);
            for(int i=0;i<8;i++)k.Box(k.deck,P(x,.194f,-2.79f-i*.172f),P(width,.012f,.167f));
        }
        // The underlying quay projects up to 75 cm beyond the turf.
        k.Box(k.deck,P(6.25f,.074f,-3.09f),P(1.64f,.16f,.78f),true);
        // Fascia, piles and rub strips below the fixed boarding edge.
        for(int i=0;i<18;i++){
            float x=-13.62f+1.6f*i;
            if(x>5.2f&&x<7.3f)continue;
            k.Box(k.wood,P(x,-.75f,-3.93f),P(.19f,1.65f,.19f));
            k.Box(k.dark,P(x,-.73f,-4.06f),P(.21f,.78f,.11f));
        }
        foreach(float x in new[]{-4.41f,10.66f}){
            float len=x<0?19.68f:7.18f;
            k.Box(k.wood,P(x,-.1f,-4),P(len,.31f,.15f));
            k.Box(k.dark,P(x,-.11f,-4.085f),P(len,.072f,.036f));
        }
        for(int j=0;j<6;j++){
            float z=-3.6f-j*.24f,y=.154f-(j+1)*.197f;
            k.Box(k.deck,P(6.25f,y-.099f,z),P(1.64f,.198f,.241f),true);
            k.Box(k.metal,P(6.25f,y+.005f,z-.094f),P(1.62f,.012f,.042f));
        }
        foreach(float x in new[]{5.45f,7.05f}){
            foreach(int j in new[]{0,3,5})
                k.Box(k.metal,P(x,.398f-j*.197f,-3.6f-j*.24f),P(.05f,.91f,.05f),true);
            k.Line(k.metal,P(x,.959f,-3.48f),P(x,-.223f,-4.92f),.061f,.06f);
        }
        for(int i=0;i<7;i++){
            var t=f.Find("Lounge_Pouf_"+(i+1));
            var p=P(-7.38f+1.94f*i,.38f,.46f);
            t.localPosition=p;t.localScale=P(1.38f,.36f,.83f);
            k.Box(k.wood,p-Vector3.up*.205f,P(1.32f,.074f,.79f));
            k.Box(k.canvas,p+P(0,.32f,.34f),P(1.38f,.43f,.15f));
        }
        for(int s=-1;s<=1;s+=2){
            float x=11.8f*s,z=s<0?-1.54f:-1.64f;
            k.Box(k.dark,P(x,1.64f,z),P(2.98f,1.21f,.1f));
            k.Box(k.deck,P(x,1.05f,z-.18f),P(3.21f,.1f,.49f));
            for(int j=-1;j<=1;j++)k.Box(k.wood,P(x+j*1.48f,1.66f,z-.065f),P(.09f,1.25f,.11f));
        }
        k.Finish();
    }

    static void Office(Transform parent)
    {
        var k=new Kit(parent,"Oficines");
        k.Box(k.stone,P(9.18f,1.465f,27.5f),P(1.36f,.15f,32.98f),true);
        for(int i=0;i<16;i++){
            float z=12.1f+i*2.03f;
            k.Box(AssetDatabase.LoadAssetAtPath<Material>(Dir+"TerrassaDoors.mat"),P(8.53f,2.77f,z),P(.048f,2.42f,2.01f));
            k.Box(k.dark,P(8.574f,2.77f,z-1.003f),P(.091f,2.45f,.062f));
            k.Box(k.metal,P(8.568f,3.55f,z),P(.068f,.047f,2.03f));
            if(i%4==0)k.Box(k.canvas,P(8.67f,2.79f,z-.98f),P(.29f,2.58f,.33f));
            if(i==11||i==12)k.Box(k.metal,P(8.66f,2.6f,z+(i==11?.83f:-.83f)),P(.09f,.69f,.038f));
        }
        k.Box(k.canvas,P(9.19f,4.12f,27.5f),P(1.44f,.24f,33.11f));
        k.Box(k.blue,P(9.92f,4.08f,27.5f),P(.04f,.084f,33.11f));
        var sign=GameObject.CreatePrimitive(PrimitiveType.Quad);
        sign.name="CNS Entrada";sign.transform.SetParent(k.root,false);
        Object.DestroyImmediate(sign.GetComponent<Collider>());
        sign.transform.position=P(9.96f,4.39f,35.42f);
        sign.transform.rotation=Quaternion.Euler(0,-90,0);
        sign.transform.localScale=P(4.5f,1.22f,1);
        sign.GetComponent<Renderer>().sharedMaterial=Port("ClubNauticEntranceSign");
        // Angled parking on the office side, with the northern doors left open.
        var start=P(10.03f,1.502f,12.19f);
        var step=P(0,0,3.23f);var depth=P(4.23f,0,2.41f);
        k.Box(AssetDatabase.LoadAssetAtPath<Material>(Dir+"ParkingJaume.mat"),P(12.12f,1.454f,23.08f),P(4.55f,.066f,22.09f));
        k.Line(k.white,start,start+6*step,.098f,.007f);
        for(int i=0;i<=6;i++){
            var p=start+i*step;
            k.Line(k.white,p,p+depth,.099f,.008f);
            if(i==6)break;
            var stop=p+step*.5f+depth*.135f;
            k.Line(k.stone,stop+P(.35f,0,-.61f),stop+P(-.35f,0,.61f),.145f,.141f);
            if(i==1||i==4)continue;
            var car=Object.Instantiate(GameObject.Find("Parked_Car_"+(1+i%4)),parent);
            car.name="JaumeI_Visitant_Oficina_"+i;
            SalouAccess.Park(car.transform,p+step*.5f+depth*.51f,i%2==0?depth:-depth,1.49f);
        }
        k.Line(k.yellow,P(10,1.51f,32.2f),P(10,1.51f,41.6f),.12f,.006f);
        for(int i=0;i<5;i++)
            k.Box(k.white,P(11.45f,1.514f,34.06f+i*.73f),P(2.84f,.008f,.34f));
        k.Box(k.stone,P(15.05f,1.53f,41.74f),P(.75f,.2f,4.8f),true);
        k.Box(k.blue,P(15.05f,2.18f,40.5f),P(.36f,1.13f,.46f),true);
        k.Box(k.dark,P(15.05f,2.53f,40.5f),P(.39f,.31f,.34f));
        for(int i=0;i<6;i++)k.Box(k.yellow,P(15.05f,1.639f,39.7f+i*.74f),P(.73f,.02f,.3f));
        k.Box(k.metal,P(15.05f,2.77f,40.5f),P(.395f,.047f,.492f));
        k.Box(k.dark,P(15.05f,2.48f,40.739f),P(.24f,.206f,.023f));
        k.Box(k.white,P(15.05f,2.29f,40.74f),P(.175f,.032f,.02f));
        k.Finish();
    }

    public static void Apply(Transform root){
        var parent=new GameObject("Moll de Ponent").transform;
        parent.SetParent(root,false);
        foreach(var t in Object.FindObjectsByType<Transform>()){
            if(t.name.StartsWith("Terrace_DensePrivacyHedge_")){
                t.position=P(t.position.x,2.975f,t.position.z);
                t.localScale=P(.54f,.89f,t.localScale.z);
            }
            if(t.name.StartsWith("Terrace_HedgeCrown_"))t.GetComponent<Renderer>().enabled=false;
            if(t.name.StartsWith("Terrace_StonePlinth_"))t.localScale=P(.52f,.78f,t.localScale.z);
            if(t.name.StartsWith("Terrace_PlinthCap_"))t.localScale=P(.69f,.08f,t.localScale.z);
            if(t.name=="Myrtle")t.position=P(t.position.x,2.98f,t.position.z);
        }
        Kiosk(parent);Walk(parent);Landing(parent);Office(parent);
    }

    [MenuItem("Orcos 4/Rebuild west quay and office")]
    static void Rebuild(){
        var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if(Application.isPlaying||scene.name!="PortDeSalou")return;
        var root=GameObject.Find("Salou • Detall").transform;
        var old=root.Find("Moll de Ponent");
        if(old)Object.DestroyImmediate(old.gameObject);
        foreach(var name in new[]{"AutosJaume","AutosClub","AutosQuay"}){
            var t=root.Find(name);
            if(t)Object.DestroyImmediate(t.gameObject);
        }
        Apply(root);
        SalouParkingDetail.Apply(root);
        SalouFinish.Hedge();
        PortVisibilitySetup.Apply();
        Physics.SyncTransforms();
        foreach(var id in AssetDatabase.FindAssets("",new[]{"Assets/SalouDetail"}))
            AssetDatabase.SaveAssetIfDirty(AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(id)));
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
    }
}
