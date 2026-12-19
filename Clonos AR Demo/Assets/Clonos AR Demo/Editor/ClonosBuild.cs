using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Clonos.AR;
using Clonos.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using UnityEngine.XR.ARFoundation;

namespace Clonos.EditorTools
{
    /// <summary>
    /// Rebuilds materials, prefab and AR scene from Clonos_Optimized.fbx, then checks them.
    /// Menu: Clonos/Build AR Scene. Batch: -executeMethod Clonos.EditorTools.ClonosBuild.Run
    /// </summary>
    public static class ClonosBuild
    {
        const string Root = "Assets/Clonos AR Demo";
        const string Fbx = Root + "/Models/Clonos_Optimized.fbx";
        const string Palette = Root + "/Models/ClonosPalette.png";
        const string PrefabPath = Root + "/Prefabs/Clonos_Optimized.prefab";
        const string ScenePath = "Assets/Scenes/ClonosAR.unity";

        [Serializable] class Entry { public string node, tag, type; public int parts; }
        [Serializable] class Manifest { public Entry[] assets; }

        [MenuItem("Clonos/Build AR Scene")]
        public static void Run()
        {
            Directory.CreateDirectory(Root + "/Materials");
            Directory.CreateDirectory(Root + "/Prefabs");
            Import();
            MakePrefab(MakeMaterials());
            MakeScene();
            Validate();
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Clonos/Rebuild Model Prefab")]
        public static void RebuildPrefab()
        {
            MakePrefab(MakeMaterials());
            WireScene();
            Validate();
            AssetDatabase.SaveAssets();
        }

        static ClonosModel.Materials MakeMaterials()
        {
            var palette = AssetDatabase.LoadAssetAtPath<Texture2D>(Palette);
            Material Ghost(string name, Color fill, Color rim, float power, bool opaque) => MakeMaterial(name, "Clonos/Ghost", m =>
            {
                m.SetColor("_Fill", fill);
                m.SetColor("_Rim", rim);
                m.SetFloat("_Power", power);
                m.SetFloat("_SrcBlend", (float)(opaque ? BlendMode.One : BlendMode.SrcAlpha));
                m.SetFloat("_DstBlend", (float)(opaque ? BlendMode.Zero : BlendMode.OneMinusSrcAlpha));
                m.SetFloat("_ZWrite", opaque ? 1f : 0f);
                m.renderQueue = (int)(opaque ? RenderQueue.Geometry : RenderQueue.Transparent);
            });
            Material Line(string name, Color colour, CompareFunction test) => MakeMaterial(name, "Clonos/Lines", m =>
            {
                m.SetColor("_Color", colour);
                m.SetFloat("_ZTest", (float)test);
            });
            return new ClonosModel.Materials
            {
                normal = MakeMaterial("ClonosNormal", "Clonos/Plant", m => m.SetTexture("_BaseMap", palette)),
                highlight = MakeMaterial("ClonosHighlight", "Clonos/Plant", m =>
                {
                    m.SetTexture("_BaseMap", palette);
                    m.SetColor("_Tint", new Color(0.35f, 0.75f, 1f));
                    m.SetColor("_Glow", new Color(0f, 0.22f, 0.32f));
                }),
                xray = Ghost("ClonosXRay", new Color(0.05f, 0.5f, 0.8f, 0.07f), new Color(0.35f, 0.9f, 1f, 0.38f), 2f, false),
                blueprint = Ghost("ClonosBlueprint", new Color(0.015f, 0.09f, 0.18f, 1f), new Color(0.05f, 0.33f, 0.52f, 1f), 1.6f, true),
                selectedGhost = Ghost("ClonosSelectedGhost", new Color(0.1f, 0.75f, 1f, 0.16f), new Color(0.55f, 0.98f, 1f, 0.6f), 2f, false),
                line = Line("ClonosLine", new Color(0.2f, 0.88f, 1f, 0.45f), CompareFunction.LessEqual),
                lineSelected = Line("ClonosLineSelected", new Color(0.85f, 1f, 1f, 1f), CompareFunction.Always)
            };
        }

        static void Import()
        {
            AssetDatabase.Refresh();
            var model = (ModelImporter)AssetImporter.GetAtPath(Fbx);
            model.materialImportMode = ModelImporterMaterialImportMode.None;
            model.importAnimation = false;
            model.animationType = ModelImporterAnimationType.None;
            model.importCameras = model.importLights = model.importBlendShapes = false;
            model.addCollider = false;
            model.isReadable = false;
            model.meshCompression = ModelImporterMeshCompression.Low;
            model.importNormals = ModelImporterNormals.Import;
            model.importTangents = ModelImporterTangents.None;
            model.SaveAndReimport();

            var texture = (TextureImporter)AssetImporter.GetAtPath(Palette);
            texture.mipmapEnabled = false;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.npotScale = TextureImporterNPOTScale.None;
            texture.textureCompression = TextureImporterCompression.Uncompressed;
            texture.SaveAndReimport();
        }

        static Material MakeMaterial(string name, string shaderName, Action<Material> setup)
        {
            var path = $"{Root}/Materials/{name}.mat";
            var shader = Shader.Find(shaderName) ?? throw new Exception("Missing shader " + shaderName);
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.enableInstancing = true;
            setup(material);
            EditorUtility.SetDirty(material);
            return material;
        }

        static ClonosModel MakePrefab(ClonosModel.Materials materials)
        {
            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(Root + "/Models/clonos_assets.json"));
            var entries = manifest.assets.ToDictionary(e => e.node);
            var root = new GameObject("Clonos_Optimized");
            var source = (GameObject)UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Fbx));
            // The importer adds its own LODGroup for the _LODn names; the per-object groups below replace it.
            foreach (var group in source.GetComponentsInChildren<LODGroup>()) UnityEngine.Object.DestroyImmediate(group);
            MeshRenderer[] renderers;
            var all = new List<Renderer>();
            var typeCount = new Dictionary<string, int>();
            var repaired = ApplyTankRepair(source);
            renderers = source.GetComponentsInChildren<MeshRenderer>(true).Where(r => r != null).ToArray();

