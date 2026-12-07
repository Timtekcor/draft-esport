// Batch diagnostic: lists each character FBX's materials, their main texture and the mesh's vertex colour range.
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ClutchDeck.Game.Editor
{
    public static class ClutchDeckCharDiag
    {
        public static void Run()
        {
            foreach (var n in new[] { "corsaires", "sentinelles" })
            {
                var path = $"Assets/ClutchDeck/Resources/ClutchDeck/Characters/{n}.fbx";
                foreach (var m in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>())
                    Debug.Log($"[CDDIAG] {n} mat {m.name} shader={m.shader.name} main={(m.mainTexture ? m.mainTexture.name : "NULL")} color={m.color}");
                foreach (var mesh in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>())
                {
                    var c = mesh.colors32;
                    Debug.Log($"[CDDIAG] {n} mesh {mesh.name} verts={mesh.vertexCount} sub={mesh.subMeshCount} colors={c.Length} " +
                              (c.Length > 0 ? $"r min={c.Min(x => x.r)} avg={c.Average(x => (float)x.r):F0}" : ""));
                }
            }
        }
    }
}
