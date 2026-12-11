using UnityEngine;
using UnityEditor;
using static UnityEngine.Mathf;

// Coordinates in metres relative to the port origin. Paint is visual only.
public static class SalouAccess
{
    static Material Mat(string id)=>AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/SalouPort/M_"+id+".mat");
    static Transform Box(Transform root,string name,Vector3 position,Vector3 size,float yaw,Material m)
    {
        var obj=GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(obj.GetComponent<Collider>());
        obj.name=name;
        obj.transform.SetParent(root,false);
        obj.transform.localPosition=position;
        obj.transform.localEulerAngles=Vector3.up*yaw;
        obj.transform.localScale=size;
        obj.GetComponent<Renderer>().sharedMaterial=m;
        return obj.transform;
    }

    static void Park(Transform t,Vector3 center,Vector3 forward,float ground)
    {
        t.rotation=Quaternion.LookRotation(forward);
        var rs=t.GetComponentsInChildren<Renderer>();
        var b=rs[0].bounds;
        foreach(var r in rs) b.Encapsulate(r.bounds);
        t.position+=new Vector3(center.x-b.center.x,ground-b.min.y,center.z-b.center.z);
        PrefabUtility.RecordPrefabInstancePropertyModifications(t);
    }

    static void Stripe(Transform root,Vector3 a,Vector3 b,Material m,float width=.105f)
    {
        Box(root,"Paint",(a+b)*.5f,new Vector3(width,.004f,(b-a).magnitude),Atan2(b.x-a.x,b.z-a.z)*Rad2Deg,m);
    }

    static void Rentals(Transform root)
    {
        var wood=Mat("PontoonWood");
        var edge=Mat("DarkMetal");
        var steel=Mat("BrushedMetal");
        var jets=Object.FindObjectsByType<Transform>();
        foreach(var t in jets) {
            if(t.name.StartsWith("FloatingPad_")) {
                t.GetComponent<Renderer>().enabled=false;
                if(t.TryGetComponent<Collider>(out var c)) c.enabled=false;
            }
        }
        var west=GameObject.Find("NorthQuay_Floating_JetSki_Platforms").transform;
        west.position=new Vector3(-16.55f,.015f,-68.5f);
        west.rotation=Quaternion.Euler(0,6,0);
        foreach(var t in jets) {
            if(t.name.StartsWith("FloatBay_")||t.name=="Floating_Walkway"){
                t.GetComponent<Renderer>().sharedMaterial=wood;
                var parent=t.parent;
                var p=parent.position;
                p.y=.015f;
                parent.position=p;
                if(!parent.GetComponent<Orcos4.Environment.MooredVessel>())
                    parent.gameObject.AddComponent<Orcos4.Environment.MooredVessel>();
            }
            if(t.name.StartsWith("Platform_JetSki_")){
                var lp=t.localPosition;
                lp.y=.24f;
                t.localPosition=lp;
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            }
        }
        const string dock="North quay • pontó de fusta";
        var existing=GameObject.Find(dock);
        var raft=existing?existing.transform:new GameObject(dock).transform;
        for(int i=raft.childCount-1;i>=0;i--)
            if(!raft.GetChild(i).name.StartsWith("NorthQuay_Floating_JetSki_"))Object.DestroyImmediate(raft.GetChild(i).gameObject);
        raft.position=new Vector3(9.7f,.015f,-72.6f);
        raft.rotation=Quaternion.Euler(0,10,0);
        if(!raft.GetComponent<Orcos4.Environment.MooredVessel>()) raft.gameObject.AddComponent<Orcos4.Environment.MooredVessel>();
        Box(raft,"Gangway",new Vector3(6.375f,.12f,2.38f),new Vector3(15.15f,.24f,1.08f),0,wood);
        for(int i=0;i<6;i++) {
            float x=i*2.55f;
            Box(raft,"Deck",new Vector3(x,.12f,0),new Vector3(2.15f,.24f,3.68f),0,wood);
            Box(raft,"Rubber fender",new Vector3(x,.12f,-1.856f),new Vector3(2.18f,.155f,.055f),0,edge);
            foreach(int side in new[]{-1,1}){
                Box(raft,"Float",new Vector3(x+side*.83f,-.04f,0),new Vector3(.36f,.25f,3.55f),0,edge);
                Box(raft,"Guide",new Vector3(x+side*.48f,.265f,0),new Vector3(.11f,.065f,2.75f),0,steel);
            }
            var jet=GameObject.Find("NorthQuay_Floating_JetSki_"+(i+1)).transform;
            jet.SetParent(raft,true);
            jet.SetPositionAndRotation(raft.TransformPoint(x,.24f,0),raft.rotation);
            float min=float.PositiveInfinity;
            foreach(var r in jet.GetComponentsInChildren<Renderer>()) min=Min(min,r.bounds.min.y);
            jet.position+=Vector3.up*(.255f-min);
            PrefabUtility.RecordPrefabInstancePropertyModifications(jet);
        }
    }