            foreach (var group in renderers.GroupBy(r => r.name.Substring(0, r.name.LastIndexOf("_LOD", StringComparison.Ordinal))).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var holder = new GameObject(group.Key);
                holder.transform.SetParent(root.transform, false);
                var levels = new Renderer[3];
                foreach (var r in group)
                {
                    var lod = r.name[r.name.Length - 1] - '0';
                    r.transform.SetParent(holder.transform, true);
                    r.sharedMaterial = materials.normal;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    r.lightProbeUsage = LightProbeUsage.Off;
                    r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                    levels[lod] = r;
                    all.Add(r);
                }

                // Tanks and equipment stop at LOD1: LOD2 distorts their roofs and ladders, and they are what people inspect.

                var isAsset = entries.TryGetValue(group.Key, out var entry);

                if (isAsset && levels[2] != null) { all.Remove(levels[2]); UnityEngine.Object.DestroyImmediate(levels[2].gameObject); levels[2] = null; }
                // A repaired tank is one full-detail mesh at every distance.
                if (repaired.Contains(group.Key) && levels[1] != null) { all.Remove(levels[1]); UnityEngine.Object.DestroyImmediate(levels[1].gameObject); levels[1] = null; }


                // Screen-relative heights: tabletop view uses LOD1, zooming in brings LOD0. Never culled.
                var present = levels.Where(r => r != null).ToArray();
                var heights = present.Length == 3 ? new[] { 0.35f, 0.06f, 0f } : present.Length == 2 ? new[] { isAsset ? 0.25f : 0.2f, 0f } : new[] { 0f };
                var lodGroup = holder.AddComponent<LODGroup>();
                lodGroup.SetLODs(present.Select((r, i) => new LOD(heights[i], new[] { r })).ToArray());
                lodGroup.RecalculateBounds();

                if (!isAsset) continue;
                typeCount.TryGetValue(entry.type, out var n);
                typeCount[entry.type] = ++n;
                var asset = holder.AddComponent<ClonosAsset>();
                asset.tagName = entry.tag;
                asset.assetType = entry.type;
                asset.assetName = entry.tag.Replace('_', ' ').Trim();
                var prefix = entry.type == "Tank" ? "TK" : entry.type.Substring(0, 3).ToUpperInvariant();
                asset.assetId = $"{prefix}-{n:000}";
                var seed = new System.Random(n * 397 + entry.type.Length);
                asset.temperature = 28f + (float)seed.NextDouble() * 10f;
                asset.pressure = 1f + (float)seed.NextDouble() * 0.6f;
                asset.level = 35f + (float)seed.NextDouble() * 60f;
                asset.renderers = present;

                var bounds = Bounds(present.Take(1));
                var box = holder.AddComponent<BoxCollider>();
                box.center = holder.transform.InverseTransformPoint(bounds.center);
                box.size = bounds.size;
            }
            UnityEngine.Object.DestroyImmediate(source);

