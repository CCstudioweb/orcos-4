using System.Collections.Generic;
using Orcos4.Environment;
using UnityEditor;
using UnityEngine;

public static class PortVisibilitySetup
{
    static int Range(MeshRenderer r)
    {
        var t = r.transform;
        var size = r.bounds.size;
        string rootName = t.root.name;
        if (rootName=="09_Salou_Surroundings_Beaches_And_Promenades") {
            if (size.y>15 || size.x>40 || size.z>40) return 0;
            for (var p=t;p!=null;p=p.parent)
            {
                var n=p.name;
                if (n.StartsWith("05_PortAventura") || n.Contains("Apartments") || n.Contains("Hotels") ||
                    n.Contains("Monument_al_Pescador") || n.Contains("Carriageway")) return 0;
                if (n.Contains("UmbrellaCluster")) return 155;
                if (n.Contains("Seawall_Balustrade")) return 205;
                if (n.Contains("Chiringuito") || n.Contains("Socorrista_Tower")) return 240;
            }
            return size.y>4 ? 185 : 135;
        }
        if (t.name=="Phoenix")
        {
            var c=r.bounds.center;
            return c.x < -42f || c.x>65f || c.z>45f ? 180 : 290;
        }
        // Never clip the skyline, port buildings, water, breakwater, hulls, gameplay,
        // moving objects or effects. Only the small dressing is distance limited.
        if (rootName=="05_Palms_Props_And_Vehicles" || rootName=="02_Club_Nautic_And_Terrace" ||
            rootName.StartsWith("Salou ") || rootName=="01_Harbor_Roads_And_Pontoons")
        {
            float span=Mathf.Max(size.x,Mathf.Max(size.y,size.z));
            if (span<1.6f) return 140;
            if (span<3.5f) return 190;
        }
        return 0;
    }

    public static void Apply()
    {
        var camera=Camera.main;
        if (!camera || Application.isPlaying || camera.gameObject.scene.name!="PortDeSalou") return;
        var groups=new Dictionary<(int x,int z,int range),List<MeshRenderer>>();
        foreach(var r in Object.FindObjectsByType<MeshRenderer>())
        {
            if (!r.enabled || r.forceRenderingOff || r.gameObject.scene!=camera.gameObject.scene) continue;
            int range=Range(r);
            if(range==0) continue;
            Vector3 pos=r.bounds.center;
            var key=(Mathf.FloorToInt(pos.x/16),Mathf.FloorToInt(pos.z/16),range);
            if(!groups.TryGetValue(key,out var list)) groups.Add(key,list=new List<MeshRenderer>());
            list.Add(r);
        }
        var cells=new List<PortVisibility.Cell>(groups.Count);
        int count=0;
        foreach(var pair in groups)
        {
            Bounds bounds=pair.Value[0].bounds;
            foreach(var r in pair.Value) bounds.Encapsulate(r.bounds);
            bounds.Expand(1f);
            cells.Add(new PortVisibility.Cell{bounds=bounds,distance=pair.Key.range,renderers=pair.Value.ToArray()});
            count+=pair.Value.Count;
        }
        if(!camera.TryGetComponent<PortVisibility>(out var controller))
            controller=camera.gameObject.AddComponent<PortVisibility>();
        controller.Configure(cells.ToArray());
        EditorUtility.SetDirty(controller);
        Debug.Log($"[PortVisibility] {count} detail renderers in {cells.Count} spatial cells");
    }
}

