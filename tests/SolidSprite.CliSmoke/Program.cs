using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using SolidSprite.Core;

namespace SolidSprite.CliSmoke
{
    internal static class Program
    {
        private sealed class FixtureSpec
        {
            public string Name { get; set; } = "";
            public PixelMask Mask { get; set; }
            public bool SplitSideSubmesh { get; set; }
            public bool UseEarcutCaps { get; set; }
            public bool SmoothContours { get; set; }
            public UvFilterMode FilterMode { get; set; } = UvFilterMode.Point;
            public AffineUvTransform? AtlasTransform { get; set; }
            public string? TexturePath { get; set; }
            public int RectX { get; set; }
            public int RectY { get; set; }
            public int TexW { get; set; }
            public int TexH { get; set; }
        }

        public static int Main(string[] args)
        {
            int sliceId = 0;
            bool cc0Showcase = false;
            bool complexShowcase = false;
            bool smoothShowcase = false;
            bool uvAtlasCheck = false;
            bool runBench = false;
            string outDir = Path.Combine(".build", "showcase", "slice_0");

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--out-dir" && i + 1 < args.Length)
                {
                    outDir = args[++i];
                }
                else if (args[i] == "--uv-atlas-check")
                {
                    uvAtlasCheck = true;
                }
                else if (args[i] == "--complex-showcase")
                {
                    complexShowcase = true;
                    sliceId = 3;
                    outDir = Path.Combine(".build", "showcase", "complex");
                }
                else if (args[i] == "--bench")
                {
                    runBench = true;
                }
                else if (args[i] == "--smooth-showcase" && i + 1 < args.Length && int.TryParse(args[++i], out int smoothSlice))
                {
                    smoothShowcase = true;
                    sliceId = smoothSlice;
                    outDir = Path.Combine(".build", "showcase", $"slice_{sliceId}");
                }
                else if (args[i] == "--cc0-showcase" && i + 1 < args.Length && int.TryParse(args[++i], out int cc0Slice))
                {
                    cc0Showcase = true;
                    sliceId = cc0Slice;
                    outDir = Path.Combine(".build", "showcase", $"slice_{sliceId}");
                }
                else if (args[i] == "--slice" && i + 1 < args.Length && int.TryParse(args[++i], out int parsed))
                {
                    sliceId = parsed;
                    outDir = Path.Combine(".build", "showcase", $"slice_{sliceId}");
                }
            }

            if (runBench)
            {
                RunLargeSpriteBenchmark();
                return 0;
            }

            Directory.CreateDirectory(outDir);
            foreach (string staleObj in Directory.GetFiles(outDir, "*.obj"))
            {
                File.Delete(staleObj);
            }

            List<FixtureSpec> fixtures = smoothShowcase
                ? BuildSmoothShowcaseFixtures()
                : (complexShowcase
                    ? BuildComplexShowcaseFixtures()
                    : ((uvAtlasCheck || (cc0Showcase && sliceId >= 2))
                        ? BuildUvAtlasFixtures()
                        : (cc0Showcase ? BuildCc0ShowcaseFixtures() : BuildProceduralFixtures())));
            var metricsList = new List<object>();

