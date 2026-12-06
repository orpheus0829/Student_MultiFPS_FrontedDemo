using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class AccessorySurfaceGeometry
{
    public static Quaternion GetMountRotation(GameObject host, Vector3 position, Quaternion fallback)
    {
        if (!TryFindNormal(host, position, out Vector3 normal))
        {
            return fallback;
        }
        Vector3 up = Vector3.ProjectOnPlane(fallback * Vector3.up, normal);
        if (up.sqrMagnitude < 0.000001f)
        {
            up = Vector3.ProjectOnPlane(fallback * Vector3.right, normal);
        }
        return Quaternion.LookRotation(normal, up.normalized);
    }

    private static bool TryFindNormal(GameObject host, Vector3 position, out Vector3 normal)
    {
        normal = Vector3.zero;
        if (!host)
        {
            return false;
        }
        float distance = float.PositiveInfinity;
        Renderer[] renderers = host.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
            {
                continue;
            }
            if (renderer is SkinnedMeshRenderer skin)
            {
                if (!skin.sharedMesh)
                {
                    continue;
                }
                Mesh baked = new Mesh();
                baked.hideFlags = HideFlags.HideAndDontSave;
                try
                {
                    skin.BakeMesh(baked, false);
                    SearchMesh(baked, skin.localToWorldMatrix, position, ref distance, ref normal);
                }
                finally
                {
                    Object.DestroyImmediate(baked);
                }
            }
            else if (renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter filter) && filter.sharedMesh)
            {
                SearchMesh(filter.sharedMesh, renderer.localToWorldMatrix, position, ref distance, ref normal);
            }
        }
        return normal.sqrMagnitude > 0.000001f;
    }

    private static void SearchMesh(Mesh mesh, Matrix4x4 transform, Vector3 position, ref float distance, ref Vector3 normal)
    {
        if (mesh.vertexCount == 0)
        {
            return;
        }
        using (Mesh.MeshDataArray dataArray = MeshUtility.AcquireReadOnlyMeshData(mesh))
        {
            Mesh.MeshData data = dataArray[0];
            using (NativeArray<Vector3> vertices = new NativeArray<Vector3>(data.vertexCount, Allocator.Temp))
            using (NativeArray<Vector3> normals = new NativeArray<Vector3>(
                data.HasVertexAttribute(VertexAttribute.Normal) ? data.vertexCount : 0, Allocator.Temp))
            {
                data.GetVertices(vertices);
                if (normals.Length > 0)
                {
                    data.GetNormals(normals);
                }
                Matrix4x4 normalTransform = transform.inverse.transpose;
                for (int subMesh = 0; subMesh < data.subMeshCount; subMesh++)
                {
                    SubMeshDescriptor descriptor = data.GetSubMesh(subMesh);
                    if (descriptor.topology != MeshTopology.Triangles)
                    {
                        continue;
                    }
                    using (NativeArray<int> indices = new NativeArray<int>(descriptor.indexCount, Allocator.Temp))
                    {
                        data.GetIndices(indices, subMesh, true);
                        for (int i = 0; i + 2 < indices.Length; i += 3)
                        {
                            int a = indices[i];
                            int b = indices[i + 1];
                            int c = indices[i + 2];
                            Vector3 first = transform.MultiplyPoint3x4(vertices[a]);
                            Vector3 second = transform.MultiplyPoint3x4(vertices[b]);
                            Vector3 third = transform.MultiplyPoint3x4(vertices[c]);
                            if (Vector3.Cross(second - first, third - first).sqrMagnitude < 0.00000000000001f)
                            {
                                continue;
                            }
                            Vector3 weights = FindClosestWeights(position, first, second, third);
                            Vector3 closest = first * weights.x + second * weights.y + third * weights.z;
                            float candidateDistance = (closest - position).sqrMagnitude;
                            if (candidateDistance >= distance)
                            {
                                continue;
                            }
                            Vector3 candidate = normals.Length > 0
                                ? normals[a] * weights.x + normals[b] * weights.y + normals[c] * weights.z
                                : Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                            candidate = normalTransform.MultiplyVector(candidate);
                            if (candidate.sqrMagnitude < 0.000001f)
                            {
                                continue;
                            }
                            distance = candidateDistance;
                            normal = candidate.normalized;
                        }
                    }
                }
            }
        }
    }

    private static Vector3 FindClosestWeights(Vector3 position, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 ab = b - a;
        Vector3 ac = c - a;
        Vector3 ap = position - a;
        float d1 = Vector3.Dot(ab, ap);
        float d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f)
        {
            return Vector3.right;
        }
        Vector3 bp = position - b;
        float d3 = Vector3.Dot(ab, bp);
        float d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3)
        {
            return Vector3.up;
        }
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f)
        {
            float t = d1 / (d1 - d3);
            return new Vector3(1f - t, t, 0f);
        }
        Vector3 cp = position - c;
        float d5 = Vector3.Dot(ab, cp);
        float d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6)
        {
            return Vector3.forward;
        }
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f)
        {
            float t = d2 / (d2 - d6);
            return new Vector3(1f - t, 0f, t);
        }
        float va = d3 * d6 - d5 * d4;
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
        {
            float t = (d4 - d3) / (d4 - d3 + d5 - d6);
            return new Vector3(0f, 1f - t, t);
        }
        float inverse = 1f / (va + vb + vc);
        float second = vb * inverse;
        float third = vc * inverse;
        return new Vector3(1f - second - third, second, third);
    }
}
