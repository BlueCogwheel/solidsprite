// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

using System;
using System.Collections.Generic;

namespace SolidSprite.Core
{
    public static class MeshBuilder
    {
        public static MeshData Build(in StitchedCapMesh caps, IReadOnlyList<WallRun> walls, in MesherOptions options)
        {
            if (caps.Vertices2D.Length == 0 || caps.Triangles.Length == 0)
            {
                return MeshData.Empty(options.SplitSideSubmesh);
            }

            float invPpu = 1.0f / options.PixelsPerUnit;
            float halfDepth = options.ExtrusionDepth * 0.5f;

            int capVertCount = caps.Vertices2D.Length;
            int wallCount = walls != null ? walls.Count : 0;

            var vertices = new List<Vector3f>(capVertCount * 2 + wallCount * 4);
            var normals = new List<Vector3f>(capVertCount * 2 + wallCount * 4);
            var uvs = new List<Vector2f>(capVertCount * 2 + wallCount * 4);
            var colors = new List<Rgba32>(capVertCount * 2 + wallCount * 4);

            bool separateBackSubmesh = options.HasBackAtlas && !options.SameBackTexture;
            int submeshCount = separateBackSubmesh
                ? (options.SplitSideSubmesh ? 3 : 2)
                : (options.SplitSideSubmesh ? 2 : 1);

            var sub0 = new List<int>(caps.Triangles.Length * 2 + wallCount * 6);
            var sub1 = submeshCount >= 2 ? new List<int>(wallCount * 6) : null;
            var sub2 = submeshCount >= 3 ? new List<int>(caps.Triangles.Length) : null;
            var backTarget = separateBackSubmesh
                ? (options.SplitSideSubmesh ? (sub2 ?? sub0) : (sub1 ?? sub0))
                : sub0;

            var capColor = new Rgba32(255, 255, 255, 255);
            var sideColor = new Rgba32(0, 255, 255, 255);

            // Front cap vertices (0 .. capVertCount - 1)
            for (int i = 0; i < capVertCount; i++)
            {
                Vector2f p = caps.Vertices2D[i];
                vertices.Add(new Vector3f(p.X * invPpu, p.Y * invPpu, -halfDepth));
                normals.Add(new Vector3f(0f, 0f, -1f));
                uvs.Add(new Vector2f(p.X, p.Y));
                colors.Add(capColor);
            }

            // Back cap vertices (capVertCount .. 2 * capVertCount - 1)
            for (int i = 0; i < capVertCount; i++)
            {
                Vector2f p = caps.Vertices2D[i];
                vertices.Add(new Vector3f(p.X * invPpu, p.Y * invPpu, halfDepth));
                normals.Add(new Vector3f(0f, 0f, 1f));
                uvs.Add(new Vector2f(p.X, p.Y));
                colors.Add(capColor);
            }

            // Front cap triangles (CW when viewed from -Z)
            for (int t = 0; t < caps.Triangles.Length; t += 3)
            {
                sub0.Add(caps.Triangles[t]);
                sub0.Add(caps.Triangles[t + 2]);
                sub0.Add(caps.Triangles[t + 1]);
            }

            // Back cap triangles (CW when viewed from +Z; 180-deg Y-flip safe)
            for (int t = 0; t < caps.Triangles.Length; t += 3)
            {
                backTarget.Add(capVertCount + caps.Triangles[t]);
                backTarget.Add(capVertCount + caps.Triangles[t + 1]);
                backTarget.Add(capVertCount + caps.Triangles[t + 2]);
            }

            int capTris = (caps.Triangles.Length / 3) * 2;
            int sideTris = 0;
            var sideTarget = options.SplitSideSubmesh ? (sub1 ?? sub0) : sub0;

            if (walls != null)
            {
                for (int i = 0; i < walls.Count; i++)
                {
                    WallRun w = walls[i];
                    float x0 = w.X0 * invPpu;
                    float y0 = w.Y0 * invPpu;
                    float x1 = w.X1 * invPpu;
                    float y1 = w.Y1 * invPpu;

                    Vector3f normal;
                    Vector3f v0, v1, v2, v3;
                    bool startIsV0V3 = false;

                    switch (w.Normal)
                    {
                        case CardinalNormal.Left:
                            normal = new Vector3f(-1f, 0f, 0f);
                            v0 = new Vector3f(x0, y0, halfDepth);
                            v1 = new Vector3f(x0, y1, halfDepth);
                            v2 = new Vector3f(x0, y1, -halfDepth);
                            v3 = new Vector3f(x0, y0, -halfDepth);
                            startIsV0V3 = true;
                            break;
                        case CardinalNormal.Right:
                            normal = new Vector3f(1f, 0f, 0f);
                            v0 = new Vector3f(x0, y0, -halfDepth);
                            v1 = new Vector3f(x0, y1, -halfDepth);
                            v2 = new Vector3f(x0, y1, halfDepth);
                            v3 = new Vector3f(x0, y0, halfDepth);
                            startIsV0V3 = true;
                            break;
                        case CardinalNormal.Bottom:
                            normal = new Vector3f(0f, -1f, 0f);
                            v0 = new Vector3f(x0, y0, halfDepth);
                            v1 = new Vector3f(x0, y0, -halfDepth);
                            v2 = new Vector3f(x1, y0, -halfDepth);
                            v3 = new Vector3f(x1, y0, halfDepth);
                            break;
                        default:
                            normal = new Vector3f(0f, 1f, 0f);
                            v0 = new Vector3f(x0, y0, -halfDepth);
                            v1 = new Vector3f(x0, y0, halfDepth);
                            v2 = new Vector3f(x1, y0, halfDepth);
                            v3 = new Vector3f(x1, y0, -halfDepth);
                            break;
                    }

                    int b = vertices.Count;
                    vertices.Add(v0);
                    vertices.Add(v1);
                    vertices.Add(v2);
                    vertices.Add(v3);

                    normals.Add(normal);
                    normals.Add(normal);
                    normals.Add(normal);
                    normals.Add(normal);

                    var uvStart = new Vector2f(w.X0, w.Y0);
                    var uvEnd = new Vector2f(w.X1, w.Y1);
                    if (startIsV0V3)
                    {
                        uvs.Add(uvStart);
                        uvs.Add(uvEnd);
                        uvs.Add(uvEnd);
                        uvs.Add(uvStart);
                    }
                    else
                    {
                        uvs.Add(uvStart);
                        uvs.Add(uvStart);
                        uvs.Add(uvEnd);
                        uvs.Add(uvEnd);
                    }

                    colors.Add(sideColor);
                    colors.Add(sideColor);
                    colors.Add(sideColor);
                    colors.Add(sideColor);

                    sideTarget.Add(b);
                    sideTarget.Add(b + 1);
                    sideTarget.Add(b + 2);
                    sideTarget.Add(b);
                    sideTarget.Add(b + 2);
                    sideTarget.Add(b + 3);
                    sideTris += 2;
                }
            }

            var diagnostics = new MeshDiagnostics(
                vertices.Count,
                capTris,
                sideTris,
                capTris + sideTris,
                0);

            return new MeshData(
                vertices.ToArray(),
                normals.ToArray(),
                uvs.ToArray(),
                colors.ToArray(),
                sub0.ToArray(),
                sub1 != null ? sub1.ToArray() : Array.Empty<int>(),
                sub2 != null ? sub2.ToArray() : Array.Empty<int>(),
                submeshCount,
                diagnostics);
        }
    }
}
