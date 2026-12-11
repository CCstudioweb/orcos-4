using System.Collections.Generic;
using System.Linq;
using Orcos4.Environment;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;

// Called after all boat FBXs have been placed. Does not change the source models.
public static class SalouFleetFinish
{
    const string Detail = "Salou_Fenders";
    const string Folder = "Assets/SalouDetail/";
    static Material Marine(string name, Color tint, float gloss)
    {
        string path = Folder + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.color = tint;
        m.SetFloat("_Smoothness", gloss);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    sealed class Kit
    {
        readonly List<Vector3> points = new();
        readonly List<int>[] faces = { new(), new() };
        public void Tube(Vector3 a, Vector3 b, float r0, float r1, int slot)
        {
            int k = points.Count;
            var frame = Quaternion.FromToRotation(Vector3.up, (b-a).normalized);
            for (int i=0;i<10;i++)
            {
                float angle = i * PI / 5;
                Vector3 n = frame * new Vector3(Cos(angle),0,Sin(angle));
                points.Add(a + n*r0);
                points.Add(b + n*r1);
                int p = k + i*2, q = k + (i+1)%10*2;
                faces[slot].AddRange(new[]{p,p+1,q+1,p,q+1,q});
            }
        }

        public void Fender(Vector3 gunwale, int side, float radius)
        {
            var c = gunwale + Vector3.right*(side*radius*1.04f);
            var u = Vector3.up*radius;
            Tube(gunwale-Vector3.right*(side*.035f),c-u*.7f,.013f,.013f,1);
            Tube(c-u*.7f,c-u*1.3f,.21f*radius,radius,1);
            Tube(c-u*1.3f,c-u*4.25f,radius,radius,0);
            Tube(c-u*4.25f,c-u*4.9f,radius,.14f*radius,1);
        }

        public Mesh Save(string id)
        {
            if (points.Count == 0) return null;
            var path = Folder + "Fenders_" + id + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh)
            {
                mesh = new Mesh {name = "Fenders_" + id};
                AssetDatabase.CreateAsset(mesh,path);
            }
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.subMeshCount=2;
            for(int i=0;i<2;i++) mesh.SetTriangles(faces[i],i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }
    }

    // Slice each hull in local space at three stations. Use the outermost edge
    // below the cabin, not the bounds of spreaders, rigging or deck antennas.
    static (Mesh mesh, Bounds bounds) Fit(Transform root,string id)
    {
        var verts=new List<Vector3>();
        var indices=new List<int>();
        foreach(var f in root.GetComponentsInChildren<MeshFilter>())
        {
            var m=f.sharedMesh;
            if(!m || f.name==Detail) continue;
            var matrix=root.worldToLocalMatrix*f.transform.localToWorldMatrix;
            int offset=verts.Count;
            // Editor-only mesh access, including imported meshes with Read/Write disabled.
            foreach(var v in m.vertices) verts.Add(matrix.MultiplyPoint3x4(v));
            foreach(int i in m.triangles) indices.Add(offset+i);
        }
        if(verts.Count==0) return (null,default);
        var bounds=new Bounds(verts[0],Vector3.zero);
        foreach(var v in verts) bounds.Encapsulate(v);
        var kit=new Kit();
        float water=(.05f-root.position.y)/root.lossyScale.y;
        float beam=bounds.size.x;
        foreach(float station in new[]{-.23f,0f,.21f})
        foreach(int side in new[]{-1,1})
        {
            float z=bounds.center.z+bounds.size.z*station;
            float best=beam*.18f;
            Vector3 hit=default;
            for(int k=0;k<indices.Count;k++)
            {
                Vector3 a=verts[indices[k]], b=verts[indices[k%3==2?k-2:k+1]];
                if((a.z<z)==(b.z<z)) continue;
                var p=Vector3.Lerp(a,b,(z-a.z)/(b.z-a.z));
                if(p.y<water+.39f || p.y>water+Clamp(beam*.41f,.84f,1.65f)) continue;
                float score=side*(p.x-bounds.center.x)+.05f*(p.y-water);
                if(score<=best) continue;
                best=score;
                hit=p;
            }
            if(best>beam*.18f) kit.Fender(hit,side,Min(.135f,(hit.y-water)/5.3f));
        }
        return (kit.Save(id),bounds);
    }

    public static void Apply()
    {
        if(!AssetDatabase.IsValidFolder("Assets/SalouDetail"))
            AssetDatabase.CreateFolder("Assets","SalouDetail");
        var white=Marine("MarineGelcoat",new Color(.92f,.943f,.954f),.51f);
        var blue=Marine("MarineNavy",new Color(.063f,.15f,.25f),.34f);
        var glass=Marine("MarineGlass",new Color(.15f,.285f,.345f),.84f);
        var all=Object.FindObjectsByType<Transform>();
        var decks=all.Where(t=>t.name.StartsWith("Deck_") && t.parent && t.parent.name.StartsWith("Pontoon_")
            && t.lossyScale.z>40).ToArray();
        var fingers=all.Where(t=>t.name.StartsWith("FingerJetty_")).ToArray();
        var library=new Dictionary<string,(Mesh mesh, Bounds bounds)>();
        int count=0, fitted=0;
        foreach(var t in all.Where(t=>t.name.StartsWith("Marina_") || t.name.StartsWith("EastQuay_Yacht_") ||
            t.name.StartsWith("EastQuay_Sailboat_") || t.name.StartsWith("Espigon_Sailboat_") || t.name.StartsWith("Espigon_Yacht_") ||
            t.name=="Dorimar_Catamaran_Hull3D").OrderBy(t=>t.name).ToArray())
        {
            var path=PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject);
            if(string.IsNullOrEmpty(path) || !path.Contains("/Boats/Boat_")) continue;
            var old=t.Find(Detail);
            if(old) Object.DestroyImmediate(old.gameObject);
            foreach(var r in t.GetComponentsInChildren<MeshRenderer>())
            {
                var slots=r.sharedMaterials;
                bool changed=false;
                for(int i=0;i<slots.Length;i++)
                {
                    if(!slots[i]) continue;
                    if(slots[i].name=="M_StuccoWhite") slots[i]=white;
                    else if(slots[i].name=="M_NauticGlass") slots[i]=glass;
                    else continue;
                    changed=true;
                }
                if(!changed) continue;
                r.sharedMaterials=slots;
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
            }
            // Dorimar has a fixed boarding bridge, leave the hull locked to the gangway.
            if(t.name=="Dorimar_Catamaran_Hull3D") continue;
            count++;
            if(!library.TryGetValue(path,out var kit))
            {
                kit=Fit(t,System.IO.Path.GetFileNameWithoutExtension(path));
                library.Add(path,kit);
            }
            if(kit.mesh)
            {
                var detail=new GameObject(Detail);
                detail.transform.SetParent(t,false);
                detail.AddComponent<MeshFilter>().sharedMesh=kit.mesh;
                detail.AddComponent<MeshRenderer>().sharedMaterials=new[]{white,blue};
                fitted++;
            }
            if(t.name.StartsWith("Marina_") && decks.Length>0)
            {
                Vector3 center=t.TransformPoint(kit.bounds.center);
                var deck=decks.OrderBy(d=>
                {
                    var delta=center-d.position;
                    float half=d.lossyScale.z*.5f;
                    return (delta-d.forward*Clamp(Vector3.Dot(delta,d.forward),-half,half)).sqrMagnitude;
                }).First();
                var normal=deck.right;
                float offset=Vector3.Dot(center-deck.position,normal);
                float hull=Abs(Vector3.Dot(t.forward,normal))*kit.bounds.extents.z*t.lossyScale.z
                    +Abs(Vector3.Dot(t.right,normal))*kit.bounds.extents.x*t.lossyScale.x;
                float clearance=deck.lossyScale.x*.5f+.54f+hull;
                if(Abs(offset)<clearance-.001f && Abs(offset)>1 && Abs(Vector3.Dot(t.forward,normal))>.95f)
                {
                    t.position+=normal*(Sign(offset)*clearance-offset);
                }
                // The six short finger jetties do not share the boats' spacing.
                // Keep the hull, fenders and a safety margin clear of their edges.
                foreach(var finger in fingers)
                {
                    if(finger.parent!=deck.parent || Vector3.Dot(finger.position-deck.position,normal)*offset<=0) continue;
                    float along=Vector3.Dot(t.TransformPoint(kit.bounds.center)-finger.position,deck.forward);
                    float gap=kit.bounds.extents.x*t.lossyScale.x+finger.lossyScale.x*.5f+.48f;
                    if(Abs(along)<gap-.001f)
                        t.position+=deck.forward*(Sign(along)*gap-along);
                }
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            }
            if(!t.GetComponent<MooredVessel>()) t.gameObject.AddComponent<MooredVessel>();
        }
        Debug.Log($"[SalouFleet] {count} moored boats, {fitted} fender kits, {library.Count} shared hull models.");
    }
}