    // Kenney car bodies share an 8 x 4 colour atlas. Keep lights, tyres and trim intact.
    static void PaintCars()
    {
        var glass=SalouFinish.Surface("AutoGlass",new Color(.14f,.22f,.28f),.76f,.24f);
        var paint=new[]{
            SalouFinish.Surface("Pearl",new Color(.89f,.88f,.84f),.62f,.22f),
            SalouFinish.Surface("Graphite",new Color(.26f,.29f,.33f),.66f,.32f),
            SalouFinish.Surface("Azure",new Color(.16f,.32f,.49f),.62f,.32f),
            SalouFinish.Surface("Garnet",new Color(.59f,.14f,.12f),.59f,.23f),
            SalouFinish.Surface("Silver",new Color(.63f,.69f,.72f),.69f,.34f)};
        var cache=new System.Collections.Generic.Dictionary<string,Mesh>();
        foreach(var f in Object.FindObjectsByType<MeshFilter>()){
            if(f.name!="body" || !f.transform.parent)continue;
            var r=f.GetComponent<MeshRenderer>();
            if(!r || !r.sharedMaterial || r.sharedMaterial.name!="M_KenneyCars")continue;
            var source=PrefabUtility.GetCorrespondingObjectFromSource(f);
            var original=source ? source.sharedMesh : f.sharedMesh;
            var path=AssetDatabase.GetAssetPath(original);
            // Scene copies may already carry the split geometry.
            var result=original;
            if(path.Contains("/Cars/")){
                if(!cache.TryGetValue(path,out result)){
                    var output="Assets/SalouDetail/Auto_"+System.IO.Path.GetFileNameWithoutExtension(path)+".asset";
                    result=AssetDatabase.LoadAssetAtPath<Mesh>(output);
                    if(!result){
                        result=Object.Instantiate(original);
                        AssetDatabase.CreateAsset(result,output);
                    }
                    var uv=original.uv;
                    var tri=original.triangles;
                    var groups=new System.Collections.Generic.List<int>[] {new(),new(),new()};
                    for(int i=0;i<tri.Length;i+=3){
                        var u=uv[tri[i]];
                        int cell=FloorToInt(u.x*8)+8*FloorToInt(u.y*4);
                        int group=cell==0?1:cell>=19 && cell<=23?2:0;
                        for(int j=0;j<3;j++) groups[group].Add(tri[i+j]);
                    }
                    result.subMeshCount=3;
                    for(int j=0;j<3;j++)result.SetTriangles(groups[j],j);
                    EditorUtility.SetDirty(result);
                    cache.Add(path,result);
                }
            }
            if(!result||result.subMeshCount!=3)continue;
            f.sharedMesh=result;
            string name=f.transform.parent.name;
            int k=name.Contains("Van")?0:Abs(RoundToInt(f.transform.position.z*2))%paint.Length;
            r.sharedMaterials=new[]{r.sharedMaterial,glass,paint[k]};
            PrefabUtility.RecordPrefabInstancePropertyModifications(f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(r);
        }
    }

    public static void Apply(Transform root)
    {
        Rentals(root);
        foreach(int n in new[]{5,6,7,8,11}) {
            var palm=GameObject.Find("PalmTree_"+n).transform;
            var p=palm.position;
            p.x=n==5?39.3f:n==6?36.8f:n==7?34.4f:n==8?31.8f:43.9f;
            palm.position=p;
            PrefabUtility.RecordPrefabInstancePropertyModifications(palm);
        }
        var white=Mat("ParkingWhite");
        var yellow=Mat("ParkingYellow");
        var asphalt=Mat("AsphaltRoad");
        foreach(var t in Object.FindObjectsByType<Transform>())
        {
            if(t.name=="AccessRoad_Parking_Lines" || t.name.StartsWith("EastQuay_Parking_")){
                foreach(var r in t.GetComponentsInChildren<Renderer>()) r.enabled=false;
                foreach(var c in t.GetComponentsInChildren<Collider>()) c.enabled=false;
            }
        }
        // Keep the entire width of the gate clear. The old diagonal fence terminated at its centre.
        var wall=GameObject.Find("Perimeter_NE_Connector").transform;
        var pivot=new Vector3(28.6f,0,7.8f);
        var before=new Vector3(14.9f,0,45.7f)-pivot;
        var after=new Vector3(21.54f,0,44.53f)-pivot;
        wall.rotation=Quaternion.FromToRotation(before,after);
        wall.localScale=Vector3.one*(after.magnitude/before.magnitude);
        wall.position=pivot-wall.TransformVector(pivot);
        foreach(string name in new[]{"NorthPodium_Body","NorthPodium_Trim"}) {
            var t=GameObject.Find(name).transform;
            var scale=t.localScale;
            scale.x=name.EndsWith("Trim")?37.6f:37;
            t.localScale=scale;
            t.position=new Vector3(-10,t.position.y,27.5f);
        }
        void Row(Vector3 edge,Vector3 heading,int count,float spacing,float depth,float skew,string[] cars,bool clone=false)
        {
            var axis=heading.normalized;
            var inward=Vector3.Cross(axis,Vector3.up);
            var diagonal=inward*depth+axis*skew;
            var end=edge+axis*count*spacing;
            // Continuous asphalt shoulder under every bay, including the angled end marks.
            Box(root,"Asphalt apron",(edge+end+diagonal)*.5f-Vector3.up*.034f,
                new Vector3(depth+.32f,.034f,count*spacing+Abs(skew)+.4f),Atan2(axis.x,axis.z)*Rad2Deg,asphalt);
            Stripe(root,edge,end,white);
            for(int i=0;i<=count;i++) {
                var a=edge+axis*i*spacing;
                Stripe(root,a,a+diagonal,white);
                if(i==count) break;
                var mid=a+axis*spacing*.5f;
                var center=mid+diagonal*.5f;
                var stop=mid+diagonal*.125f;
                Box(root,"Wheel stop",stop+Vector3.up*.036f,new Vector3(1.46f,.105f,.16f),Atan2(diagonal.x,diagonal.z)*Rad2Deg,Mat("NauticConcrete"));
                if(i>=cars.Length||cars[i]==null)continue;
                var original=GameObject.Find(cars[i]);
                var vehicle=clone?Object.Instantiate(original,root):original;
                if(clone) vehicle.name="JaumeI_Visitant_"+i;
                Park(vehicle.transform,center,diagonal,1.482f);
            }
        }
        // Rows follow the wall on the east. Points are ordered south to north.
        Row(new Vector3(27f,1.509f,11.4f),new Vector3(-.19f,0,1),8,3.05f,4.65f,1.06f,
            new[]{"Parked_Car_4",null,"Parked_Car_2","Parked_Car_3",null,"Parked_Car_1",null,"Parked_Car_2"},true);
        Row(new Vector3(36.45f,1.51f,-42),new Vector3(-.164f,0,1),10,3.05f,4.65f,1.15f,
            new[]{null,"Parked_Car_1",null,"Parked_Car_2","Parked_Car_3",null,"Parked_Car_4"});
        // Parallel service parking with a gap at the restaurant entrance.
        var start=new Vector3(23.65f,1.505f,-35.45f);
        var dir=new Vector3(-.01f,0,1).normalized;
        var span=Vector3.Cross(Vector3.up,dir)*3.04f;
        Stripe(root,start+span,start+span+dir*18.6f,yellow);
        var vans=new[]{"Harbor_Van_1","Harbor_Flatbed_Van","Harbor_Van_2"};
        for(int i=0;i<=3;i++) {
            var a=start+dir*6.2f*i;
            Stripe(root,a,a+span,yellow);
            if(i<3)Park(GameObject.Find(vans[i]).transform,a+span*.5f+dir*3.1f,dir,1.482f);
        }
        // Parallel berths on the seaward road keep the lane used by the horde clear.
        var quay=new Vector3(43.15f,1.498f,-82);
        var south=new Vector3(.14f,0,-1).normalized;
        var across=Vector3.Cross(Vector3.up,south)*-2.65f;
        Stripe(root,quay,quay+south*100,white);
        var fleet=new[]{"EastQuay_Van_1","EastQuay_SUV_1","EastQuay_Sedan_1","EastQuay_Sedan_2"};
        for(int i=0;i<=16;i++) {
            var a=quay+south*(i*6.25f);
            Stripe(root,a,a+across,white);
            int k=System.Array.IndexOf(new[]{1,4,6,10},i);
            if(k>=0)Park(GameObject.Find(fleet[k]).transform,a+across*.5f+south*3.125f,-south,1.466f);
        }
        PaintCars();
        Physics.SyncTransforms();
    }
}