            foreach (var fixture in fixtures)
            {
                var options = MesherOptions.Default;
                options.SplitSideSubmesh = fixture.SplitSideSubmesh;
                options.UseEarcutCaps = fixture.UseEarcutCaps;
                options.SmoothContours = fixture.SmoothContours;
                options.FilterMode = fixture.FilterMode;

                MeshData meshA = fixture.AtlasTransform.HasValue
                    ? SolidSpriteMesher.Generate(fixture.Mask, options, fixture.AtlasTransform.Value)
                    : SolidSpriteMesher.Generate(fixture.Mask, options);
                MeshData meshB = fixture.AtlasTransform.HasValue
                    ? SolidSpriteMesher.Generate(fixture.Mask, options, fixture.AtlasTransform.Value)
                    : SolidSpriteMesher.Generate(fixture.Mask, options);

                string hashA = SolidSpriteMesher.ComputeDeterministicHash(in meshA);
                string hashB = SolidSpriteMesher.ComputeDeterministicHash(in meshB);
                if (!string.Equals(hashA, hashB, StringComparison.Ordinal))
                {
                    Console.Error.WriteLine($"Determinism failure on fixture '{fixture.Name}'.");
                    return 1;
                }

                if (!SolidSpriteMesher.VerifyWatertightness(in meshA))
                {
                    Console.Error.WriteLine($"Watertightness failure on fixture '{fixture.Name}'.");
                    return 1;
                }

                if ((smoothShowcase || complexShowcase || cc0Showcase) && (meshA.Vertices.Length == 0 || meshA.Diagnostics.CapTriangleCount == 0))
                {
                    Console.Error.WriteLine($"Empty mesh failure on non-empty fixture '{fixture.Name}'.");
                    return 1;
                }

                if (uvAtlasCheck && fixture.TexW > 0 && fixture.TexH > 0)
                {
                    double eps = fixture.FilterMode == UvFilterMode.Point ? 0.01 : 0.5;
                    double uMin = (fixture.RectX + eps) / fixture.TexW;
                    double uMax = (fixture.RectX + fixture.Mask.Width - eps) / fixture.TexW;
                    double vMin = (fixture.RectY + eps) / fixture.TexH;
                    double vMax = (fixture.RectY + fixture.Mask.Height - eps) / fixture.TexH;
                    for (int vi = 0; vi < meshA.Uvs.Length; vi++)
                    {
                        Vector2f uv = meshA.Uvs[vi];
                        if (uv.X < uMin - 1e-6 || uv.X > uMax + 1e-6 || uv.Y < vMin - 1e-6 || uv.Y > vMax + 1e-6)
                        {
                            Console.Error.WriteLine($"UV bleed on '{fixture.Name}' vertex {vi}: ({uv.X}, {uv.Y}) outside [{uMin}, {uMax}]x[{vMin}, {vMax}].");
                            return 1;
                        }
                    }
                }

                string objPath = Path.Combine(outDir, $"{fixture.Name}.obj");
                WriteObj(objPath, in meshA);

                int totalTris = meshA.Diagnostics.CapTriangleCount + meshA.Diagnostics.SideTriangleCount;
                double greedyRatio = meshA.Diagnostics.NaiveVoxelTriangleCount > 0
                    ? (double)totalTris / meshA.Diagnostics.NaiveVoxelTriangleCount
                    : 1.0;

                metricsList.Add(new
                {
                    fixture = fixture.Name,
                    width = fixture.Mask.Width,
                    height = fixture.Mask.Height,
                    opaque_pixels = meshA.Diagnostics.OpaquePixelCount,
                    vertices = meshA.Diagnostics.VertexCount,
                    cap_triangles = meshA.Diagnostics.CapTriangleCount,
                    side_triangles = meshA.Diagnostics.SideTriangleCount,
                    total_triangles = totalTris,
                    naive_voxel_triangles = meshA.Diagnostics.NaiveVoxelTriangleCount,
                    greedy_ratio = Math.Round(greedyRatio, 4),
                    submesh_count = meshA.SubmeshCount,
                    earcut = fixture.UseEarcutCaps,
                    filter_mode = fixture.FilterMode.ToString(),
                    texture_path = fixture.TexturePath,
                    watertight = true,
                    sha256 = hashA
                });

                Console.WriteLine(
                    $"[{fixture.Name}] {fixture.Mask.Width}x{fixture.Mask.Height} | " +
                    $"verts={meshA.Diagnostics.VertexCount} tris={totalTris}/{meshA.Diagnostics.NaiveVoxelTriangleCount} " +
                    $"({greedyRatio:P1}) submeshes={meshA.SubmeshCount} hash={hashA.Substring(0, 12)}");
            }

