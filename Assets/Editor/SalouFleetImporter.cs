using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Orcos4.Authoring
{
    // One subasset per level. Only native meshes enter the player, with no
    // binary parsing, Blender dependency or texture-per-colour at runtime.
    [ScriptedImporter(2, "saloufleet")]
    public sealed class SalouFleetImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext context)
        {
            using var input = new BinaryReader(File.OpenRead(context.assetPath));
            if (Encoding.ASCII.GetString(input.ReadBytes(3)) != "SAL")
                throw new InvalidDataException("Unknown fleet format");
            int levels = input.ReadByte() - '0';
            int models = input.ReadInt32();
            if (levels < 2 || levels > 3 || models < 1 || models > 64)
                throw new InvalidDataException("Invalid fleet header");

            // Unity renames the main object after its file. Keep every level
            // as a named subasset so the first model is addressable as well.
            var header = new TextAsset($"Salou fleet, {models} models, {levels} levels");
            context.AddObjectToAsset("Fleet", header);
            context.SetMainObject(header);
            var names = new HashSet<string>();
            for (int j = 0; j < models; j++)
            {
                string key = Encoding.ASCII.GetString(input.ReadBytes(input.ReadByte()));
                if (string.IsNullOrEmpty(key) || !names.Add(key))
                    throw new InvalidDataException("Missing or repeated model name");
                for (int k = 0; k < levels; k++)
                {
                    var mesh = ReadLevel(input, key + "_" + k);
                    context.AddObjectToAsset(mesh.name, mesh);
                }
            }
            if (input.BaseStream.Position != input.BaseStream.Length)
                throw new InvalidDataException("Unexpected end of fleet data");
        }

        static Mesh ReadLevel(BinaryReader input, string name)
        {
            int count = input.ReadInt32();
            int indices = input.ReadInt32();
            if (count < 3 || count > 65535 || indices < 3 || indices > 900000 || indices % 3 != 0)
                throw new InvalidDataException("Invalid geometry count for " + name);

            var p = new Vector3[count];
            var n = new Vector3[count];
            var tint = new Color32[count];
            var triangles = new ushort[indices];
            Vector3 Vec() => new(input.ReadSingle(), input.ReadSingle(), input.ReadSingle());
            for (int i = 0; i < count; i++)
            {
                p[i] = Vec();
                n[i] = Vec();
                tint[i] = new Color32(input.ReadByte(), input.ReadByte(), input.ReadByte(), input.ReadByte());
                if (!(p[i].sqrMagnitude < 1024 && n[i].sqrMagnitude > .92f && n[i].sqrMagnitude < 1.08f) || tint[i].a > 11)
                    throw new InvalidDataException("Invalid vertex for " + name);
            }
            for (int i = 0; i < indices; i++)
            {
                triangles[i] = input.ReadUInt16();
                if (triangles[i] >= count) throw new InvalidDataException("Invalid index for " + name);
            }

            var mesh = new Mesh { name = name, vertices = p, normals = n, colors32 = tint };
            mesh.SetIndices(triangles, MeshTopology.Triangles, 0, true);
            mesh.Optimize();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