            var total = Bounds(all);
            // Centre the footprint on the origin and put the underside of the ground on the surface.
            var ground = GroundLevel(all);
            TrimBelow(all, ground - MaxDepthBelowGround);
            total = Bounds(all);
            var offset = new Vector3(total.center.x, ground, total.center.z);
            foreach (Transform child in root.transform) child.position -= offset;

            var assets = root.GetComponentsInChildren<ClonosAsset>();
            var cylinder = SaveMesh(LiquidCylinder(32), "LiquidCylinder");
            var liquid = MakeMaterial("ClonosLiquid", "Clonos/Liquid", m => { });
            var edges = new List<Renderer>();
            foreach (Transform holder in root.transform)
            {
                var asset = holder.GetComponent<ClonosAsset>();
                // Outlines come from the coarser level where there is one: fewer lines, less clutter.
                var levels = holder.GetComponentsInChildren<MeshRenderer>().OrderBy(r => r.name).ToArray();
                var edge = MakeEdges(holder, levels[Mathf.Min(1, levels.Length - 1)], materials.line, asset != null ? 0.8f : 2f);
                edges.Add(edge);
                if (asset == null) continue;
                asset.edges = edge;
                var b = Bounds(asset.renderers.Take(1));
                asset.labelPoint = holder.InverseTransformPoint(new Vector3(b.center.x, b.max.y, b.center.z));
                if (asset.IsTank && !asset.HoldsWater && FitShell(asset.renderers[0], out var centre, out var radius, out var bottom, out var top))
                {
                    var volume = new GameObject(holder.name + "_Liquid", typeof(MeshFilter), typeof(MeshRenderer));
                    volume.transform.SetParent(holder, false);
                    volume.transform.position = new Vector3(centre.x, bottom, centre.y);
                    volume.transform.localScale = new Vector3(radius * 0.97f, (top - bottom) * 0.97f, radius * 0.97f);
                    volume.GetComponent<MeshFilter>().sharedMesh = cylinder;
                    var r = volume.GetComponent<MeshRenderer>();
                    Plain(r, liquid);
                    r.enabled = false;
                    asset.liquid = r;
                    asset.labelPoint = holder.InverseTransformPoint(new Vector3(centre.x, top, centre.y));
                }
            }