            string metricsPath = Path.Combine(outDir, "metrics.json");
            var payload = new
            {
                slice_id = sliceId,
                cc0_showcase = cc0Showcase,
                fixtures = metricsList
            };
            File.WriteAllText(
                metricsPath,
                JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }),
                new UTF8Encoding(false));

            Console.WriteLine($"CliSmoke OK: exported {fixtures.Count} fixtures to {outDir}");
            return 0;
        }

        private static List<FixtureSpec> BuildSmoothShowcaseFixtures()
        {
            var fixtures = new List<FixtureSpec>();
            var complexRoot = Path.Combine("tests", "Fixtures", "CC0_Complex");
            var cc0Root = Path.Combine("tests", "Fixtures", "CC0");
            var rng = Random.Shared;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var packs = new (string dir, int quota, int maxDim)[]
            {
                (Path.Combine(complexRoot, "kenney_scribble_platformer"), 6, 512),
                (Path.Combine(complexRoot, "kenney_scribble_dungeons"), 6, 512),
                (Path.Combine(complexRoot, "kenney_toon_characters_1"), 7, 512),
                (Path.Combine(complexRoot, "kenney_animal_pack_redux"), 7, 512),
                (Path.Combine(complexRoot, "kenney_fish_pack"), 6, 512),
                (Path.Combine(complexRoot, "kenney_alien_ufo_pack"), 6, 512),
                (Path.Combine(complexRoot, "kenney_foliage_sprites"), 6, 1024),
                (Path.Combine(cc0Root, "kenney_ui_pack"), 6, 256)
            };

            foreach (var (dir, quota, maxDim) in packs)
            {
                if (!Directory.Exists(dir)) continue;
                string[] files = Directory.GetFiles(dir, "*.png", SearchOption.AllDirectories);
                for (int i = files.Length - 1; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    (files[i], files[j]) = (files[j], files[i]);
                }

                int taken = 0;
                foreach (string path in files)
                {
                    if (taken >= quota || fixtures.Count >= 50) break;
                    string low = path.ToLowerInvariant();
                    if (low.Contains("sample") || low.Contains("preview") || low.Contains("tilesheet") || low.Contains("spritesheet"))
                    {
                        continue;
                    }
                    string stem = Path.GetFileNameWithoutExtension(path);
                    if (!seen.Add(NormalizeShapeKey(stem))) continue;

                    try
                    {
                        PixelMask mask = PngAlphaLoader.LoadBottomUpAlpha(path);
                        if (mask.Width <= 0 || mask.Height <= 0 || mask.Width > maxDim || mask.Height > maxDim) continue;
                        if (!HasOpaqueAndTransparent(in mask)) continue;

                        taken++;
                        string shortStem = stem.Length > 14 ? stem.Substring(0, 14) : stem;
                        fixtures.Add(new FixtureSpec
                        {
                            Name = $"smth_{fixtures.Count + 1:D2}_{shortStem}",
                            Mask = mask,
                            SmoothContours = true,
                            UseEarcutCaps = true,
                            FilterMode = UvFilterMode.Bilinear,
                            SplitSideSubmesh = (fixtures.Count & 1) == 0,
                            AtlasTransform = AffineAtlasSolver.FromSubRect(0, 0, mask.Width, mask.Height),
                            TexturePath = path.Replace('\\', '/'),
                            RectX = 0,
                            RectY = 0,
                            TexW = mask.Width,
                            TexH = mask.Height
                        });
                    }
                    catch (NotSupportedException ex)
                    {
                        Console.Error.WriteLine($"[skip] {Path.GetFileName(path)}: {ex.Message}");
                    }
                }
            }

            return fixtures;
        }

        private static List<FixtureSpec> BuildComplexShowcaseFixtures()
        {
            var fixtures = new List<FixtureSpec>();
            var complexRoot = Path.Combine("tests", "Fixtures", "CC0_Complex");
            var rng = Random.Shared;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var packs = new (string slug, int quota, int maxDim)[]
            {
                ("kenney_foliage_sprites", 8, 1024),
                ("kenney_foliage_pack", 9, 512),
                ("kenney_medieval_rts", 9, 512),
                ("kenney_monster_builder_pack", 9, 512),
                ("oga_the_robot", 8, 600),
                ("oga_gothicvania_church", 7, 512)
            };

            foreach (var (slug, quota, maxDim) in packs)
            {
                string dir = Path.Combine(complexRoot, slug);
                if (!Directory.Exists(dir)) continue;
                string[] files = Directory.GetFiles(dir, "*.png", SearchOption.AllDirectories);
                for (int i = files.Length - 1; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    (files[i], files[j]) = (files[j], files[i]);
                }

                int taken = 0;
                foreach (string path in files)
                {
                    if (taken >= quota || fixtures.Count >= 50) break;
                    string low = path.ToLowerInvariant();
                    if (low.Contains("sample") || low.Contains("preview") || low.Contains("tilesheet") || low.Contains("spritesheet"))
                    {
                        continue;
                    }
                    string stem = Path.GetFileNameWithoutExtension(path);
                    if (!seen.Add(NormalizeShapeKey(stem))) continue;

                    try
                    {
                        PixelMask mask = PngAlphaLoader.LoadBottomUpAlpha(path);
                        if (mask.Width <= 0 || mask.Height <= 0 || mask.Width > maxDim || mask.Height > maxDim) continue;
                        if (!HasOpaqueAndTransparent(in mask)) continue;

                        taken++;
                        string shortStem = stem.Length > 14 ? stem.Substring(0, 14) : stem;
                        fixtures.Add(new FixtureSpec
                        {
                            Name = $"cplx_{fixtures.Count + 1:D2}_{shortStem}",
                            Mask = mask,
                            FilterMode = UvFilterMode.Bilinear,
                            SplitSideSubmesh = (fixtures.Count & 1) == 0,
                            AtlasTransform = AffineAtlasSolver.FromSubRect(0, 0, mask.Width, mask.Height),
                            TexturePath = path.Replace('\\', '/'),
                            RectX = 0,
                            RectY = 0,
                            TexW = mask.Width,
                            TexH = mask.Height
                        });
                    }
                    catch (NotSupportedException ex)
                    {
                        Console.Error.WriteLine($"[skip] {Path.GetFileName(path)}: {ex.Message}");
                    }
                }
            }

            return fixtures;
        }

        private static List<FixtureSpec> BuildUvAtlasFixtures()
        {
            var fixtures = new List<FixtureSpec>();
            var cc0Root = Path.Combine("tests", "Fixtures", "CC0");
            var rng = Random.Shared;
            var seenShapes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. Sample 4 random non-empty 16x16 tiles from Kenney 1-Bit packed 0-gutter sheet
            string oneBitSheet = Path.Combine(cc0Root, "kenney_1_bit_pack", "colored-transparent_packed.png");
            if (File.Exists(oneBitSheet))
            {
                PixelMask full = PngAlphaLoader.LoadBottomUpAlpha(oneBitSheet);
                int cols = full.Width / 16;
                int rows = full.Height / 16;
                int picked = 0;
                int attempts = 0;
                while (picked < 4 && attempts < 200)
                {
                    attempts++;
                    int rx = rng.Next(cols) * 16;
                    int ry = rng.Next(rows) * 16;
                    PixelMask tile = PngAlphaLoader.CropBottomUp(in full, rx, ry, 16, 16);
                    if (!HasOpaqueAndTransparent(in tile)) continue;
                    picked++;
                    fixtures.Add(new FixtureSpec
                    {
                        Name = $"cc0_{fixtures.Count + 1:D2}_1bit_{rx}_{ry}",
                        Mask = tile,
                        FilterMode = UvFilterMode.Point,
                        SplitSideSubmesh = (picked & 1) == 0,
                        AtlasTransform = AffineAtlasSolver.FromSubRect(rx, ry, full.Width, full.Height),
                        TexturePath = oneBitSheet.Replace('\\', '/'),
                        RectX = rx,
                        RectY = ry,
                        TexW = full.Width,
                        TexH = full.Height
                    });
                }
            }

            // 2. Stratified sampling (~3-4 unique shapes per pack) across the other 5 CC0 packs
            var packs = new (string dir, int quota, bool pixelArt)[]
            {
                (Path.Combine(cc0Root, "0x72_dungeontileset_ii", "0x72_DungeonTilesetII_v1.7", "frames"), 4, true),
                (Path.Combine(cc0Root, "kenney_tiny_dungeon", "Tiles"), 3, true),
                (Path.Combine(cc0Root, "kenney_pixel_platformer", "Tiles"), 3, true),
                (Path.Combine(cc0Root, "kenney_ui_pack", "PNG"), 3, false),
                (Path.Combine(cc0Root, "kenney_space_shooter_redux", "PNG"), 3, false)
            };

            foreach (var (dir, quota, isPixelArt) in packs)
            {
                if (!Directory.Exists(dir)) continue;
                string[] files = Directory.GetFiles(dir, "*.png", SearchOption.AllDirectories);
                for (int i = files.Length - 1; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    (files[i], files[j]) = (files[j], files[i]);
                }

                int taken = 0;
                foreach (string path in files)
                {
                    if (taken >= quota || fixtures.Count >= 20) break;
                    string stem = Path.GetFileNameWithoutExtension(path);
                    string shapeKey = NormalizeShapeKey(stem);
                    if (!seenShapes.Add(shapeKey)) continue;

                    try
                    {
                        PixelMask mask = PngAlphaLoader.LoadBottomUpAlpha(path);
                        if (mask.Width <= 0 || mask.Height <= 0 || mask.Width > 256 || mask.Height > 256) continue;
                        if (!HasOpaqueAndTransparent(in mask)) continue;

                        taken++;
                        string shortStem = stem.Length > 14 ? stem.Substring(0, 14) : stem;
                        fixtures.Add(new FixtureSpec
                        {
                            Name = $"cc0_{fixtures.Count + 1:D2}_{shortStem}",
                            Mask = mask,
                            FilterMode = isPixelArt ? UvFilterMode.Point : UvFilterMode.Bilinear,
                            SplitSideSubmesh = (fixtures.Count & 1) == 0,
                            AtlasTransform = AffineAtlasSolver.FromSubRect(0, 0, mask.Width, mask.Height),
                            TexturePath = path.Replace('\\', '/'),
                            RectX = 0,
                            RectY = 0,
                            TexW = mask.Width,
                            TexH = mask.Height
                        });
                    }
                    catch (NotSupportedException ex)
                    {
                        Console.Error.WriteLine($"[skip] {Path.GetFileName(path)}: {ex.Message}");
                    }
                }
            }

            return fixtures;
        }

        private static string NormalizeShapeKey(string stem)
        {
            string s = stem.ToLowerInvariant();
            foreach (string color in new[] { "_blue", "_red", "_green", "_yellow", "_grey", "_white", "_black", "blue", "red", "green", "yellow", "grey" })
            {
                s = s.Replace(color, string.Empty);
            }
            return s.Trim('_', '-');
        }

        private static void RunLargeSpriteBenchmark()
        {
            foreach (int size in new[] { 256, 512, 1024 })
            {
                PixelMask disc = MakeDitheredDisc(size, size);
                var opts = MesherOptions.Default;
                // Warmup JIT
                SolidSpriteMesher.Generate(in disc, in opts);

                var sw = System.Diagnostics.Stopwatch.StartNew();
                MeshData mesh = SolidSpriteMesher.Generate(in disc, in opts);
                sw.Stop();

                Console.WriteLine(
                    $"[BENCH {size}x{size}] elapsed={sw.Elapsed.TotalMilliseconds:F2} ms | " +
                    $"verts={mesh.Diagnostics.VertexCount} tris={mesh.Diagnostics.CapTriangleCount + mesh.Diagnostics.SideTriangleCount}");
            }
        }

        private static bool HasOpaqueAndTransparent(in PixelMask mask)
        {
            bool hasOpaque = false;
            bool hasTrans = false;
            for (int i = 0; i < mask.Alpha.Length; i++)
            {
                if (mask.Alpha[i] >= 128) hasOpaque = true;
                else hasTrans = true;
                if (hasOpaque && hasTrans) return true;
            }
            return false;
        }

        private static List<FixtureSpec> BuildCc0ShowcaseFixtures()
        {
            var fixtures = new List<FixtureSpec>();
            var cc0Root = Path.Combine("tests", "Fixtures", "CC0");

            string? sword = Directory.Exists(Path.Combine(cc0Root, "0x72_dungeontileset_ii"))
                ? Directory.GetFiles(Path.Combine(cc0Root, "0x72_dungeontileset_ii"), "*sword*.png", SearchOption.AllDirectories).FirstOrDefault()
                : null;
            if (sword != null)
            {
                fixtures.Add(new FixtureSpec { Name = "cc0_0x72_sword", Mask = PngAlphaLoader.LoadBottomUpAlpha(sword), SplitSideSubmesh = true });
            }

            string uiArrow = Path.Combine(cc0Root, "kenney_ui_pack", "PNG", "Blue", "Default", "arrow_basic_e.png");
            if (File.Exists(uiArrow))
            {
                fixtures.Add(new FixtureSpec { Name = "cc0_kenney_ui_arrow", Mask = PngAlphaLoader.LoadBottomUpAlpha(uiArrow), SplitSideSubmesh = false });
            }

            string spaceShip = Path.Combine(cc0Root, "kenney_space_shooter_redux", "PNG", "playerShip1_blue.png");
            if (File.Exists(spaceShip))
            {
                fixtures.Add(new FixtureSpec { Name = "cc0_kenney_ship", Mask = PngAlphaLoader.LoadBottomUpAlpha(spaceShip), SplitSideSubmesh = true });
            }

            string dungeonTile = Path.Combine(cc0Root, "kenney_tiny_dungeon", "Tiles", "tile_0085.png");
            if (File.Exists(dungeonTile))
            {
                fixtures.Add(new FixtureSpec { Name = "cc0_kenney_dungeon", Mask = PngAlphaLoader.LoadBottomUpAlpha(dungeonTile), SplitSideSubmesh = false, UseEarcutCaps = true });
            }

            if (fixtures.Count == 0)
            {
                throw new DirectoryNotFoundException($"No CC0 PNG fixtures found under {cc0Root}. Run fetch_cc0_corpus.py first.");
            }

            return fixtures;
        }

        private static List<FixtureSpec> BuildProceduralFixtures()
        {
            return new List<FixtureSpec>
            {
                new FixtureSpec { Name = "1px_stem", Mask = MakeStem1Px(16, 16), SplitSideSubmesh = false },
                new FixtureSpec { Name = "checkerboard_saddle", Mask = MakeCheckerboard(16, 16), SplitSideSubmesh = true },
                new FixtureSpec { Name = "nested_hole", Mask = MakeNestedHole(16, 16), SplitSideSubmesh = false },
                new FixtureSpec { Name = "dithered_32", Mask = MakeDitheredDisc(32, 32), SplitSideSubmesh = true }
            };
        }

        private static PixelMask MakeStem1Px(int w, int h)
        {
            byte[] alpha = new byte[w * h];
            for (int y = 2; y < h - 2; y++)
            {
                alpha[y * w + (w / 2)] = 255;
            }
            for (int x = 4; x < w - 4; x++)
            {
                alpha[5 * w + x] = 255;
            }
            return new PixelMask(w, h, alpha);
        }

        private static PixelMask MakeCheckerboard(int w, int h)
        {
            byte[] alpha = new byte[w * h];
            for (int y = 2; y < h - 2; y++)
            {
                for (int x = 2; x < w - 2; x++)
                {
                    if (((x + y) & 1) == 0)
                    {
                        alpha[y * w + x] = 255;
                    }
                }
            }
            return new PixelMask(w, h, alpha);
        }

        private static PixelMask MakeNestedHole(int w, int h)
        {
            byte[] alpha = new byte[w * h];
            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    bool outer = x >= 1 && x <= w - 2 && y >= 1 && y <= h - 2;
                    bool hole = x >= 4 && x <= w - 5 && y >= 4 && y <= h - 5;
                    bool island = x >= 6 && x <= w - 7 && y >= 6 && y <= h - 7;
                    if ((outer && !hole) || island)
                    {
                        alpha[y * w + x] = 255;
                    }
                }
            }
            return new PixelMask(w, h, alpha);
        }

        private static PixelMask MakeDitheredDisc(int w, int h)
        {
            byte[] alpha = new byte[w * h];
            float cx = (w - 1) * 0.5f;
            float cy = (h - 1) * 0.5f;
            float r2 = (w * 0.42f) * (w * 0.42f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = x - cx;
                    float dy = y - cy;
                    float d2 = dx * dx + dy * dy;
                    if (d2 <= r2 * 0.72f || (d2 <= r2 && ((x + y) & 1) == 0))
                    {
                        alpha[y * w + x] = 255;
                    }
                }
            }
            return new PixelMask(w, h, alpha);
        }

        private static void WriteObj(string path, in MeshData mesh)
        {
            var sb = new StringBuilder(mesh.Vertices.Length * 48);
            var inv = CultureInfo.InvariantCulture;

            for (int i = 0; i < mesh.Vertices.Length; i++)
            {
                Vector3f v = mesh.Vertices[i];
                sb.Append("v ")
                  .Append(v.X.ToString("R", inv)).Append(' ')
                  .Append(v.Y.ToString("R", inv)).Append(' ')
                  .Append(v.Z.ToString("R", inv)).Append('\n');
            }

            for (int i = 0; i < mesh.Uvs.Length; i++)
            {
                Vector2f uv = mesh.Uvs[i];
                sb.Append("vt ")
                  .Append(uv.X.ToString("R", inv)).Append(' ')
                  .Append(uv.Y.ToString("R", inv)).Append('\n');
            }

            for (int i = 0; i < mesh.Normals.Length; i++)
            {
                Vector3f n = mesh.Normals[i];
                sb.Append("vn ")
                  .Append(n.X.ToString("R", inv)).Append(' ')
                  .Append(n.Y.ToString("R", inv)).Append(' ')
                  .Append(n.Z.ToString("R", inv)).Append('\n');
            }

            AppendFaces(sb, "submesh_0", mesh.Submesh0Triangles);
            if (mesh.Submesh1Triangles.Length > 0)
            {
                AppendFaces(sb, "submesh_1", mesh.Submesh1Triangles);
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        private static void AppendFaces(StringBuilder sb, string groupName, int[] tris)
        {
            sb.Append("g ").Append(groupName).Append('\n');
            for (int i = 0; i < tris.Length; i += 3)
            {
                int a = tris[i] + 1;
                int b = tris[i + 1] + 1;
                int c = tris[i + 2] + 1;
                sb.Append("f ")
                  .Append(a).Append('/').Append(a).Append('/').Append(a).Append(' ')
                  .Append(b).Append('/').Append(b).Append('/').Append(b).Append(' ')
                  .Append(c).Append('/').Append(c).Append('/').Append(c).Append('\n');
            }
        }
    }
}
