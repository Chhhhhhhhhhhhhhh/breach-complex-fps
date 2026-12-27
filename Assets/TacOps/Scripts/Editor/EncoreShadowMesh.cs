using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TacOps.Editor
{
    // Import only. For opaque architecture the ShadowCaster reads position
    // and the original vertex normal (for bias). Cutouts need their own UVs.
    internal static class EncoreShadowMesh
    {
        struct Island
        {
            public Vector3 min, max;
            public float area, largest;

            public void Include(Vector3 a, Vector3 b, Vector3 c)
            {
                if (area == 0) min = max = a;
                min = Vector3.Min(min, Vector3.Min(a, Vector3.Min(b, c)));
                max = Vector3.Max(max, Vector3.Max(a, Vector3.Max(b, c)));
                float face = .5f * Vector3.Cross(b - a, c - a).magnitude;
                area += face;
                largest = Mathf.Max(largest, face);
            }

            public bool Small
            {
                get
                {
                    var extent = max - min;
                    return area <= .06f && largest <= .004f &&
                        extent.x <= .24f && extent.y <= .24f && extent.z <= .24f;
                }
            }
        }

        // Negative entries are roots and store the negated component size.
        static int Root(int[] parent, int i)
        {
            while (parent[i] >= 0)
            {
                int next = parent[i];
                if (parent[next] >= 0) parent[i] = parent[next];
                i = next;
            }
            return i;
        }

        static void Join(int[] parent, int a, int b)
        {
            a = Root(parent, a);
            b = Root(parent, b);
            if (a == b) return;
            if (parent[a] > parent[b]) (a, b) = (b, a);
            parent[a] += parent[b];
            parent[b] = a;
        }

        static int[] Components(Vector3[] points, int[] triangles)
        {
            var parent = new int[points.Length];
            var corners = new Dictionary<Vector3Int, int>(points.Length);
            for (int i = 0; i < points.Length; i++)
            {
                parent[i] = -1;
                // Bridge material, normal and UV seams for connectivity only.
                // The output vertices retain their exact coordinates.
                var key = Vector3Int.RoundToInt(points[i] * 10000f);
                if (corners.TryGetValue(key, out var other)) Join(parent, i, other);
                else corners.Add(key, i);
            }
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Join(parent, triangles[i], triangles[i + 1]);
                Join(parent, triangles[i], triangles[i + 2]);
            }
            return parent;
        }

        internal static Mesh Create(Mesh source)
        {
            if (!source || !source.isReadable || source.subMeshCount != 1 ||
                source.GetTopology(0) != MeshTopology.Triangles || source.GetIndexCount(0) < 768 ||
                !source.HasVertexAttribute(VertexAttribute.Normal)) return null;

            var points = source.vertices;
            var triangles = source.triangles;
            var parent = Components(points, triangles);
            var islands = new Dictionary<int, Island>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int id = Root(parent, triangles[i]);
                islands.TryGetValue(id, out var island);
                island.Include(points[triangles[i]], points[triangles[i + 1]], points[triangles[i + 2]]);
                islands[id] = island;
            }

            // Removing individual small faces would puncture continuous
            // surfaces such as sheet metal, vehicle panels and terrain.
            var normals = source.normals;
            var positions = new List<Vector3>();
            var biasNormals = new List<Vector3>();
            var indices = new List<int>(triangles.Length);
            var shared = new Dictionary<(Vector3, Vector3), int>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                if (islands[Root(parent, triangles[i])].Small) continue;
                for (int j = i; j < i + 3; j++)
                {
                    int index = triangles[j];
                    var key = (points[index], normals[index]);
                    if (!shared.TryGetValue(key, out int vertex))
                    {
                        vertex = positions.Count;
                        shared.Add(key, vertex);
                        positions.Add(points[index]);
                        biasNormals.Add(normals[index]);
                    }
                    indices.Add(vertex);
                }
            }
            if (indices.Count == 0 || (indices.Count > triangles.Length * .94f &&
                positions.Count > points.Length * .85f)) return null;

            var proxy = new Mesh {
                name = source.name + " shadow",
                indexFormat = positions.Count <= 65535 ? IndexFormat.UInt16 : IndexFormat.UInt32
            };
            proxy.SetVertices(positions);
            proxy.SetNormals(biasNormals);
            proxy.SetTriangles(indices, 0, false);
            proxy.bounds = source.bounds;
            return proxy;
        }
    }
}
