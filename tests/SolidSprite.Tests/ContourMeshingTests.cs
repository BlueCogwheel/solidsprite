using System.Collections.Generic;
using System.Linq;
using System;
using SolidSprite.Core;
using Xunit;

namespace SolidSprite.Tests
{
    public class Slice1ContractTests
    {
        private static byte[] MakeSolidMask(int width, int height, byte alpha = 255)
        {
            var data = new byte[width * height];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = alpha;
            }
            return data;
        }

        private static byte[] MakeMaskFromRows(int width, int height, Func<int, int, bool> isOpaque)
        {
            var data = new byte[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    data[y * width + x] = isOpaque(x, y) ? (byte)255 : (byte)0;
                }
            }
            return data;
        }

        private static MesherOptions DefaultOptions(bool splitSides = false, bool useEarcut = false, float depth = 0.2f)
        {
            var opts = MesherOptions.Default;
            opts.SplitSideSubmesh = splitSides;
            opts.UseEarcutCaps = useEarcut;
            opts.ExtrusionDepth = depth;
            opts.AlphaCutoffByte = 128;
            return opts;
        }

        /// <summary>
        /// Scenario ID: AC-3
        /// Greedy quad merging reduces triangle count strictly below naive per-pixel voxel baseline
        /// on multi-pixel edges and 2D rectangles, and emits no interior hidden faces.
        /// </summary>
        [Fact]
        public void AC3_GreedyQuadMerging_ReducesTrianglesBelowPerPixelBaseline_WithNoInteriorFaces()
        {
            const int w = 8;
            const int h = 8;
            var mask = new PixelMask(w, h, MakeSolidMask(w, h));
            var options = DefaultOptions(splitSides: false, useEarcut: false, depth: 0.2f);

            var grid = BitmaskGrid.PackBottomUp(mask.Alpha, w, h, options.AlphaCutoffByte);
            var rects = DualAxisGreedyMesher.Partition(grid);
            Assert.Single(rects);
            Assert.Equal(new GridRect(0, 0, 8, 8), rects[0]);

            var mesh = SolidSpriteMesher.Generate(mask, options);

            // Naive per-pixel voxel extrusion with exterior-only sides = 64*4 (caps) + 32*2 (sides) = 320 tris.
            int totalTris = mesh.Submesh0Triangles.Count() / 3;
            Assert.True(totalTris > 0 && totalTris < 320, $"Expected greedy triangle count < 320, got {totalTris}");
            Assert.Equal(12, totalTris);
            Assert.True(SolidSpriteMesher.VerifyWatertightness(mesh));
        }

        /// <summary>
        /// Scenario ID: AC-3
        /// L-shape interior shared edges are culled (no interior hidden side walls emitted).
        /// </summary>
        [Fact]
        public void AC3_LShape_CullsInteriorSharedEdges_AndRemainsWatertight()
        {
            const int w = 6;
            const int h = 6;
            var alpha = MakeMaskFromRows(w, h, (x, y) => y < 2 || x < 2);
            var mask = new PixelMask(w, h, alpha);
            var options = DefaultOptions(splitSides: false, useEarcut: false, depth: 0.25f);

            var mesh = SolidSpriteMesher.Generate(mask, options);
            Assert.True(SolidSpriteMesher.VerifyWatertightness(mesh));

            int triCount = mesh.Submesh0Triangles.Count() / 3;
            int naiveVoxelTris = (20 * 4) + (24 * 2);
            Assert.True(triCount < naiveVoxelTris, $"Expected greedy L-shape tris ({triCount}) < naive ({naiveVoxelTris})");
        }

        /// <summary>
        /// Scenario ID: AC-4
        /// SplitSideSubmesh == false emits SubmeshCount == 1 (Submesh1Triangles empty).
        /// SplitSideSubmesh == true emits SubmeshCount == 2 with caps (R=255) in Submesh 0 and sides (R=0) in Submesh 1.
        /// </summary>
        [Fact]
        public void AC4_SplitSideSubmesh_RoutesCapsAndWallsToDisjointSubmeshesWithVertexColorMask()
        {
            const int w = 4;
            const int h = 4;
            var mask = new PixelMask(w, h, MakeSolidMask(w, h));

            var singleOpts = DefaultOptions(splitSides: false, useEarcut: false, depth: 0.4f);
            var singleMesh = SolidSpriteMesher.Generate(mask, singleOpts);

            Assert.Equal(1, singleMesh.SubmeshCount);
            Assert.Empty(singleMesh.Submesh1Triangles);
            Assert.NotEmpty(singleMesh.Submesh0Triangles);

            var splitOpts = DefaultOptions(splitSides: true, useEarcut: false, depth: 0.4f);
            var splitMesh = SolidSpriteMesher.Generate(mask, splitOpts);

            Assert.Equal(2, splitMesh.SubmeshCount);
            Assert.NotEmpty(splitMesh.Submesh0Triangles);
            Assert.NotEmpty(splitMesh.Submesh1Triangles);
            Assert.Equal(
                singleMesh.Submesh0Triangles.Count(),
                splitMesh.Submesh0Triangles.Count() + splitMesh.Submesh1Triangles.Count());

            foreach (int idx in splitMesh.Submesh0Triangles)
            {
                Assert.Equal(255, splitMesh.Colors[idx].R);
                Assert.Equal(0f, splitMesh.Normals[idx].X, 5);
                Assert.Equal(0f, splitMesh.Normals[idx].Y, 5);
                Assert.Equal(1f, MathF.Abs(splitMesh.Normals[idx].Z), 5);
            }

            foreach (int idx in splitMesh.Submesh1Triangles)
            {
                Assert.Equal(0, splitMesh.Colors[idx].R);
                Assert.Equal(0f, splitMesh.Normals[idx].Z, 5);
                Assert.Equal(1f, MathF.Abs(splitMesh.Normals[idx].X) + MathF.Abs(splitMesh.Normals[idx].Y), 5);
            }
        }

        /// <summary>
        /// Scenario ID: AC-5
        /// Deterministic SHA-256 hash parity across repeated CPU-only Generate calls.
        /// </summary>
        [Fact]
        public void AC5_RepeatedGenerateCalls_ProduceIdenticalDeterministicSha256Hash()
        {
            const int w = 7;
            const int h = 7;
            var alpha = MakeMaskFromRows(w, h, (x, y) => (x + y) % 2 == 0 || x == 0 || y == 0);
            var mask = new PixelMask(w, h, alpha);
            var options = DefaultOptions(splitSides: true, useEarcut: false, depth: 0.3f);

            var meshA = SolidSpriteMesher.Generate(mask, options);
            var meshB = SolidSpriteMesher.Generate(mask, options);

            string hashA = SolidSpriteMesher.ComputeDeterministicHash(meshA);
            string hashB = SolidSpriteMesher.ComputeDeterministicHash(meshB);

            Assert.False(string.IsNullOrWhiteSpace(hashA));
            Assert.Equal(hashA, hashB);
            Assert.Equal(meshA.Vertices.Count(), meshB.Vertices.Count());
            Assert.Equal(meshA.Submesh0Triangles.Count(), meshB.Submesh0Triangles.Count());
            Assert.Equal(meshA.Submesh1Triangles.Count(), meshB.Submesh1Triangles.Count());
            Assert.True(SolidSpriteMesher.VerifyWatertightness(meshA));
        }

        /// <summary>
        /// Scenario ID: AC-5 (180-degree Y-flip safety)
        /// Front cap lies at z = -d/2 with normal (0,0,-1) and CW winding;
        /// back cap lies at z = +d/2 with normal (0,0,+1) and reversed CW winding.
        /// </summary>
        [Fact]
        public void AC5_FrontAndBackCaps_HaveOppositeZPositionsNormalsAndFlipSafeWinding()
        {
            const float depth = 0.5f;
            const float halfDepth = depth * 0.5f;
            var mask = new PixelMask(4, 4, MakeSolidMask(4, 4));
            var options = DefaultOptions(splitSides: true, useEarcut: false, depth: depth);

            var mesh = SolidSpriteMesher.Generate(mask, options);
            Assert.True(SolidSpriteMesher.VerifyWatertightness(mesh));

            int frontTris = 0;
            int backTris = 0;
            var capTris = mesh.Submesh0Triangles;
            for (int t = 0; t < capTris.Count(); t += 3)
            {
                int i0 = capTris[t];
                int i1 = capTris[t + 1];
                int i2 = capTris[t + 2];

                Vector3f a = mesh.Vertices[i0];
                Vector3f b = mesh.Vertices[i1];
                Vector3f c = mesh.Vertices[i2];

                float nz = mesh.Normals[i0].Z;
                Assert.Equal(nz, mesh.Normals[i1].Z, 5);
                Assert.Equal(nz, mesh.Normals[i2].Z, 5);

                float crossZ = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

                if (nz < 0f)
                {
                    frontTris++;
                    Assert.Equal(-1f, nz, 5);
                    Assert.Equal(-halfDepth, a.Z, 5);
                    Assert.Equal(-halfDepth, b.Z, 5);
                    Assert.Equal(-halfDepth, c.Z, 5);
                    Assert.True(crossZ < 0f, $"Front cap tri must have CW winding (crossZ < 0), got {crossZ}");
                }
                else
                {
                    backTris++;
                    Assert.Equal(1f, nz, 5);
                    Assert.Equal(halfDepth, a.Z, 5);
                    Assert.Equal(halfDepth, b.Z, 5);
                    Assert.Equal(halfDepth, c.Z, 5);
                    Assert.True(crossZ > 0f, $"Back cap tri must have reversed CW winding (crossZ > 0), got {crossZ}");
                }
            }

            Assert.True(frontTris > 0 && backTris > 0);
            Assert.Equal(frontTris, backTris);
        }

        [Fact]
        public void Watertightness_HoldsFor1PxStem_CheckerboardSaddle_NestedHoleRing_AndLShape()
        {
            var options = DefaultOptions(splitSides: false, useEarcut: false, depth: 0.2f);

            var stem = new PixelMask(1, 5, MakeSolidMask(1, 5));
            Assert.True(SolidSpriteMesher.VerifyWatertightness(SolidSpriteMesher.Generate(stem, options)));

            var saddle = new PixelMask(2, 2, MakeMaskFromRows(2, 2, (x, y) => x == y));
            Assert.True(SolidSpriteMesher.VerifyWatertightness(SolidSpriteMesher.Generate(saddle, options)));

            var ring = new PixelMask(7, 7, MakeMaskFromRows(7, 7, (x, y) =>
                x == 0 || x == 6 || y == 0 || y == 6 || (x == 3 && y == 3)));
            Assert.True(SolidSpriteMesher.VerifyWatertightness(SolidSpriteMesher.Generate(ring, options)));

            var lShape = new PixelMask(5, 5, MakeMaskFromRows(5, 5, (x, y) => x < 2 || y < 2));
            Assert.True(SolidSpriteMesher.VerifyWatertightness(SolidSpriteMesher.Generate(lShape, options)));
        }

        [Theory]
        [InlineData(63)]
        [InlineData(64)]
        [InlineData(65)]
        [InlineData(130)]
        public void BitmaskGrid_PackBottomUp_RespectsWordStrideAndZerosUnusedHighBits(int width)
        {
            const int height = 3;
            var alpha = MakeSolidMask(width, height, 255);
            var grid = BitmaskGrid.PackBottomUp(alpha, width, height, 128);

            int expectedWordsPerRow = (width + 63) >> 6;
            ulong expectedLastMask = (width & 63) == 0 ? ~0UL : (1UL << (width & 63)) - 1UL;

            Assert.Equal(width, grid.Width);
            Assert.Equal(height, grid.Height);
            Assert.Equal(expectedWordsPerRow, grid.WordsPerRow);
            Assert.Equal(expectedLastMask, grid.LastWordMask);

            for (int r = 0; r < height; r++)
            {
                for (int w = 0; w < expectedWordsPerRow - 1; w++)
                {
                    Assert.Equal(~0UL, grid.Words[r * expectedWordsPerRow + w]);
                }

                ulong lastWord = grid.Words[r * expectedWordsPerRow + (expectedWordsPerRow - 1)];
                Assert.Equal(expectedLastMask, lastWord);
                Assert.Equal(0UL, lastWord & ~expectedLastMask);
            }
        }

        [Fact]
        public void BitOps_TrailingZeroCount_HandlesBoundariesWithout64BitShiftWraparound()
        {
            Assert.Equal(0, BitOps.TrailingZeroCount(1UL));
            Assert.Equal(1, BitOps.TrailingZeroCount(0b1010UL));
            Assert.Equal(32, BitOps.TrailingZeroCount(1UL << 32));
            Assert.Equal(63, BitOps.TrailingZeroCount(1UL << 63));
            Assert.Equal(64, BitOps.TrailingZeroCount(0UL));
        }

        [Fact]
        public void DualAxisGreedyMesher_SelectsMinimumPartitionAcrossHorizontalAndVerticalCombs()
        {
            var hAlpha = MakeMaskFromRows(8, 7, (x, y) => y % 2 == 0);
            var hGrid = BitmaskGrid.PackBottomUp(hAlpha, 8, 7, 128);
            var hRects = DualAxisGreedyMesher.Partition(hGrid);
            Assert.Equal(4, hRects.Count);

            var vAlpha = MakeMaskFromRows(7, 8, (x, y) => x % 2 == 0);
            var vGrid = BitmaskGrid.PackBottomUp(vAlpha, 7, 8, 128);
            var vRects = DualAxisGreedyMesher.Partition(vGrid);
            Assert.Equal(4, vRects.Count);
        }

        [Fact]
        public void TJunctionStitcher_EliminatesTJunctionsOnTShape_AndProducesWatertightMesh()
        {
            var alpha = MakeMaskFromRows(6, 6, (x, y) => y >= 4 || (x >= 2 && x < 4));
            var grid = BitmaskGrid.PackBottomUp(alpha, 6, 6, 128);
            var caps = DualAxisGreedyMesher.Partition(grid);
            var walls = WallExtractor.ExtractMergedWalls(grid);

            var stitchedCaps = TJunctionStitcher.StitchAndTriangulate(caps, walls);
            var splitWalls = TJunctionStitcher.SplitWallsAtCapVertices(walls, caps);
            Assert.True(stitchedCaps.Triangles.Count() > 0);
            Assert.True(splitWalls.Count >= walls.Count);

            var mesh = MeshBuilder.Build(stitchedCaps, splitWalls, DefaultOptions(splitSides: true, useEarcut: false));
            Assert.True(SolidSpriteMesher.VerifyWatertightness(mesh));
        }

        [Fact]
        public void EarcutCaps_KillSwitch_ProducesWatertightMeshOnHolesAndCheckerboardSaddles()
        {
            var options = DefaultOptions(splitSides: true, useEarcut: true, depth: 0.2f);

            var ring = new PixelMask(6, 6, MakeMaskFromRows(6, 6, (x, y) =>
                x == 0 || x == 5 || y == 0 || y == 5));
            var ringGrid = BitmaskGrid.PackBottomUp(ring.Alpha, 6, 6, options.AlphaCutoffByte);
            var ringCap = EarcutCaps.Triangulate(ringGrid);
            Assert.True(ringCap.Triangles.Count() > 0);

            var ringMesh = SolidSpriteMesher.Generate(ring, options);
            Assert.True(SolidSpriteMesher.VerifyWatertightness(ringMesh));
            Assert.Equal(2, ringMesh.SubmeshCount);

            var saddle = new PixelMask(2, 2, MakeMaskFromRows(2, 2, (x, y) => x == y));
            var saddleMesh = SolidSpriteMesher.Generate(saddle, options);
            Assert.True(SolidSpriteMesher.VerifyWatertightness(saddleMesh));
        }

        [Fact]
        public void EmptyAlphaMask_ReturnsZeroVerticesAndTriangles_NeverSilentFallbackQuad()
        {
            var emptyMask = new PixelMask(8, 8, MakeSolidMask(8, 8, 0));
            var belowCutoffMask = new PixelMask(8, 8, MakeSolidMask(8, 8, 127));
            var options = DefaultOptions(splitSides: false, useEarcut: false);

            var emptyGrid = BitmaskGrid.PackBottomUp(emptyMask.Alpha, 8, 8, options.AlphaCutoffByte);
            Assert.Empty(DualAxisGreedyMesher.Partition(emptyGrid));
            Assert.Empty(WallExtractor.ExtractMergedWalls(emptyGrid));

            var meshEmpty = SolidSpriteMesher.Generate(emptyMask, options);
            Assert.Empty(meshEmpty.Vertices);
            Assert.Empty(meshEmpty.Submesh0Triangles);
            Assert.Empty(meshEmpty.Submesh1Triangles);

            var meshBelow = SolidSpriteMesher.Generate(belowCutoffMask, options);
            Assert.Empty(meshBelow.Vertices);
            Assert.Empty(meshBelow.Submesh0Triangles);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SolidSpriteMesher_Generate_WiringSeam_EndToEndWorksForBothGreedyAndEarcut(bool useEarcut)
        {
            var alpha = MakeMaskFromRows(8, 8, (x, y) =>
                (x >= 1 && x <= 6 && y >= 1 && y <= 6 && !(x >= 3 && x <= 4 && y >= 3 && y <= 4)) ||
                (x == 0 && y == 3));
            var mask = new PixelMask(8, 8, alpha);
            var options = DefaultOptions(splitSides: true, useEarcut: useEarcut, depth: 0.35f);

            var mesh = SolidSpriteMesher.Generate(mask, options);

            Assert.True(mesh.Vertices.Count() > 0);
            Assert.True(mesh.Submesh0Triangles.Count() > 0);
            Assert.True(mesh.Submesh1Triangles.Count() > 0);
            Assert.Equal(2, mesh.SubmeshCount);
            Assert.True(SolidSpriteMesher.VerifyWatertightness(mesh));
            Assert.False(string.IsNullOrWhiteSpace(SolidSpriteMesher.ComputeDeterministicHash(mesh)));
        }
    }

    public class Slice2ContractTests
    {
        private const double PointEpsTexels = 0.01;
        private const double BilinearEpsTexels = 0.5;
        private const double AffineResidualMax = 1e-4;
        private const double UvFloatTol = 1e-6;

        private static PixelMask CreateSolidMask(int width, int height)
        {
            var alpha = new byte[width * height];
            for (int i = 0; i < alpha.Length; i++)
            {
                alpha[i] = 255;
            }
            return new PixelMask(width, height, alpha);
        }

        private static PixelMask CreateRectMask(int width, int height, int xMin, int yMin, int xMax, int yMax)
        {
            var alpha = new byte[width * height];
            for (int y = yMin; y < yMax; y++)
            {
                for (int x = xMin; x < xMax; x++)
                {
                    alpha[y * width + x] = 255;
                }
            }
            return new PixelMask(width, height, alpha);
        }

        private static void AssertAllUvsInsideSubRect(
            in MeshData mesh,
            int rectX,
            int rectY,
            int spriteW,
            int spriteH,
            int texW,
            int texH,
            double epsTexels)
        {
            Assert.NotNull(mesh.Uvs);
            Assert.True(mesh.Uvs.Length > 0, "Generated mesh must emit non-empty UVs.");

            double uMin = (rectX + epsTexels) / texW;
            double uMax = (rectX + spriteW - epsTexels) / texW;
            double vMin = (rectY + epsTexels) / texH;
            double vMax = (rectY + spriteH - epsTexels) / texH;

            for (int i = 0; i < mesh.Uvs.Length; i++)
            {
                double u = mesh.Uvs[i].X;
                double v = mesh.Uvs[i].Y;

                Assert.True(
                    u >= uMin - UvFloatTol && u <= uMax + UvFloatTol,
                    $"Vertex {i} U={u:G9} escaped clamped sub-rect [{uMin:G9}, {uMax:G9}].");
                Assert.True(
                    v >= vMin - UvFloatTol && v <= vMax + UvFloatTol,
                    $"Vertex {i} V={v:G9} escaped clamped sub-rect [{vMin:G9}, {vMax:G9}].");
            }
        }

        [Theory]
        [InlineData(UvFilterMode.Point, PointEpsTexels)]
        [InlineData(UvFilterMode.Bilinear, BilinearEpsTexels)]
        public void Ac1_SubRectIsolation_FullSprite_MapsAllVerticesStrictlyInsideSubRect(
            UvFilterMode mode,
            double epsTexels)
        {
            const int spriteW = 16;
            const int spriteH = 16;
            const int rectX = 64;
            const int rectY = 128;
            const int sheetW = 512;
            const int sheetH = 512;

            PixelMask mask = CreateSolidMask(spriteW, spriteH);
            MesherOptions options = MesherOptions.Default;
            options.FilterMode = mode;

            AffineUvTransform atlas = AffineAtlasSolver.FromSubRect(rectX, rectY, sheetW, sheetH);
            MeshData mesh = SolidSpriteMesher.Generate(mask, options, atlas);

            AssertAllUvsInsideSubRect(mesh, rectX, rectY, spriteW, spriteH, sheetW, sheetH, epsTexels);
        }

        [Theory]
        [InlineData(UvFilterMode.Point, PointEpsTexels)]
        [InlineData(UvFilterMode.Bilinear, BilinearEpsTexels)]
        public void Ac1_SubRectIsolation_InsetSilhouette_MapsAllVerticesStrictlyInsideSubRect(
            UvFilterMode mode,
            double epsTexels)
        {
            const int spriteW = 16;
            const int spriteH = 16;
            const int rectX = 64;
            const int rectY = 128;
            const int sheetW = 512;
            const int sheetH = 512;

            PixelMask mask = CreateRectMask(spriteW, spriteH, 3, 4, 13, 12);
            MesherOptions options = MesherOptions.Default;
            options.FilterMode = mode;

            AffineUvTransform atlas = AffineAtlasSolver.FromSubRect(rectX, rectY, sheetW, sheetH);
            MeshData mesh = SolidSpriteMesher.Generate(mask, options, atlas);

            AssertAllUvsInsideSubRect(mesh, rectX, rectY, spriteW, spriteH, sheetW, sheetH, epsTexels);
        }

        [Theory]
        [InlineData(CardinalNormal.Left, 4, 6, 4, 8, UvFilterMode.Point, 4.5 / 16.0, 6.01 / 16.0, 4.5 / 16.0, 7.99 / 16.0)]
        [InlineData(CardinalNormal.Right, 10, 6, 10, 8, UvFilterMode.Point, 9.5 / 16.0, 6.01 / 16.0, 9.5 / 16.0, 7.99 / 16.0)]
        [InlineData(CardinalNormal.Bottom, 4, 6, 10, 6, UvFilterMode.Point, 4.01 / 16.0, 6.5 / 16.0, 9.99 / 16.0, 6.5 / 16.0)]
        [InlineData(CardinalNormal.Top, 4, 8, 10, 8, UvFilterMode.Point, 4.01 / 16.0, 7.5 / 16.0, 9.99 / 16.0, 7.5 / 16.0)]
        [InlineData(CardinalNormal.Left, 4, 6, 4, 8, UvFilterMode.Bilinear, 4.5 / 16.0, 6.5 / 16.0, 4.5 / 16.0, 7.5 / 16.0)]
        [InlineData(CardinalNormal.Right, 10, 6, 10, 8, UvFilterMode.Bilinear, 9.5 / 16.0, 6.5 / 16.0, 9.5 / 16.0, 7.5 / 16.0)]
        [InlineData(CardinalNormal.Bottom, 4, 6, 10, 6, UvFilterMode.Bilinear, 4.5 / 16.0, 6.5 / 16.0, 9.5 / 16.0, 6.5 / 16.0)]
        [InlineData(CardinalNormal.Top, 4, 8, 10, 8, UvFilterMode.Bilinear, 4.5 / 16.0, 7.5 / 16.0, 9.5 / 16.0, 7.5 / 16.0)]
        public void A02_UvClamper_WallEndpoints_AppliesOpcInsetAndLongitudinalClamp(
            CardinalNormal normal,
            int x0,
            int y0,
            int x1,
            int y1,
            UvFilterMode mode,
            double expStartU,
            double expStartV,
            double expEndU,
            double expEndV)
        {
            const int w = 16;
            const int h = 16;
            var wall = new WallRun(x0, y0, x1, y1, normal);

            UvClamper.ComputeWallUvEndpoints(wall, w, h, mode, out Vector2f uvStart, out Vector2f uvEnd);

            Assert.InRange(Math.Abs(uvStart.X - expStartU), 0.0, UvFloatTol);
            Assert.InRange(Math.Abs(uvStart.Y - expStartV), 0.0, UvFloatTol);
            Assert.InRange(Math.Abs(uvEnd.X - expEndU), 0.0, UvFloatTol);
            Assert.InRange(Math.Abs(uvEnd.Y - expEndV), 0.0, UvFloatTol);

            (Vector2f tupleStart, Vector2f tupleEnd) = UvClamper.ComputeSideWallUvs(wall, w, h, mode);
            Assert.InRange(Math.Abs(tupleStart.X - expStartU), 0.0, UvFloatTol);
            Assert.InRange(Math.Abs(tupleStart.Y - expStartV), 0.0, UvFloatTol);
            Assert.InRange(Math.Abs(tupleEnd.X - expEndU), 0.0, UvFloatTol);
            Assert.InRange(Math.Abs(tupleEnd.Y - expEndV), 0.0, UvFloatTol);
        }

        [Theory]
        [InlineData(CardinalNormal.Bottom, 5, 3, 6, 3, 5.5 / 16.0, 3.5 / 16.0)]
        [InlineData(CardinalNormal.Top, 5, 4, 6, 4, 5.5 / 16.0, 3.5 / 16.0)]
        [InlineData(CardinalNormal.Left, 5, 3, 5, 4, 5.5 / 16.0, 3.5 / 16.0)]
        [InlineData(CardinalNormal.Right, 6, 3, 6, 4, 5.5 / 16.0, 3.5 / 16.0)]
        public void A02_UvClamper_OnePixelStem_BilinearCollapsesToTexelCenterWithoutInversion(
            CardinalNormal normal,
            int x0,
            int y0,
            int x1,
            int y1,
            double expU,
            double expV)
        {
            var wall = new WallRun(x0, y0, x1, y1, normal);
            UvClamper.ComputeWallUvEndpoints(wall, 16, 16, UvFilterMode.Bilinear, out Vector2f uvStart, out Vector2f uvEnd);

            Assert.True(uvStart.X <= uvEnd.X, "Horizontal interval must not invert.");
            Assert.True(uvStart.Y <= uvEnd.Y, "Vertical interval must not invert.");
            Assert.InRange(Math.Abs(uvStart.X - expU), 0.0, UvFloatTol);
            Assert.InRange(Math.Abs(uvStart.Y - expV), 0.0, UvFloatTol);
            Assert.InRange(Math.Abs(uvEnd.X - expU), 0.0, UvFloatTol);
            Assert.InRange(Math.Abs(uvEnd.Y - expV), 0.0, UvFloatTol);
        }

        [Fact]
        public void A02_UvClamper_ComputeCapUv_ClampsOnlyExposedBoundaryEdges()
        {
            Vector2f interior = UvClamper.ComputeCapUv(8f, 8f, 16, 16, UvFilterMode.Bilinear, BoundaryMask.None);
            Assert.InRange(Math.Abs(interior.X - 0.5), 0.0, UvFloatTol);
            Assert.InRange(Math.Abs(interior.Y - 0.5), 0.0, UvFloatTol);

            Vector2f pointCornerMin = UvClamper.ComputeCapUv(
                0f, 0f, 16, 16, UvFilterMode.Point, BoundaryMask.Left | BoundaryMask.Bottom);
            Assert.InRange(Math.Abs(pointCornerMin.X - 0.01 / 16.0), 0.0, UvFloatTol);
            Assert.InRange(Math.Abs(pointCornerMin.Y - 0.01 / 16.0), 0.0, UvFloatTol);

            Vector2f bilinearCornerMax = UvClamper.ComputeCapUv(
                16f, 16f, 16, 16, UvFilterMode.Bilinear, BoundaryMask.Right | BoundaryMask.Top);
            Assert.InRange(Math.Abs(bilinearCornerMax.X - 15.5 / 16.0), 0.0, UvFloatTol);
            Assert.InRange(Math.Abs(bilinearCornerMax.Y - 15.5 / 16.0), 0.0, UvFloatTol);
        }

        [Fact]
        public void A02_Precision4096Atlas_PointClampClearsFloat32UlpNoiseFloor()
        {
            const int spriteW = 16;
            const int spriteH = 16;
            const int rectX = 3072;
            const int rectY = 3584;
            const int atlasW = 4096;
            const int atlasH = 4096;

            PixelMask mask = CreateSolidMask(spriteW, spriteH);
            MesherOptions options = MesherOptions.Default;
            options.FilterMode = UvFilterMode.Point;

            AffineUvTransform atlas = AffineAtlasSolver.FromSubRect(rectX, rectY, atlasW, atlasH);
            MeshData mesh = SolidSpriteMesher.Generate(mask, options, atlas);

            double rawUMin = (double)rectX / atlasW;
            double rawUMax = (double)(rectX + spriteW) / atlasW;
            double rawVMin = (double)rectY / atlasH;
            double rawVMax = (double)(rectY + spriteH) / atlasH;

            Assert.True(mesh.Uvs.Length > 0);
            for (int i = 0; i < mesh.Uvs.Length; i++)
            {
                Assert.True(mesh.Uvs[i].X > rawUMin && mesh.Uvs[i].X < rawUMax,
                    $"4096 atlas U={mesh.Uvs[i].X:G9} touched or crossed [{rawUMin:G9}, {rawUMax:G9}].");
                Assert.True(mesh.Uvs[i].Y > rawVMin && mesh.Uvs[i].Y < rawVMax,
                    $"4096 atlas V={mesh.Uvs[i].Y:G9} touched or crossed [{rawVMin:G9}, {rawVMax:G9}].");
            }
        }

        [Fact]
        public void A02_AffineAtlasSolver_RotatedTranslatedScaledSolve_AndNonCommutativeClampOrder()
        {
            const int spriteW = 16;
            const int spriteH = 16;
            const int atlasW = 512;
            const int atlasH = 512;

            static Vector2f ExpectedPackedUv(double px, double py)
            {
                double u = (128.0 + 2.0 * (16.0 - py)) / atlasW;
                double v = (256.0 + 2.0 * px) / atlasH;
                return new Vector2f((float)u, (float)v);
            }

            Vector2f[] localPts =
            {
                new Vector2f(0f, 0f),
                new Vector2f(16f, 0f),
                new Vector2f(0f, 16f),
                new Vector2f(16f, 16f),
                new Vector2f(5f, 11f)
            };
            Vector2f[] packedUvs = new Vector2f[localPts.Length];
            for (int i = 0; i < localPts.Length; i++)
            {
                packedUvs[i] = ExpectedPackedUv(localPts[i].X, localPts[i].Y);
            }

            AffineUvTransform t = AffineAtlasSolver.Solve(localPts, packedUvs);

            Assert.True(t.MaxResidual < AffineResidualMax, $"MaxResidual={t.MaxResidual} exceeded {AffineResidualMax}.");

            Vector2f probe = AffineAtlasSolver.Transform(t, 5f, 11f);
            double expU = (128.0 + 2.0 * (16.0 - 11.0)) / atlasW;
            double expV = (256.0 + 2.0 * 5.0) / atlasH;
            Assert.InRange(Math.Abs(probe.X - expU), 0.0, AffineResidualMax);
            Assert.InRange(Math.Abs(probe.Y - expV), 0.0, AffineResidualMax);

            Vector2f clampedMin = UvClamper.ClampLocalPoint(0f, 0f, spriteW, spriteH, UvFilterMode.Bilinear);
            Vector2f clampedMax = UvClamper.ClampLocalPoint(16f, 16f, spriteW, spriteH, UvFilterMode.Bilinear);
            Assert.InRange(Math.Abs(clampedMin.X - 0.5), 0.0, UvFloatTol);
            Assert.InRange(Math.Abs(clampedMin.Y - 0.5), 0.0, UvFloatTol);
            Assert.InRange(Math.Abs(clampedMax.X - 15.5), 0.0, UvFloatTol);
            Assert.InRange(Math.Abs(clampedMax.Y - 15.5), 0.0, UvFloatTol);

            PixelMask mask = CreateSolidMask(spriteW, spriteH);
            MesherOptions options = MesherOptions.Default;
            options.FilterMode = UvFilterMode.Bilinear;

            MeshData mesh = SolidSpriteMesher.Generate(mask, options, t);
            double uMin = (128.0 + 1.0) / atlasW;
            double uMax = (160.0 - 1.0) / atlasW;
            double vMin = (256.0 + 1.0) / atlasH;
            double vMax = (288.0 - 1.0) / atlasH;

            Assert.True(mesh.Uvs.Length > 0);
            for (int i = 0; i < mesh.Uvs.Length; i++)
            {
                Assert.True(
                    mesh.Uvs[i].X >= uMin - UvFloatTol && mesh.Uvs[i].X <= uMax + UvFloatTol,
                    $"Rotated atlas U={mesh.Uvs[i].X:G9} escaped [{uMin:G9}, {uMax:G9}].");
                Assert.True(
                    mesh.Uvs[i].Y >= vMin - UvFloatTol && mesh.Uvs[i].Y <= vMax + UvFloatTol,
                    $"Rotated atlas V={mesh.Uvs[i].Y:G9} escaped [{vMin:G9}, {vMax:G9}].");
            }
        }

        [Fact]
        public void A02_AffineAtlasSolver_DegenerateCollinearGuard_AndFromSubRectMapping()
        {
            AffineUvTransform subRect = AffineAtlasSolver.FromSubRect(64, 128, 512, 512);
            Vector2f mapped = AffineAtlasSolver.Transform(subRect, 8f, 4f);
            Assert.InRange(Math.Abs(mapped.X - (64.0 + 8.0) / 512.0), 0.0, UvFloatTol);
            Assert.InRange(Math.Abs(mapped.Y - (128.0 + 4.0) / 512.0), 0.0, UvFloatTol);

            Vector2f[] collinearPts =
            {
                new Vector2f(0f, 0f),
                new Vector2f(4f, 4f),
                new Vector2f(8f, 8f)
            };
            Vector2f[] collinearUvs =
            {
                new Vector2f(0.1f, 0.1f),
                new Vector2f(0.2f, 0.2f),
                new Vector2f(0.3f, 0.3f)
            };

            try
            {
                AffineUvTransform fallback = AffineAtlasSolver.Solve(collinearPts, collinearUvs);
                Assert.True(float.IsFinite(fallback.M00) && float.IsFinite(fallback.M01));
                Assert.True(float.IsFinite(fallback.M10) && float.IsFinite(fallback.M11));
                Assert.True(float.IsFinite(fallback.Bx) && float.IsFinite(fallback.By));
            }
            catch (ArgumentException)
            {
            }

            Vector2f[] twoPts = { new Vector2f(0f, 0f), new Vector2f(8f, 0f) };
            Vector2f[] twoUvs = { new Vector2f(0f, 0f), new Vector2f(0.5f, 0f) };
            try
            {
                AffineUvTransform fallback2 = AffineAtlasSolver.Solve(twoPts, twoUvs);
                Assert.True(float.IsFinite(fallback2.M00) && float.IsFinite(fallback2.M11));
            }
            catch (ArgumentException)
            {
            }
        }

        [Fact]
        public void Ac5_DeterministicHash_WithAtlasAndFilterModes_IsByteIdenticalAndWired()
        {
            PixelMask mask = CreateRectMask(16, 16, 2, 2, 14, 14);
            AffineUvTransform atlas = AffineAtlasSolver.FromSubRect(64, 128, 512, 512);

            MesherOptions pointOpts = MesherOptions.Default;
            pointOpts.FilterMode = UvFilterMode.Point;

            MesherOptions bilinearOpts = MesherOptions.Default;
            bilinearOpts.FilterMode = UvFilterMode.Bilinear;

            MeshData run1 = SolidSpriteMesher.Generate(mask, pointOpts, atlas);
            MeshData run2 = SolidSpriteMesher.Generate(mask, pointOpts, atlas);
            MeshData bilinearRun = SolidSpriteMesher.Generate(mask, bilinearOpts, atlas);
            MeshData unmappedRun = SolidSpriteMesher.Generate(mask, pointOpts);

            string hash1 = SolidSpriteMesher.ComputeDeterministicHash(run1);
            string hash2 = SolidSpriteMesher.ComputeDeterministicHash(run2);
            string hashBilinear = SolidSpriteMesher.ComputeDeterministicHash(bilinearRun);
            string hashUnmapped = SolidSpriteMesher.ComputeDeterministicHash(unmappedRun);

            Assert.False(string.IsNullOrWhiteSpace(hash1));
            Assert.Equal(hash1, hash2);
            Assert.NotEqual(hash1, hashBilinear);
            Assert.NotEqual(hash1, hashUnmapped);
        }
    }

    public sealed class Slice4ContractTests
    {
        [Fact]
        public void ExtractSimplifiedLoops_SmoothCircle_ReturnsSingleClosedNonIntersectingLoop()
        {
            const int size = 32;
            byte[] alpha = BuildCircleAlpha(size, centerX: 16f, centerY: 16f, radius: 12f);

            IReadOnlyList<ContourLoop> loops = SmoothContourBuilder.ExtractSimplifiedLoops(
                alpha, size, size, cutoff: 128, rdpEpsilonPx: 0.75f);

            Assert.Single(loops);
            ContourLoop loop = loops[0];
            Assert.False(loop.IsHole);
            Assert.True(loop.Points.Length >= 6, $"Expected >= 6 vertices for circle, got {loop.Points.Length}");
            Assert.True(loop.Points.Length < 48, $"Expected RDP simplification below pixel perimeter, got {loop.Points.Length}");
            Assert.True(MathF.Abs(loop.SignedArea) >= 1e-5f);
            Assert.False(HasSelfIntersection(loop.Points));
        }

        [Fact]
        public void ExtractSimplifiedLoops_RingWithHole_ReturnsOuterAndHoleWithOppositeSignedArea()
        {
            const int size = 32;
            byte[] alpha = BuildRingAlpha(size, centerX: 16f, centerY: 16f, outerR: 12f, innerR: 5f);

            IReadOnlyList<ContourLoop> loops = SmoothContourBuilder.ExtractSimplifiedLoops(
                alpha, size, size, cutoff: 128, rdpEpsilonPx: 0.75f);

            Assert.Equal(2, loops.Count);
            ContourLoop outer = Assert.Single(loops, l => !l.IsHole);
            ContourLoop hole = Assert.Single(loops, l => l.IsHole);

            Assert.True(outer.Points.Length >= 3);
            Assert.True(hole.Points.Length >= 3);
            Assert.True(outer.SignedArea * hole.SignedArea < 0f,
                $"Outer ({outer.SignedArea}) and hole ({hole.SignedArea}) must have opposite signed-area signs.");
            Assert.False(HasSelfIntersection(outer.Points));
            Assert.False(HasSelfIntersection(hole.Points));
        }

        [Fact]
        public void ExtractSimplifiedLoops_EmptyAlphaMask_ReturnsZeroLoopsWithoutFallbackQuad()
        {
            byte[] empty = new byte[32 * 32];

            IReadOnlyList<ContourLoop> loops = SmoothContourBuilder.ExtractSimplifiedLoops(
                empty, 32, 32, cutoff: 128, rdpEpsilonPx: 0.75f);

            Assert.Empty(loops);
        }

        [Fact]
        public void GenerateSmooth_SolidCircleSingleSubmesh_IsWatertightWithValidCapsAndSideNormals()
        {
            const int size = 32;
            byte[] alpha = BuildCircleAlpha(size, 16f, 16f, 12f);
            var mask = new PixelMask(size, size, alpha);
            var options = MesherOptions.Default;
            options.ExtrusionDepth = 0.2f;
            options.AlphaCutoffByte = 128;
            options.UseEarcutCaps = true;
            options.SplitSideSubmesh = false;
            AffineUvTransform atlas = AffineAtlasSolver.FromSubRect(0, 0, size, size);

            MeshData mesh = SmoothContourBuilder.GenerateSmooth(in mask, in options, in atlas);

            Assert.True(SolidSpriteMesher.VerifyWatertightness(in mesh));
            Assert.Equal(1, mesh.SubmeshCount);
            AssertMeshCapAndSideGeometry(in mesh, options.ExtrusionDepth);
        }

        [Fact]
        public void GenerateSmooth_RingWithHoleSplitSubmesh_IsWatertightWithTwoSubmeshes()
        {
            const int size = 32;
            byte[] alpha = BuildRingAlpha(size, 16f, 16f, outerR: 12f, innerR: 5f);
            var mask = new PixelMask(size, size, alpha);
            var options = MesherOptions.Default;
            options.ExtrusionDepth = 0.25f;
            options.AlphaCutoffByte = 128;
            options.UseEarcutCaps = true;
            options.SplitSideSubmesh = true;
            AffineUvTransform atlas = AffineAtlasSolver.FromSubRect(0, 0, size, size);

            MeshData mesh = SmoothContourBuilder.GenerateSmooth(in mask, in options, in atlas);

            Assert.True(SolidSpriteMesher.VerifyWatertightness(in mesh));
            Assert.Equal(2, mesh.SubmeshCount);
            AssertMeshCapAndSideGeometry(in mesh, options.ExtrusionDepth);
        }

        [Fact]
        public void GenerateSmooth_SubRectAtlas_IsolatesAllUvsWithinClampedSubRect()
        {
            const int spriteSize = 32;
            const int sheetSize = 512;
            const int rectX = 64;
            const int rectY = 128;

            byte[] alpha = BuildCircleAlpha(spriteSize, 16f, 16f, 12f);
            var mask = new PixelMask(spriteSize, spriteSize, alpha);
            var options = MesherOptions.Default;
            options.AlphaCutoffByte = 128;
            options.FilterMode = UvFilterMode.Bilinear;
            AffineUvTransform atlas = AffineAtlasSolver.FromSubRect(rectX, rectY, sheetSize, sheetSize);

            MeshData mesh = SmoothContourBuilder.GenerateSmooth(in mask, in options, in atlas);

            float uMin = (rectX + 0.5f) / sheetSize;
            float uMax = (rectX + spriteSize - 0.5f) / sheetSize;
            float vMin = (rectY + 0.5f) / sheetSize;
            float vMax = (rectY + spriteSize - 0.5f) / sheetSize;

            Assert.NotEmpty(mesh.Uvs);
            foreach (Vector2f uv in mesh.Uvs)
            {
                Assert.True(uv.X >= uMin - 1e-5f && uv.X <= uMax + 1e-5f,
                    $"UV.X {uv.X} escaped clamped sub-rect [{uMin}, {uMax}].");
                Assert.True(uv.Y >= vMin - 1e-5f && uv.Y <= vMax + 1e-5f,
                    $"UV.Y {uv.Y} escaped clamped sub-rect [{vMin}, {vMax}].");
            }
        }

        [Fact]
        public void GenerateSmooth_RepeatedCalls_ProduceByteIdenticalDeterministicHash()
        {
            const int size = 32;
            byte[] alpha = BuildRingAlpha(size, 16f, 16f, 12f, 5f);
            var mask = new PixelMask(size, size, alpha);
            var options = MesherOptions.Default;
            options.AlphaCutoffByte = 128;
            options.SplitSideSubmesh = true;
            AffineUvTransform atlas = AffineAtlasSolver.FromSubRect(64, 128, 512, 512);

            MeshData first = SmoothContourBuilder.GenerateSmooth(in mask, in options, in atlas);
            MeshData second = SmoothContourBuilder.GenerateSmooth(in mask, in options, in atlas);

            Assert.Equal(
                SolidSpriteMesher.ComputeDeterministicHash(in first),
                SolidSpriteMesher.ComputeDeterministicHash(in second));
        }

        [Fact]
        public void DilateEdgeColors_OpaqueCenterWithTransparentBorder_PropagatesRgbAndPreservesAlpha()
        {
            const int size = 16;
            var pixels = new Rgba32[size * size];
            for (int y = 6; y <= 9; y++)
            {
                for (int x = 6; x <= 9; x++)
                {
                    pixels[y * size + x] = new Rgba32(255, 0, 0, 255);
                }
            }

            pixels[6 * size + 5] = new Rgba32(0, 0, 0, 10);
            pixels[7 * size + 5] = new Rgba32(0, 0, 0, 0);

            AlphaBleedDilation.DilateEdgeColors(pixels, size, size, bleedRadiusPx: 4, alphaMinByte: 16);

            Rgba32 fringeTen = pixels[6 * size + 5];
            Assert.Equal(255, fringeTen.R);
            Assert.Equal(0, fringeTen.G);
            Assert.Equal(0, fringeTen.B);
            Assert.Equal(10, fringeTen.A);

            Rgba32 fringeZero = pixels[7 * size + 5];
            Assert.Equal(255, fringeZero.R);
            Assert.Equal(0, fringeZero.G);
            Assert.Equal(0, fringeZero.B);
            Assert.Equal(0, fringeZero.A);

            Rgba32 farCorner = pixels[0];
            Assert.Equal(new Rgba32(0, 0, 0, 0), farCorner);
        }

        [Fact]
        public void DilateEdgeColors_AllPixelsBelowAlphaMin_IsPureNoOp()
        {
            const int size = 8;
            var pixels = new Rgba32[size * size];
            var snapshot = new Rgba32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                var px = new Rgba32((byte)(i * 3), (byte)(i * 5), (byte)(i * 7), (byte)(i % 16));
                pixels[i] = px;
                snapshot[i] = px;
            }

            AlphaBleedDilation.DilateEdgeColors(pixels, size, size, bleedRadiusPx: 4, alphaMinByte: 16);

            Assert.Equal(snapshot, pixels);
        }

        private static byte[] BuildCircleAlpha(int size, float centerX, float centerY, float radius)
        {
            var alpha = new byte[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) - centerX;
                    float dy = (y + 0.5f) - centerY;
                    float cov = Math.Clamp((radius + 0.5f) - MathF.Sqrt(dx * dx + dy * dy), 0f, 1f);
                    alpha[y * size + x] = (byte)MathF.Round(cov * 255f);
                }
            }
            return alpha;
        }

        private static byte[] BuildRingAlpha(int size, float centerX, float centerY, float outerR, float innerR)
        {
            var alpha = new byte[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) - centerX;
                    float dy = (y + 0.5f) - centerY;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    float outerCov = Math.Clamp((outerR + 0.5f) - dist, 0f, 1f);
                    float innerCov = Math.Clamp(dist - (innerR - 0.5f), 0f, 1f);
                    alpha[y * size + x] = (byte)MathF.Round(MathF.Min(outerCov, innerCov) * 255f);
                }
            }
            return alpha;
        }

        private static void AssertMeshCapAndSideGeometry(in MeshData mesh, float extrusionDepth)
        {
            float halfD = extrusionDepth * 0.5f;
            bool sawFront = false;
            bool sawBack = false;
            bool sawSide = false;

            for (int i = 0; i < mesh.Vertices.Length; i++)
            {
                Vector3f v = mesh.Vertices[i];
                Vector3f n = mesh.Normals[i];
                Assert.False(float.IsNaN(v.X) || float.IsNaN(v.Y) || float.IsNaN(v.Z));

                if (MathF.Abs(n.Z + 1f) < 1e-3f && MathF.Abs(v.Z + halfD) < 1e-3f)
                {
                    sawFront = true;
                }
                else if (MathF.Abs(n.Z - 1f) < 1e-3f && MathF.Abs(v.Z - halfD) < 1e-3f)
                {
                    sawBack = true;
                }
                else if (MathF.Abs(n.Z) < 1e-3f)
                {
                    float xyLen = MathF.Sqrt(n.X * n.X + n.Y * n.Y);
                    Assert.True(MathF.Abs(xyLen - 1f) < 1e-3f, $"Side normal ({n.X}, {n.Y}, {n.Z}) is not unit XY.");
                    sawSide = true;
                }
            }

            Assert.True(sawFront, "Expected front cap vertices at z = -d/2 with normal (0,0,-1).");
            Assert.True(sawBack, "Expected back cap vertices at z = +d/2 with normal (0,0,+1).");
            Assert.True(sawSide, "Expected side-wall vertices with nz = 0 and unit XY normal.");
        }

        private static bool HasSelfIntersection(Vector2f[] pts)
        {
            int n = pts.Length;
            for (int i = 0; i < n; i++)
            {
                Vector2f a = pts[i];
                Vector2f b = pts[(i + 1) % n];
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue;
                    Vector2f c = pts[j];
                    Vector2f d = pts[(j + 1) % n];
                    if (SegmentsIntersect(a, b, c, d)) return true;
                }
            }
            return false;
        }

        private static bool SegmentsIntersect(Vector2f a, Vector2f b, Vector2f c, Vector2f d)
        {
            static float Cross(Vector2f u, Vector2f v, Vector2f w) =>
                (v.X - u.X) * (w.Y - u.Y) - (v.Y - u.Y) * (w.X - u.X);

            float d1 = Cross(c, d, a);
            float d2 = Cross(c, d, b);
            float d3 = Cross(a, b, c);
            float d4 = Cross(a, b, d);
            return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) &&
                   ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f));
        }
    }
}