            var component = root.AddComponent<ClonosModel>();
            component.Setup(materials, all.ToArray(), edges.ToArray(), assets);
            component.size = total.size;
            root.AddComponent<ClonosTankFlow>();
            var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            return saved.GetComponent<ClonosModel>();
        }

        static void Plain(Renderer r, Material material)
        {
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        /// <summary>Line mesh of the hard and open edges only, so flat triangulation never shows.</summary>
        static Renderer MakeEdges(Transform holder, MeshRenderer source, Material material, float minLength)
        {
            const float Weld = 0.02f; // model metres, like minLength
            var mesh = source.GetComponent<MeshFilter>().sharedMesh;
            var vertices = mesh.vertices;
            var triangles = mesh.triangles;

            var ids = new int[vertices.Length];
            var cells = new Dictionary<Vector3Int, int>();
            var points = new List<Vector3>();
            for (var i = 0; i < vertices.Length; i++)
            {
                var p = holder.InverseTransformPoint(source.transform.TransformPoint(vertices[i]));
                var key = Vector3Int.RoundToInt(p / Weld);
                if (!cells.TryGetValue(key, out var id)) { cells[key] = id = points.Count; points.Add(p); }
                ids[i] = id;
            }

            var faces = new Dictionary<long, (Vector3 normal, int count, bool hard)>();
            for (var i = 0; i < triangles.Length; i += 3)
            {
                int a = ids[triangles[i]], b = ids[triangles[i + 1]], c = ids[triangles[i + 2]];
                var n = Vector3.Cross(points[b] - points[a], points[c] - points[a]).normalized;
                foreach (var (from, to) in new[] { (a, b), (b, c), (c, a) })
                {
                    if (from == to) continue;
                    var key = ((long)Mathf.Min(from, to) << 32) | (uint)Mathf.Max(from, to);
                    if (!faces.TryGetValue(key, out var face)) faces[key] = (n, 1, false);
                    else faces[key] = (face.normal, face.count + 1, face.hard || Mathf.Abs(Vector3.Dot(face.normal, n)) < 0.82f);
                }
            }

            var used = new Dictionary<int, int>();
            var positions = new List<Vector3>();
            var lines = new List<int>();
            int Index(int id)
            {
                if (!used.TryGetValue(id, out var index)) { used[id] = index = positions.Count; positions.Add(points[id]); }
                return index;
            }
            foreach (var pair in faces)
            {
                if (pair.Value.count > 1 && !pair.Value.hard) continue;
                int a = (int)(pair.Key >> 32), b = (int)pair.Key;
                if ((points[a] - points[b]).sqrMagnitude < minLength * minLength) continue;
                lines.Add(Index(a));
                lines.Add(Index(b));
            }

            var edges = new Mesh { indexFormat = positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            edges.SetVertices(positions);
            edges.SetIndices(lines, MeshTopology.Lines, 0);
            var go = new GameObject(holder.name + "_Edges", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(holder, false);
            go.GetComponent<MeshFilter>().sharedMesh = SaveMesh(edges, holder.name + "_Edges");
            var renderer = go.GetComponent<MeshRenderer>();
            Plain(renderer, material);
            renderer.enabled = false;
            return renderer;
        }

        /// <summary>Finds the vertical cylinder of a tank shell from its tall wall triangles.</summary>
        static bool FitShell(Renderer source, out Vector2 centre, out float radius, out float bottom, out float top)
        {
            centre = default;
            radius = bottom = top = 0f;
            var mesh = source.GetComponent<MeshFilter>().sharedMesh;
            var v = mesh.vertices.Select(source.transform.TransformPoint).ToArray();
            var t = mesh.triangles;
            var height = source.bounds.size.y;
            var walls = new List<Vector3>();
            for (var i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                if (Mathf.Abs(Vector3.Cross(b - a, c - a).normalized.y) < 0.1f && Mathf.Max(a.y, b.y, c.y) - Mathf.Min(a.y, b.y, c.y) > height * 0.3f)
                    walls.AddRange(new[] { a, b, c });
            }
            if (walls.Count < 36) return false;

            var use = walls;
            for (var pass = 0; pass < 6; pass++)
            {
                double mx = use.Average(p => (double)p.x), mz = use.Average(p => (double)p.z), suu = 0, suv = 0, svv = 0, b1 = 0, b2 = 0;
                foreach (var p in use)
                {
                    double u = p.x - mx, w = p.z - mz;
                    suu += u * u; suv += u * w; svv += w * w;
                    b1 += u * (u * u + w * w) / 2; b2 += w * (u * u + w * w) / 2;
                }
                var det = suu * svv - suv * suv;
                var fit = new Vector2((float)((b1 * svv - b2 * suv) / det + mx), (float)((suu * b2 - suv * b1) / det + mz));
                var distances = walls.Select(p => Vector2.Distance(new Vector2(p.x, p.z), fit)).OrderBy(d => d).ToArray();
                centre = fit;
                radius = distances[distances.Length / 2];
                var tolerance = radius * (pass < 3 ? 0.25f : 0.06f);
                var r0 = radius;
                var next = walls.Where(p => Mathf.Abs(Vector2.Distance(new Vector2(p.x, p.z), fit) - r0) < tolerance).ToList();
                if (next.Count < 12) break;
                use = next;
            }
            var c0 = centre;
            var sectors = use.Select(p => (int)((Mathf.Atan2(p.z - c0.y, p.x - c0.x) + Mathf.PI) / (2 * Mathf.PI) * 24)).Distinct().Count();
            bottom = use.Min(p => p.y);
            top = use.Max(p => p.y);
            // A wall that does not go most of the way round is not a tank we can fill honestly.
            return sectors >= 20 && use.Count > walls.Count * 0.6f;
        }

        /// <summary>Radius 1, height 1, standing on the origin. uv.x marks the surface vertices, uv.y the top cap.</summary>
        static Mesh LiquidCylinder(int segments)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            void Add(Vector3 p, Vector3 normal, float top, float cap) { v.Add(p); n.Add(normal); uv.Add(new Vector2(top, cap)); }
            for (var i = 0; i <= segments; i++)
            {
                var a = i * Mathf.PI * 2f / segments;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Add(d, d, 0f, 0f);
                Add(d + Vector3.up, d, 1f, 0f);
                if (i == segments) continue;
                var s = i * 2;
                t.AddRange(new[] { s, s + 1, s + 2, s + 2, s + 1, s + 3 });
            }
            var centre = v.Count;
            Add(Vector3.up, Vector3.up, 1f, 1f);
            const int Rings = 3;
            for (var ring = 1; ring <= Rings; ring++)
                for (var i = 0; i < segments; i++)
                {
                    var a = i * Mathf.PI * 2f / segments;
                    var r = (float)ring / Rings;
                    Add(new Vector3(Mathf.Cos(a) * r, 1f, Mathf.Sin(a) * r), Vector3.up, 1f, 1f);
                }
            for (var i = 0; i < segments; i++)
            {
                var j = (i + 1) % segments;
                t.AddRange(new[] { centre, centre + 1 + j, centre + 1 + i });
                for (var ring = 0; ring < Rings - 1; ring++)
                {
                    int a = centre + 1 + ring * segments + i, b = centre + 1 + ring * segments + j;
                    t.AddRange(new[] { a, b, a + segments, b, b + segments, a + segments });
                }
            }
            var mesh = new Mesh();
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0);
            // The shader moves the surface between 0 and 1, which these bounds already cover.
            return mesh;
        }

        const float MaxDepthBelowGround = 8f; // model metres; real pits and canals are about 4 m deep

        [Serializable] class Ref { public string node; public float[] c; }
        [Serializable] class Tank { public string node; public float[] v, n, uv; }
        [Serializable] class Repair { public Ref[] refs; public Tank[] tanks; }

        /// <summary>Replaces decimated tank meshes with the source geometry exported by Tools/repair_tanks.py.</summary>
        static HashSet<string> ApplyTankRepair(GameObject source)
        {
            var done = new HashSet<string>();
            var path = Root + "/Models/clonos_tank_repair.json";
            if (!File.Exists(path)) return done;
            var data = JsonUtility.FromJson<Repair>(File.ReadAllText(path));
            var lod0 = source.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.EndsWith("_LOD0")).ToDictionary(r => r.name.Substring(0, r.name.Length - 5));

            // Blender (Z up) to the imported FBX space, plus the optimizer's re-centring measured on known assets.
            Vector3 Map(float[] a, int i) => new Vector3(-a[i], a[i + 2], -a[i + 1]);
            var deltas = data.refs.Where(r => lod0.ContainsKey(r.node)).Select(r => lod0[r.node].bounds.center - Map(r.c, 0)).ToArray();
            float Median(Func<Vector3, float> axis) => deltas.Select(axis).OrderBy(x => x).ElementAt(deltas.Length / 2);
            var shift = new Vector3(Median(d => d.x), Median(d => d.y), Median(d => d.z));

            foreach (var tank in data.tanks)
            {
                var renderer = lod0[tank.node];
                var toLocal = renderer.transform.worldToLocalMatrix;
                var count = tank.v.Length / 3;
                var vertices = new Vector3[count];
                var normals = new Vector3[count];
                var uvs = new Vector2[count];
                var indices = new int[count];
                for (var i = 0; i < count; i++)
                {
                    vertices[i] = toLocal.MultiplyPoint3x4(Map(tank.v, i * 3) + shift);
                    normals[i] = toLocal.MultiplyVector(Map(tank.n, i * 3)).normalized;
                    var cell = i / 3 * 2;
                    uvs[i] = new Vector2(tank.uv[cell], tank.uv[cell + 1]);
                    indices[i] = i / 3 * 3 + (i % 3 == 0 ? 0 : 3 - i % 3); // mirrored space flips winding
                }
                var mesh = new Mesh { indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.vertices = vertices;
                mesh.normals = normals;
                mesh.uv = uvs;
                mesh.triangles = indices;
                mesh.RecalculateBounds();
                MeshUtility.Optimize(mesh);
                renderer.GetComponent<MeshFilter>().sharedMesh = SaveMesh(mesh, tank.node + "_Repaired");
                done.Add(tank.node);
            }
            return done;
        }

        static Mesh SaveMesh(Mesh mesh, string name)
        {
            Directory.CreateDirectory(Root + "/Meshes");
            var path = $"{Root}/Meshes/{name}.asset";
            mesh.name = name;
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, existing);
            return existing;
        }

        /// <summary>Height of the underside of the ground: the lowest level that carries a large share of flat, upward area.</summary>
        static float GroundLevel(IEnumerable<Renderer> renderers)
        {
            const float Bin = 0.25f;
            var area = new Dictionary<int, float>();
            foreach (var r in renderers.Where(r => r.name.EndsWith("_LOD0")))
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                var v = mesh.vertices.Select(r.transform.TransformPoint).ToArray();
                var t = mesh.triangles;
                for (var i = 0; i < t.Length; i += 3)
                {
                    var n = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    if (n.magnitude < 1e-6f || n.normalized.y < 0.99f) continue;
                    var key = Mathf.RoundToInt(v[t[i]].y / Bin);
                    area.TryGetValue(key, out var sum);
                    area[key] = sum + n.magnitude / 2f;
                }
            }
            var main = area.OrderByDescending(a => a.Value).First();
            return area.Where(a => a.Value > main.Value * 0.2f && (main.Key - a.Key) * Bin <= 1f).Min(a => a.Key) * Bin;
        }

        /// <summary>Drops stray slivers far below the ground, which would poke through the real floor.</summary>
        static void TrimBelow(IEnumerable<Renderer> renderers, float limit)
        {
            foreach (var r in renderers.Where(r => r.bounds.min.y < limit))
            {
                var filter = r.GetComponent<MeshFilter>();
                var mesh = UnityEngine.Object.Instantiate(filter.sharedMesh);
                var v = mesh.vertices;
                var t = filter.sharedMesh.triangles;
                var kept = new List<int>();
                for (var i = 0; i < t.Length; i += 3)
                    if (Enumerable.Range(i, 3).All(k => r.transform.TransformPoint(v[t[k]]).y >= limit))
                        kept.AddRange(new[] { t[i], t[i + 1], t[i + 2] });
                // Rebuild from the used vertices only, so bounds do not keep the removed points.
                var used = kept.Distinct().ToArray();
                var remap = used.Select((old, now) => (old, now)).ToDictionary(p => p.old, p => p.now);
                var normals = mesh.normals;
                var uv = mesh.uv;
                var trimmed = new Mesh { indexFormat = mesh.indexFormat };
                trimmed.vertices = used.Select(i => v[i]).ToArray();
                trimmed.normals = used.Select(i => normals[i]).ToArray();
                trimmed.uv = used.Select(i => uv[i]).ToArray();
                trimmed.triangles = kept.Select(i => remap[i]).ToArray();
                trimmed.RecalculateBounds();
                UnityEngine.Object.DestroyImmediate(mesh);
                filter.sharedMesh = SaveMesh(trimmed, r.name + "_Trimmed");
            }
        }

        static Bounds Bounds(IEnumerable<Renderer> renderers)
        {
            var list = renderers.ToArray();
            var b = list[0].bounds;
            foreach (var r in list) b.Encapsulate(r.bounds);
            return b;
        }

        // Opening a scene unloads unused assets, so the prefab is loaded again wherever it is needed.
        static ClonosModel LoadPrefab() => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath).GetComponent<ClonosModel>();

        static void MakeScene()
        {
            // A copy of the template scene: the original SampleScene is left untouched.
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
            var camera = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Camera>(true)).First();
            var origin = camera.transform.root.gameObject;

            foreach (var go in scene.GetRootGameObjects())
                if (go.name == "UI" || go.name == "Object Spawner") go.SetActive(false);

            // Template behaviours that would spawn or drag sample shapes.
            var templateTypes = new[] { "ARInteractorSpawnTrigger", "ARContactSpawnTrigger", "ScreenSpaceRayPoseDriver", "XRRayInteractor", "NearFarInteractor", "XRInteractionGroup" };
            foreach (var behaviour in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MonoBehaviour>(true)))
                if (behaviour != null && templateTypes.Contains(behaviour.GetType().Name))
                    behaviour.enabled = false;

            var raycast = origin.GetComponentInChildren<ARRaycastManager>(true) ?? origin.AddComponent<ARRaycastManager>();
            var planes = origin.GetComponentInChildren<ARPlaneManager>(true) ?? origin.AddComponent<ARPlaneManager>();
            var anchors = origin.GetComponentInChildren<ARAnchorManager>(true) ?? origin.AddComponent<ARAnchorManager>();
            raycast.enabled = planes.enabled = anchors.enabled = true;
            planes.requestedDetectionMode = UnityEngine.XR.ARSubsystems.PlaneDetectionMode.Horizontal;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            foreach (var light in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Light>(true)))
                light.shadows = LightShadows.None;

            var panelPath = Root + "/UI/ClonosPanelSettings.asset";
            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(panelPath);
            if (panel == null)
            {
                panel = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(panel, panelPath);
            }
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(Root + "/UI/ClonosTheme.tss");
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(400, 850);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 0.5f;
            EditorUtility.SetDirty(panel);

            var app = new GameObject("Clonos AR");
            var document = app.AddComponent<UIDocument>();
            document.panelSettings = panel;
            var controller = new SerializedObject(app.AddComponent<ClonosARController>());
            controller.FindProperty("raycastManager").objectReferenceValue = raycast;
            controller.FindProperty("planeManager").objectReferenceValue = planes;
            controller.FindProperty("anchorManager").objectReferenceValue = anchors;
            controller.FindProperty("arCamera").objectReferenceValue = camera;
            controller.FindProperty("modelPrefab").objectReferenceValue = LoadPrefab();
            controller.ApplyModifiedPropertiesWithoutUndo();
            Wire(app);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }
                .Concat(EditorBuildSettings.scenes.Where(s => s.path != ScenePath).Select(s => new EditorBuildSettingsScene(s.path, false)))
                .ToArray();
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
        }

        static void WireScene()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var app = scene.GetRootGameObjects().First(g => g.GetComponent<ClonosARController>() != null);
            var controller = new SerializedObject(app.GetComponent<ClonosARController>());
            controller.FindProperty("modelPrefab").objectReferenceValue = LoadPrefab();
            controller.ApplyModifiedPropertiesWithoutUndo();
            Wire(app);
            // Serialized values in the scene win over code defaults, so set them here.
            controller = new SerializedObject(app.GetComponent<ClonosARController>());
            controller.FindProperty("minZoom").floatValue = 0.25f;
            controller.FindProperty("maxZoom").floatValue = 10f;
            controller.FindProperty("initialFootprint").floatValue = 0.9f;
            foreach (var (name, value) in new[] { ("maxBelowCamera", 0.95f), ("maxBelowCameraAboveFloor", 1.35f), ("minAboveFloor", 0.3f), ("minSide", 0.18f) })
                controller.FindProperty("tabletop." + name).floatValue = value;
            controller.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(scene);
        }

        static void Wire(GameObject app)
        {
            app.GetComponent<UIDocument>().visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Root + "/UI/UXML/ARMainScreen.uxml");
            var ui = app.GetComponent<ClonosUI>();
            if (ui == null) ui = app.AddComponent<ClonosUI>(); // ?? does not see Unity's missing-component null
            var serialized = new SerializedObject(ui);
            serialized.FindProperty("ar").objectReferenceValue = app.GetComponent<ClonosARController>();
            serialized.FindProperty("assetTag").objectReferenceValue = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Root + "/UI/UXML/WorldAssetTag.uxml");
            serialized.ApplyModifiedPropertiesWithoutUndo();
            if (app.GetComponent<ClonosTankData>() == null) app.AddComponent<ClonosTankData>();
            var ar = new SerializedObject(app.GetComponent<ClonosARController>());
            ar.FindProperty("indicatorMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/ClonosLineSelected.mat");
            var camera = (Camera)ar.FindProperty("arCamera").objectReferenceValue;
            var occlusion = camera.GetComponent<AROcclusionManager>();
            if (occlusion == null) occlusion = camera.gameObject.AddComponent<AROcclusionManager>();
            ar.FindProperty("occlusionManager").objectReferenceValue = occlusion;
            ar.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Validate()
        {
            var report = new StringBuilder();
            var previous = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
            var model = UnityEngine.Object.Instantiate(LoadPrefab());

            var renderers = model.PlantRenderers;
            var assets = model.Assets;
            report.AppendLine($"GameObjects: {model.GetComponentsInChildren<Transform>().Length}, plant renderers: {renderers.Length}, assets: {assets.Length}");
            for (var lod = 0; lod < 3; lod++)
            {
                var meshes = renderers.Where(r => r.name.EndsWith("_LOD" + lod)).Select(r => r.GetComponent<MeshFilter>().sharedMesh).ToArray();
                report.AppendLine($"LOD{lod}: {meshes.Length} meshes, {meshes.Sum(m => (long)m.GetIndexCount(0)) / 3} triangles");
            }
            var lineCount = model.GetComponentsInChildren<MeshFilter>().Where(f => f.name.EndsWith("_Edges")).Sum(f => (long)f.sharedMesh.GetIndexCount(0) / 2);
            var tanks = assets.Where(a => a.IsTank).ToArray();
            report.AppendLine($"Edge lines: {lineCount}. Tanks: {tanks.Length}, with liquid: {tanks.Count(a => a.liquid != null)}, without: {string.Join(", ", tanks.Where(a => a.liquid == null).Select(a => a.tagName))}");

            var size = model.size;
            var scale = 0.9f / Mathf.Max(size.x, size.z);
            model.transform.localScale = Vector3.one * scale;
            Physics.SyncTransforms();
            var placed = Bounds(renderers);
            report.AppendLine($"Placed at 0.9 m: size {placed.size.ToString("F3")}, lowest point {placed.min.y:F4} m");

            var buffer = new RaycastHit[16];
            var failed = new List<string>();
            foreach (var asset in assets)
            {
                var centre = asset.GetComponent<BoxCollider>().bounds.center;
                if (model.Pick(new Ray(centre + Vector3.up, Vector3.down), buffer) != asset) failed.Add(asset.tagName);
            }
            report.AppendLine($"Pick test: {assets.Length - failed.Count}/{assets.Length} assets" + (failed.Count > 0 ? " (missed: " + string.Join(", ", failed) + ")" : ""));

            var normal = renderers[0].sharedMaterial;
            foreach (VisualizationMode mode in Enum.GetValues(typeof(VisualizationMode)))
            {
                model.SetMode(mode);
                model.Select(assets[0]);
                var picked = assets[0].renderers[0].sharedMaterial;
                model.Select(null);
                if (picked == assets[0].renderers[0].sharedMaterial) report.AppendLine($"FAIL: no highlight in {mode}");
            }
            model.SetMode(VisualizationMode.Normal);
            report.AppendLine("Materials restored: " + (renderers.All(r => r.sharedMaterial == normal) ? "pass" : "FAIL"));

            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Root + "/UI/UXML/ARMainScreen.uxml").CloneTree();
            var names = "main-container label-layer safe-area top-bar back-button tracking-pill tracking-status settings-button mode-button rotate-button zoom-button interact-button reset-button lock-button reset-menu visualization-panel normal-mode-button blueprint-mode-button xray-mode-button tankflow-mode-button labels-toggle rotate-zoom-panel value-slider tank-flow-details placement-instructions connector asset-details-panel asset-name id-value tag-value level-value temperature-value pressure-value settings-panel".Split(' ');
            var missing = names.Where(n => tree.Q(n) == null).ToArray();
            report.AppendLine("UI elements: " + (missing.Length == 0 ? "all present" : "MISSING " + string.Join(", ", missing)));

            Shots(model, placed, assets, report);
            File.WriteAllText("Logs/clonos_validation.txt", report.ToString());
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(previous);
            EditorSceneManager.CloseScene(scene, true);
            Debug.Log("CLONOS VALIDATION\n" + report);
        }

        static void Shots(ClonosModel model, Bounds placed, ClonosAsset[] assets, StringBuilder report)
        {
            var camera = new GameObject("shot").AddComponent<Camera>();
            camera.scene = model.gameObject.scene;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.22f, 0.22f, 0.24f);
            camera.nearClipPlane = 0.02f;
            camera.fieldOfView = 45f;
            var target = new RenderTexture(1400, 900, 24);
            camera.targetTexture = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            camera.transform.position = placed.center + new Vector3(-0.35f, 0.5f, -0.55f);
            camera.transform.LookAt(placed.center);

            void Shot(string name)
            {
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                RenderTexture.active = null;
                File.WriteAllBytes($"Logs/clonos_{name}.png", image.EncodeToPNG());
            }

            foreach (VisualizationMode mode in Enum.GetValues(typeof(VisualizationMode)))
            {
                model.SetMode(mode);
                if (mode == VisualizationMode.Normal) model.Select(assets.FirstOrDefault(a => a.tagName == "T09_O"));
                var block = new MaterialPropertyBlock();
                var i = 0;
                foreach (var tank in assets.Where(a => a.liquid != null))
                {
                    tank.liquid.enabled = mode == VisualizationMode.TankFlow;
                    block.SetFloat("_FillAmount", 0.3f + i++ % 7 * 0.1f);
                    block.SetColor("_LiquidColor", new Color(0.93f, 0.57f, 0.06f));
                    block.SetColor("_SurfaceColor", new Color(1f, 0.78f, 0.22f));
                    tank.liquid.SetPropertyBlock(block);
                }
                Shot(mode.ToString().ToLowerInvariant());
                model.Select(null);
            }
            model.SetMode(VisualizationMode.Normal);
            UnityEngine.Object.DestroyImmediate(camera.gameObject);
        }
    }
}
